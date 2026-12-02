# CoreSample

最小示例：组装服务、定义 `[Window]` 窗口、开窗、读取 `UIOpenResult`、关窗。

导入示例后（Package Manager → Samples → Import），把 `SampleUsage.cs` 挂到任意场景物体并在 Play 模式调用 `SampleUsage.Run()` 即可看到 `Moirai.Atropos.UI.SafeArea` 宿主与示例窗口。

- 依赖：com.moirai.framework（本包）、Moirai 服务容器（`ServiceWorld`，可选——示例用独立实例）。
- 详见 `Documentation~/QuickStart.md`。
