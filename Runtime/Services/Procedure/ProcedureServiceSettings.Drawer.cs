#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Sirenix.OdinInspector;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.Procedure
{
    public sealed partial class ProcedureServiceSettings
    {
        [NonSerialized] private int _entrancePopupIndex = -1;

        // ─────────────────────── Odin 绘制 ───────────────────────

        /// <summary>
        /// 设置面板补充区：入口流程选择、清单扫描填充、运行期当前流程。
        /// </summary>
        /// <remarks>
        /// 流程清单本身是 <c>[SerializeReference] List&lt;ProcedureBase&gt;</c>，由 Odin 默认绘制（含类型下拉）；
        /// 本方法只画清单之外的操作面，不重画列表。
        /// </remarks>
        [OnInspectorGUI]
        private void DrawProcedureServiceSettings()
        {
            EditorGUILayout.HelpBox(
                "只有带 [ProcedureLauncher] 标记的流程类才会被「扫描填充」收录；流程实例直接存在本资产里，运行期不再按类型名反射构造。",
                MessageType.Info);

            bool isEmpty = m_Procedures == null || m_Procedures.Count == 0;
            if (isEmpty)
            {
                EditorGUILayout.HelpBox(
                    "流程清单为空：启动会 fail-fast。点下方「扫描填充缺失流程」，或在清单里手动添加流程实例。",
                    MessageType.Error);
            }
            else if (EditorApplication.isPlaying)
            {
                EditorGUILayout.LabelField("Current Procedure",
                    !GameApp.TryGet<IProcedureService>(out IProcedureService procedure) || !procedure.IsStateReady || procedure.CurrentProcedure == null
                        ? "None"
                        : procedure.CurrentProcedure.GetType().ToString());
            }

            EditorGUI.BeginDisabledGroup(EditorApplication.isPlayingOrWillChangePlaymode);
            {
                SirenixEditorGUI.BeginBox();
                {
                    DrawEntrancePopup();

                    EditorGUILayout.Space(4f);

                    if (GUILayout.Button("扫描填充缺失流程"))
                    {
                        FillMissingProcedures();
                    }

                    using (new EditorGUI.DisabledScope(isEmpty))
                    {
                        if (GUILayout.Button("清空流程清单"))
                        {
                            Undo.RecordObject(this, "Clear Procedures");
                            m_Procedures.Clear();
                            m_EntranceIndex = 0;
                            _entrancePopupIndex = -1;
                            EditorUtility.SetDirty(this);
                        }
                    }
                }
                SirenixEditorGUI.EndBox();
            }
            EditorGUI.EndDisabledGroup();

            // 运行时持续刷新以更新 Current Procedure 显示
            if (EditorApplication.isPlaying)
            {
                GUIHelper.RequestRepaint();
            }
        }

        /// <summary>
        /// 入口流程下拉：直接写清单下标。
        /// </summary>
        private void DrawEntrancePopup()
        {
            if (m_Procedures == null || m_Procedures.Count == 0)
            {
                return;
            }

            var names = new string[m_Procedures.Count];
            for (var i = 0; i < names.Length; i++)
            {
                names[i] = m_Procedures[i] != null ? m_Procedures[i].GetType().Name : "(空)";
            }

            // 缓存弹出下标：资产被外部改动（列表增删）时按当前入口下标重算一次
            if (_entrancePopupIndex < 0 || _entrancePopupIndex >= names.Length)
            {
                _entrancePopupIndex = Mathf.Clamp(m_EntranceIndex, 0, names.Length - 1);
            }

            int selected = EditorGUILayout.Popup("Entrance Procedure", _entrancePopupIndex, names);
            if (selected == _entrancePopupIndex)
            {
                return;
            }

            Undo.RecordObject(this, "Change Entrance Procedure");
            _entrancePopupIndex = selected;
            m_EntranceIndex = selected;
            EditorUtility.SetDirty(this);
        }

        // ─────────────────────── 清单操作 ───────────────────────

        /// <summary>
        /// 把工程内尚未加入清单的 <see cref="ProcedureLauncherAttribute"/> 流程补进清单尾部。
        /// </summary>
        private void FillMissingProcedures()
        {
            m_Procedures ??= new List<ProcedureBase>();

            var added = 0;
            Undo.RecordObject(this, "Fill Missing Procedures");

            foreach (Type procedureType in GetLauncherTypes())
            {
                if (ContainsProcedureType(m_Procedures, procedureType))
                {
                    continue;
                }

                if (!TryCreateProcedure(procedureType, out ProcedureBase procedure))
                {
                    continue;
                }

                m_Procedures.Add(procedure);
                added++;
            }

            if (added == 0)
            {
                Debug.Log("[ProcedureServiceSettings] 工程内的 [ProcedureLauncher] 流程已全部在清单中，无需补充。");
                return;
            }

            // 原本为空清单时，顺手按命名约定选入口
            if (m_Procedures.Count == added)
            {
                m_EntranceIndex = FindEntranceIndex(m_Procedures);
                _entrancePopupIndex = -1;
            }

            EditorUtility.SetDirty(this);
            Debug.Log($"[ProcedureServiceSettings] 已补充 {added} 个流程，当前清单共 {m_Procedures.Count} 项。");
        }

        private static bool ContainsProcedureType(List<ProcedureBase> procedures, Type procedureType)
        {
            for (var i = 0; i < procedures.Count; i++)
            {
                ProcedureBase procedure = procedures[i];
                if (procedure != null && procedure.GetType() == procedureType)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
#endif
