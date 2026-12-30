using System.Reflection;
using System.Runtime.CompilerServices;

[assembly: AssemblyProduct("Moirai.Atropos")]
[assembly: AssemblyDescription("A Unity development framework designed for efficient, flexible, and professional workflows.")]
[assembly: AssemblyCopyright("Copyright © 2026")]

// 仅向框架自身编辑器与测试程序集开放内部实现；不逐插件放行（见 AGENTS.md「InternalsVisibleTo」硬规则）。
// 跨包调用一律经公开契约与公开入口（GameApp.Xxx / AssetAccess 等）。
[assembly: InternalsVisibleTo("Moirai.Atropos.Editor")]
[assembly: InternalsVisibleTo("Moirai.Atropos.Tests.EditorMode")]
[assembly: InternalsVisibleTo("Moirai.Atropos.Tests.PlayMode")]
[assembly: InternalsVisibleTo("Moirai.Atropos.Tests.Player")]
