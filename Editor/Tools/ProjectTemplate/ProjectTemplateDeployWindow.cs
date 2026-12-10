using System;
using UnityEditor;
using UnityEngine;

namespace Moirai.Atropos.Editor
{
    /// <summary>
    /// 工程模板部署窗口：预览差异 → 选择冲突策略 → 一键把 <c>Templates~/@Requirements</c> 落到 <c>Assets/</c>。
    /// </summary>
    /// <remarks>
    /// 只做「把模板铺进工程」这一步；包自身的安装仍走 PackageManager 窗口。 <br />
    /// 默认策略为「跳过已存在」，因此对已有工程重跑只会补缺失项，不会覆盖用户的改动。
    /// </remarks>
    public sealed class ProjectTemplateDeployWindow : EditorWindow
    {
        private const string MENU_PATH = "Tools/Moirai/Project Template Deployer";
        private const int PREVIEW_LIMIT = 40;

        private ETemplateConflictPolicy _policy = ETemplateConflictPolicy.Skip;
        private ProjectTemplatePlan _plan;
        private Vector2 _scroll;
        private string _lastResult;

        [MenuItem(MENU_PATH, false, 120)]
        public static void Open()
        {
            var window = GetWindow<ProjectTemplateDeployWindow>(true, "工程模板部署", true);
            window.minSize = new Vector2(520f, 420f);
            window.Show();
        }

        private void OnEnable()
        {
            _plan = null;
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("源", ProjectTemplateDeployer.TEMPLATE_ROOT);
            EditorGUILayout.LabelField("目标", ProjectTemplateDeployer.DEFAULT_DEST_ROOT);
            EditorGUILayout.Space(6f);

            EditorGUILayout.HelpBox(
                "部署清单写在 ProjectSettings/MoiraiFrameworkTemplate.json（不产生 .meta）。" +
                "默认策略「跳过已存在」：对已有工程重跑只补缺失项，不覆盖你的改动。",
                MessageType.Info);

            _policy = (ETemplateConflictPolicy)EditorGUILayout.EnumPopup("冲突策略", _policy);

            EditorGUILayout.Space(6f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("预览差异", GUILayout.Height(24f)))
                {
                    _plan = ProjectTemplateDeployer.Plan(_policy);
                    _lastResult = null;
                }

                using (new EditorGUI.DisabledScope(_plan == null || !_plan.HasWork))
                {
                    if (GUILayout.Button("执行部署", GUILayout.Height(24f)))
                    {
                        Deploy();
                    }
                }
            }

            EditorGUILayout.Space(8f);
            DrawPlan();
        }

        private void Deploy()
        {
            int written = ProjectTemplateDeployer.Deploy(_plan, ProjectTemplateDeployer.TEMPLATE_ROOT,
                ProjectTemplateDeployer.DEFAULT_DEST_ROOT, _policy);

            _lastResult = $"已写入 {written} 个文件，清单已更新。";
            _plan = null;
        }

        private void DrawPlan()
        {
            if (!string.IsNullOrEmpty(_lastResult))
            {
                EditorGUILayout.HelpBox(_lastResult, MessageType.Info);
            }

            if (_plan == null)
            {
                EditorGUILayout.HelpBox("尚未预览：先点「预览差异」，确认将新增/覆盖哪些文件再部署。", MessageType.None);
                return;
            }

            if (!string.IsNullOrEmpty(_plan.Error))
            {
                EditorGUILayout.HelpBox(_plan.Error, MessageType.Error);
                return;
            }

            EditorGUILayout.LabelField(
                $"新增 {_plan.Added.Count} · 覆盖 {_plan.Updated.Count} · 跳过 {_plan.Skipped.Count}",
                EditorStyles.boldLabel);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawGroup("新增", _plan.Added);
            DrawGroup("覆盖", _plan.Updated);
            DrawGroup("跳过", _plan.Skipped);
            EditorGUILayout.EndScrollView();
        }

        private static void DrawGroup(string title, System.Collections.Generic.List<string> items)
        {
            EditorGUILayout.LabelField($"{title}（{items.Count}）", EditorStyles.miniBoldLabel);
            int limit = Math.Min(items.Count, PREVIEW_LIMIT);
            for (var i = 0; i < limit; i++)
            {
                EditorGUILayout.LabelField("  " + items[i], EditorStyles.miniLabel);
            }

            if (items.Count > limit)
            {
                EditorGUILayout.LabelField($"  …另有 {items.Count - limit} 项", EditorStyles.miniLabel);
            }
        }
    }
}
