using System.Collections.Generic;
using Moirai.Atropos.PackageManager;
using NUnit.Framework;

namespace Tools.PackageManager
{
    /// <summary>
    /// 插件依赖闭包、拓扑序与冲突判定的用例集。
    /// </summary>
    internal sealed class InstallPlannerTests
    {
        private static readonly PluginVersion CurrentUnity = new PluginVersion(2022, 3, 0);
        private static readonly PluginVersion CurrentFramework = new PluginVersion(1, 1, 0);
        private static readonly string[] NoIds = new string[0];

        private static PluginManifest Plug(string id, string version = "1.0.0", PluginDependency[] deps = null,
            PluginUpmDependency[] upm = null, string floor = "2022.3.0", string frameworkFloor = "1.0.0",
            string unityCeiling = null, string frameworkCeiling = null)
        {
            return new PluginManifest
            {
                id = id,
                name = id,
                function = "Tools",
                version = version,
                minUnityVersion = floor,
                minFrameworkVersion = frameworkFloor,
                maxUnityVersion = unityCeiling,
                maxFrameworkVersion = frameworkCeiling,
                dependencies = deps,
                upmDependencies = upm
            };
        }

        private static PluginDependency Dep(string id, string version, string op)
        {
            return new PluginDependency { id = id, version = version, versionOperator = op };
        }

        private static PluginUpmDependency Upm(string id, string version)
        {
            return new PluginUpmDependency { id = id, version = version };
        }

        /// <summary>
        /// a→b→c 三层链、d 自环、e 缺依赖、f 要求高于目录候选、g 地板高于当前编辑器。
        /// </summary>
        private static List<PluginManifest> Catalog()
        {
            return new List<PluginManifest>
            {
                Plug("a", "1.0.0", new[] { Dep("b", "1.0.0", ">=") }),
                Plug("b", "1.0.0", new[] { Dep("c", "1.0.0", ">=") }, new[] { Upm("com.x.y", "1.2.0") }),
                Plug("c", "1.0.0", null, new[] { Upm("com.x.y", "1.0.0") }),
                Plug("d", "1.0.0", new[] { Dep("d", "1.0.0", ">=") }),
                Plug("e", "1.0.0", new[] { Dep("missing", "1.0.0", ">=") }),
                Plug("f", "1.0.0", new[] { Dep("b", "2.0.0", ">") }),
                Plug("g", "1.0.0", null, null, "9999.0.0"),
                Plug("h", "1.0.0", null, null, "2022.3.0", "9999.0.0")
            };
        }

        private static string IdsOf(InstallPlan plan)
        {
            var names = new List<string>();
            foreach (PluginManifest manifest in plan.ToInstall) names.Add(manifest.id);
            return string.Join(",", names);
        }

        private static PlanConflict OnlyConflict(InstallPlan plan)
        {
            Assert.AreEqual(1, plan.Conflicts.Count, string.Join(" | ", ConflictReasons(plan)));
            return plan.Conflicts[0];
        }

        private static List<string> ConflictReasons(InstallPlan plan)
        {
            var reasons = new List<string>();
            foreach (PlanConflict conflict in plan.Conflicts) reasons.Add(conflict.Reason);
            return reasons;
        }

        [Test]
        public void Plan_Chain_DepsComeOutFirstWithoutConflicts()
        {
            InstallPlan plan = InstallPlanner.Plan(Catalog(), NoIds, new[] { "a" }, NoIds, CurrentUnity);

            Assert.IsFalse(plan.HasConflicts, string.Join(" | ", ConflictReasons(plan)));
            Assert.AreEqual("c,b,a", IdsOf(plan));
        }

        [Test]
        public void Plan_SelfCycle_ReportsConflictAndAbortsBatch()
        {
            InstallPlan plan = InstallPlanner.Plan(Catalog(), NoIds, new[] { "d" }, NoIds, CurrentUnity);

            Assert.IsTrue(plan.HasConflicts);
            PlanConflict conflict = OnlyConflict(plan);
            Assert.AreEqual(PlanConflictKind.Cycle, conflict.Kind);
            Assert.AreEqual("d", conflict.PluginId);
            Assert.IsEmpty(plan.ToInstall, "有冲突必须整批中止，不能留下一半可装清单");
        }

        [Test]
        public void Plan_MissingDependency_ReportsNamedReason()
        {
            InstallPlan plan = InstallPlanner.Plan(Catalog(), NoIds, new[] { "e" }, NoIds, CurrentUnity);

            PlanConflict conflict = OnlyConflict(plan);
            Assert.AreEqual(PlanConflictKind.MissingDependency, conflict.Kind);
            StringAssert.Contains("missing", conflict.Reason);
            Assert.AreEqual("e", conflict.PluginId);
        }

        [Test]
        public void Plan_VersionUnsatisfied_ReportsOperatorAndBothVersions()
        {
            InstallPlan plan = InstallPlanner.Plan(Catalog(), NoIds, new[] { "f" }, NoIds, CurrentUnity);

            PlanConflict conflict = OnlyConflict(plan);
            Assert.AreEqual(PlanConflictKind.VersionUnsatisfied, conflict.Kind);
            StringAssert.Contains(">", conflict.Reason);
            StringAssert.Contains("2.0.0", conflict.Reason);
            StringAssert.Contains("1.0.0", conflict.Reason);

            InstallPlan shared = InstallPlanner.Plan(Catalog(), NoIds, new[] { "a", "f" }, NoIds, CurrentUnity);
            Assert.IsTrue(shared.HasConflicts, "共享依赖的版本约束按边各判一次，f 那条仍要红");
            Assert.AreEqual("f", OnlyConflict(shared).PluginId);
            Assert.IsEmpty(shared.ToInstall);
        }

