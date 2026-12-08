using System;
using System.Collections.Generic;
using Moirai.Atropos.Pool;
using Newtonsoft.Json;
using UnityEngine.Pool;
using System.Runtime.CompilerServices;

namespace Moirai.Atropos.Tasks
{
    public enum TaskStatus
    {
        /// <summary>任务已启用运行并且可以更新。</summary>
        Running,
        
        /// <summary>任务已暂停，将被忽略。</summary>
        Paused,
        
        /// <summary>任务已完成，等待广播完成事件。</summary>
        Completed,
        
        /// <summary>任务已停止，并且不会广播完成事件。</summary>
        Stopped
    }
    
    public interface ITaskEvent { }
    
    public sealed class TaskCompleteEvent : MemoryObject, ITaskEvent
    {
        [JsonIgnore]
        public TaskBase Task { get; private set; }
        
        /// <summary>该完成事件的监听任务列表（软引用）。</summary>
        /// <remarks>监听器可能在广播前被释放；判定生命周期版本需检查其 prerequisite 是否仍含本事件。</remarks>
        [JsonIgnore]
        public readonly List<TaskBase> Listeners = new List<TaskBase>();
        
        public static TaskCompleteEvent Create(TaskBase task)
        {
            var evt = MemoryPool.Acquire<TaskCompleteEvent>();
            evt.Task = task;
            evt.Listeners.Clear();
            return evt;
        }
        
        
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddListenerTask(TaskBase taskBase)
        {
            Listeners.Add(taskBase);
        }
        
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void RemoveListenerTask(TaskBase taskBase)
        {
            Listeners.Remove(taskBase);
        }
        /// <summary>
        /// 归还池（清引用负载后入 MemoryPool——框架统一对象池）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose()
        {
            MemoryPool.Release(this);
        }
        /// <summary>
        /// Clear 清空引用负载（池归还时调用——防悬垂与内存滞留）。
        /// </summary>
        public override void Clear()
        {
            Task = null;
            Listeners.Clear();
        }
    }
    
    /// <summary>
    /// 框架任务的基类。
    /// </summary>
    /// <summary>
    /// 任务完成事件的引用包装：class 事件对象经本 struct 进总线派发（订阅方取 .Event 访问负载）。
    /// </summary>
    public readonly struct TaskCompleteEventMessage : IGameEvent
    {
        public readonly TaskCompleteEvent Event;
        public TaskCompleteEventMessage(TaskCompleteEvent evt) => Event = evt;
    }

    public abstract class TaskBase : IDisposable
    {
        protected TaskStatus Status;



