using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using System.Runtime.CompilerServices;
#if R3_INSTALLED
using Moirai.Atropos.R3;
using R3;
#endif

namespace Moirai.Atropos.Tasks
{
    internal class TaskRunner : MonoBehaviour
    {
        // ── 任务 Tick 异常分级：开发期 Fatal 后上抛（第一时间暴露缺陷），发布期隔离续跑（一个坏任务不拖垮整帧）──
        // const 门控：JIT 裁剪死分支，Release 零运行时成本。与内核 ServiceScope / EventDispatcher /
        // PlayerLoopDriver / MemoryPoolRegistry 的同形常量语义一致。
        internal const bool RETHROW_TASK_EXCEPTIONS =
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                true;
#else
                false;
#endif

        internal readonly List<TaskBase> Tasks = new List<TaskBase>();
        
        private readonly List<TaskBase> _tasksToAdd = new List<TaskBase>();
        
        private static TaskRunner s_Instance;

        /// <summary>
        /// Domain Reload 自重置兜底（关闭 DR 工作流）：清上次会话残留实例——幂等。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticsForDomainReload()
        {
            s_Instance = null;
        }

        private static TaskRunner GetInstance()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying) return null;
#endif
            if (s_Instance == null)
            {
                GameObject managerObject = new GameObject { name = $"[{nameof(TaskRunner)}]" };
                s_Instance = managerObject.AddComponent<TaskRunner>();
                DontDestroyOnLoad(s_Instance);
            }
            return s_Instance;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void RegisterTask(TaskBase task)
        {
            GetInstance()?.Internal_RegisterTask(task);
        }

        /// <summary>
        /// 登记任务（<see cref="RegisterTask"/> 的实质实现）。
        /// </summary>
        /// <remarks>暴露 internal 供测试直接装配：静态入口需先取宿主，而编辑器态取不到。</remarks>
        internal void Internal_RegisterTask(TaskBase task)
        {
            if (Tasks.Contains(task))
            {
                LogUtility.Warning($"[TaskRunner] Task {task.InternalGetTaskName()} has already been registered!");
                return;
            }
            task.Acquire();
            _tasksToAdd.Add(task);
        }
        
        private void Awake()
        {
            EventBus.Subscribe<TaskCompleteEventMessage>(OnTaskCompleteEvent);
        }
        
        private void Update()
        {
            UpdateAllTasks();
        }

        private void OnDestroy()
        {
            EventBus.Unsubscribe<TaskCompleteEventMessage>(OnTaskCompleteEvent);
            ReleaseAllTasks();

            if (s_Instance == this)
            {
                s_Instance = null;
            }
        }

        /// <summary>
        /// 摘干两张任务表并各自 Dispose（OnDestroy 的全部实质，留出入口给测试与代码装配）。
        /// </summary>
        internal void ReleaseAllTasks()
        {
            for (int i = 0; i < _tasksToAdd.Count; i++)
            {
                _tasksToAdd[i].Dispose();
            }
            _tasksToAdd.Clear();

            for (int i = 0; i < Tasks.Count; i++)
            {
                Tasks[i].Dispose();
            }
            Tasks.Clear();
        }

        
        internal void UpdateAllTasks()
        {
            if (_tasksToAdd.Count > 0)
            {
                Tasks.AddRange(_tasksToAdd);
                _tasksToAdd.Clear();
            }

            bool rethrow = RETHROW_TASK_EXCEPTIONS;
            for (int i = 0; i < Tasks.Count; i++)
            {
                var task = Tasks[i];
                if (task.GetStatus() != TaskStatus.Running)
                {
                    continue;
                }

                try
                {
                    task.Tick();
                }
                catch (System.Exception ex)
                {
                    // 每帧轮询的异常隔离（AGENTS.md 明文允许的例外：订阅/任务抛出不得截断同帧其余项）。
                    // 先 Stop 再报：毒任务由此落到下面的收尾循环被摘除 Dispose，
                    // 开发期上抛让缺陷当场可见，发布期隔离续跑。
                    task.Stop();
                    LogUtility.Fatal($"[TaskRunner] Task {task.InternalGetTaskName()} threw during Tick and was stopped: {ex}");
                    if (rethrow)
                    {
                        throw;
                    }
                }
            }

            for (int i = Tasks.Count - 1; i >= 0; i--)
            {
                var status = Tasks[i].GetStatus();
                if (status is TaskStatus.Completed or TaskStatus.Stopped)
                {
                    if (status == TaskStatus.Completed)
                    {
                        Tasks[i].PostComplete();
                    }
                    Tasks[i].Dispose();
                    Tasks.RemoveAt(i);
                }
            }
        }
        
        /// <summary>任务完成事件的具名处理器：EventBus 订阅/退订需要同方法同目标才能配对。</summary>
        private static void OnTaskCompleteEvent(in TaskCompleteEventMessage msg) => OnTaskComplete(msg.Event);

        private static void OnTaskComplete(TaskCompleteEvent evt)
        {
            // 快照派发：监听器可能在 task.Run() 里通过 UnregisterPrerequisite 改动 evt.Listeners。
            // 借 UnityEngine.Pool.ListPool 取快照——稳态零分配，替代每次完成的 ToArray（框架既有池设施，不另造轮子）。
            var snapshot = ListPool<TaskBase>.Get();
            try
            {
                snapshot.AddRange(evt.Listeners);
                for (int i = 0; i < snapshot.Count; i++)
                {
                    var task = snapshot[i];
                    if (task.ReleasePrerequisite(evt) && !task.HasPrerequisite())
                    {
                        task.Run();
                    }
                }
            }
            finally
            {
                ListPool<TaskBase>.Release(snapshot);
            }
        }
    }
}