        [Test]
        public void Plan_FloorAboveCurrent_ReportsFloorUnmet()
        {
            InstallPlan unity = InstallPlanner.Plan(Catalog(), NoIds, new[] { "g" }, NoIds, CurrentUnity);
            PlanConflict unityConflict = OnlyConflict(unity);
            Assert.AreEqual(PlanConflictKind.UnityFloorUnmet, unityConflict.Kind);
            Assert.AreEqual("g", unityConflict.PluginId);
            StringAssert.Contains("9999.0.0", unityConflict.Reason);
            Assert.IsEmpty(unity.ToInstall);

            InstallPlan framework = InstallPlanner.Plan(Catalog(), NoIds, new[] { "h" }, NoIds, CurrentUnity, CurrentFramework);
            PlanConflict frameworkConflict = OnlyConflict(framework);
            Assert.AreEqual(PlanConflictKind.FrameworkFloorUnmet, frameworkConflict.Kind);
            Assert.AreEqual("h", frameworkConflict.PluginId);
            StringAssert.Contains("9999.0.0", frameworkConflict.Reason);
            Assert.IsEmpty(framework.ToInstall);

            // 框架地板未提供读数时跳过该项检查
            InstallPlan skipped = InstallPlanner.Plan(Catalog(), NoIds, new[] { "h" }, NoIds, CurrentUnity);
            Assert.IsFalse(skipped.HasConflicts, string.Join(" | ", ConflictReasons(skipped)));
            Assert.AreEqual("h", IdsOf(skipped));
        }

        /// <summary>
        /// 上限按 <c>[min, max)</c> 判：正好等于上限就是那一档已停止提供，判超而不是放过。
        /// </summary>
        [Test]
        public void Plan_CeilingAtCurrent_ReportsCeilingExceeded()
        {
            InstallPlan unity = InstallPlanner.Plan(new List<PluginManifest>
            {
                Plug("u", "1.0.0", null, null, "2022.3.0", "1.0.0", unityCeiling: "2022.3.0")
            }, NoIds, new[] { "u" }, NoIds, CurrentUnity, CurrentFramework);
            PlanConflict unityConflict = OnlyConflict(unity);
            Assert.AreEqual(PlanConflictKind.UnityCeilingExceeded, unityConflict.Kind);
            Assert.AreEqual("u", unityConflict.PluginId);
            StringAssert.Contains("不再支持", unityConflict.Reason);
            StringAssert.Contains("2022.3.0", unityConflict.Reason);
            Assert.IsEmpty(unity.ToInstall);

            InstallPlan framework = InstallPlanner.Plan(new List<PluginManifest>
            {
                Plug("f", "1.0.0", null, null, "2022.3.0", "1.0.0", frameworkCeiling: "1.1.0")
            }, NoIds, new[] { "f" }, NoIds, CurrentUnity, CurrentFramework);
            PlanConflict frameworkConflict = OnlyConflict(framework);
            Assert.AreEqual(PlanConflictKind.FrameworkCeilingExceeded, frameworkConflict.Kind);
            StringAssert.Contains("不再提供维护", frameworkConflict.Reason);
            Assert.IsEmpty(framework.ToInstall);

            // 正对照：两档上限都还在当前版本之上时，装得下去
            InstallPlan ok = InstallPlanner.Plan(new List<PluginManifest>
            {
                Plug("ok", "1.0.0", null, null, "2022.3.0", "1.0.0", "9999.0.0", "9999.0.0")
            }, NoIds, new[] { "ok" }, NoIds, CurrentUnity, CurrentFramework);
            Assert.IsEmpty(ok.Conflicts, string.Join(" | ", ConflictReasons(ok)));
            Assert.AreEqual("ok", IdsOf(ok));

            // 读不出框架版本时上限也不判
            InstallPlan skipped = InstallPlanner.Plan(new List<PluginManifest>
            {
                Plug("s", "1.0.0", null, null, "2022.3.0", "1.0.0", null, "1.1.0")
            }, NoIds, new[] { "s" }, NoIds, CurrentUnity);
            Assert.IsEmpty(skipped.Conflicts, string.Join(" | ", ConflictReasons(skipped)));
            Assert.AreEqual("s", IdsOf(skipped));
        }

        [Test]
        public void Plan_AlreadyInstalled_SkipsUnlessForced()
        {
            InstallPlan already = InstallPlanner.Plan(Catalog(), new[] { "a", "b", "c" }, new[] { "a" }, NoIds, CurrentUnity);
            Assert.IsFalse(already.HasConflicts, string.Join(" | ", ConflictReasons(already)));
            Assert.IsEmpty(already.ToInstall);

            InstallPlan forced = InstallPlanner.Plan(Catalog(), new[] { "a", "b", "c" }, new[] { "a" }, new[] { "a" }, CurrentUnity);
            Assert.IsFalse(forced.HasConflicts, string.Join(" | ", ConflictReasons(forced)));
            Assert.AreEqual("a", IdsOf(forced), "强制只作用于点名的那一个");
        }

        [Test]
        public void DependentsOf_IncludesTransitiveInstalledDependents()
        {
            IReadOnlyList<string> direct = InstallPlanner.DependentsOf(Catalog(), "b", new[] { "a", "c" });
            Assert.AreEqual(new[] { "a" }, direct);

            IReadOnlyList<string> transitive = InstallPlanner.DependentsOf(Catalog(), "c", new[] { "a", "b" });
            Assert.AreEqual(new[] { "b", "a" }, transitive, "卸载 c 前要知道整条在场的依赖方");
        }
    }
}
