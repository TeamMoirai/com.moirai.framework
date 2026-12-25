# Changelog

格式遵循 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，版本号遵循 [SemVer](https://semver.org/lang/zh-CN/)。

本文件只留 `[Unreleased]` 一段，按**后覆盖**维护：只记尚未发行的净结果，发版时该段切出定名到 [GitHub Releases](https://github.com/TeamMoirai/com.moirai.framework/releases) 后整份重置为空白模板，不在文件内累积已发布历史（否则无限膨胀到无法维护）。被后续变更推翻的中间态不留条目——同一件事被推翻时改掉或删掉原条目。排版：段首可写一段摘要（第一个 `###` 之前，发版时进 Release notes 的 `>` 引言之后、也是 release commit 的 body）；`###` 是变更类型，段内 `####` 按模块分组，一条只说一个事实、写成一行不折行，发版时整段进 `<details>` 详细日志。面向外部读者压缩精简，只写净结果与迁移口径，诊断与来龙去脉不进本文件。标记 ⚠ 的是破坏性变更，发版时必须递增主版本号。

## [Unreleased]

### Fixed

#### Input

- 焦点联动由输入门面在启动与装配入口幂等订阅，移除后端生命周期对门面的反向调用；后端初始化保留调用方预设的启用与压制状态。
- 会话入口（BeforeSceneLoad）统一归位输入后端状态机：修复 Domain Reload 关闭时上一 Play 会话的启用与压制状态残留到新会话。