        public void SendEvent(TaskCompleteEvent e)
        {
            var msg = new TaskCompleteEventMessage(e);
            EventBus.Publish(in msg);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public virtual TaskStatus GetStatus()
        {
            return Status;
        }
        
        public abstract string GetTaskID();
        
        /// <summary>
        /// 调试使用情况。
        /// </summary>
        protected virtual string GetTaskName()
        {
#if UNITY_EDITOR
            return GetType().Name;
#else
            return string.Empty;
#endif
        }
        
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal string InternalGetTaskName() => GetTaskName();
        
        #region 生命周期 [LIFETIME CYCLE]
        
        protected virtual void Init()
        {
            _completeEvent = TaskCompleteEvent.Create(this);
            Status = TaskStatus.Stopped;
        }
        
        public virtual void Stop()
        {
            Status = TaskStatus.Stopped;
        }
        
        public virtual void Start()
        {
            Status = TaskStatus.Running;
        }
        
        public virtual void Pause()
        {
            Status = TaskStatus.Paused;
        }

        public virtual void Tick()
        {

        }
        
        protected void CompleteTask()
        {
            Status = TaskStatus.Completed;
        }
        
        protected virtual void Reset()
        {
            Status = TaskStatus.Stopped;
        }
        
        public virtual void Acquire()
        {

        }
        
        public virtual void Dispose()
        {
            if (_prerequisites != null)
            {
                HashSetPool<TaskCompleteEvent>.Release(_prerequisites);
                _prerequisites = null;
            }
            if (_completeEvent != null)
            {
                _completeEvent.Dispose();
                _completeEvent = null;
            }
        }
        
        #endregion
        
        #region 先决条件管理 [PREREQUISITES MANAGEMENT]
        
        private HashSet<TaskCompleteEvent> _prerequisites;
        
        private TaskCompleteEvent _completeEvent;
        
        internal void PostComplete()
        {
            SendEvent(_completeEvent);
            _completeEvent.Dispose();
            _completeEvent = null;
        }
        
        /// <summary>
        /// 发布先决条件（如果包含其引用）。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool ReleasePrerequisite(TaskCompleteEvent evt)
        {
            return _prerequisites.Remove(evt);
        }
        
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool HasPrerequisite()
        {
            return _prerequisites != null && _prerequisites.Count > 0;
        }
        
        /// <summary>
        /// 获取任务完成事件。
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public TaskCompleteEvent GetCompleteEvent()
        {
            return _completeEvent;
        }
        
        /// <summary>
        /// 在此任务运行之前添加先决条件任务。
        /// </summary>
        public void RegisterPrerequisite(TaskBase taskBase)
        {
            var evt = taskBase.GetCompleteEvent();
            evt.AddListenerTask(this);
            _prerequisites ??= HashSetPool<TaskCompleteEvent>.Get();
            _prerequisites.Add(evt);
        }
        
        /// <summary>
        /// 删除先决条件任务（如果存在）。
        /// </summary>
        public bool UnregisterPrerequisite(TaskBase taskBase)
        {
            if (_prerequisites == null) return false;
            var evt = taskBase.GetCompleteEvent();
            evt.RemoveListenerTask(this);
            return _prerequisites.Remove(evt);
        }
        
        #endregion 先决条件管理 [PREREQUISITES MANAGEMENT]
    }
    public abstract class PooledTaskBase<T> : TaskBase where T : PooledTaskBase<T>, new()
    {
        private int _refCount;
        
        private bool _pooled;
        
        private static readonly Internal_ObjectPool<T> s_Pool = new Internal_ObjectPool<T>(() => new T());

        private static readonly string s_DefaultName;
        
        static PooledTaskBase()
        {
            s_DefaultName = typeof(T).Name;
        }
        
        protected PooledTaskBase() : base()
        {
            _refCount = 0;
        }
        
        public sealed override void Dispose()
        {
            if (_refCount <= 0)
            {
                // 多还一次会把计数拖成负数：此后任何 Dispose 都到不了 ==0，这个任务永远回不了池（静默饥饿）。
                // 与其让它悄悄失踪，不如报出来——引用配平是调用方契约，见 GetPooled 的说明。
                LogUtility.Error($"Task {GetTaskID()} disposed with reference count {_refCount}; the instance is leaked from the pool.");
                return;
            }

            if (--_refCount == 0)
            {
                base.Dispose();
                ReleasePooled((T)this);
            }
        }
        
        private static void ReleasePooled(T evt)
        {
            if (evt._pooled)
            {
                evt.Reset();
                s_Pool.Release(evt);
                evt._pooled = false;
            }
        }
        
        /// <summary>
        /// 从池中取一个任务，返回时引用计数为 0。
        /// </summary>
        /// <remarks>
        /// 要长期持有需自行 <c>Acquire</c> 并在交还时 <c>Dispose</c>（见 <c>TaskRunner.RegisterTask</c>、<c>SequenceTask.Append</c>）。
        /// </remarks>
        public static T GetPooled()
        {
            T t = s_Pool.Get();
            t.Init();
            t._pooled = true;
            return t;
        }
        
        protected override void Init()
        {
            base.Init();
            if (_refCount != 0)
            {
                LogUtility.Warning($"Task improperly released, reference count {_refCount}.");
                _refCount = 0;
            }
        }
        
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override void Acquire()
        {
            _refCount++;
        }
        
        public override string GetTaskID()
        {
            return s_DefaultName;
        }
    }
}
