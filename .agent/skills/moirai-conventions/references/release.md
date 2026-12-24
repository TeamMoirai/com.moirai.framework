# 提交与发版细则（框架包）

本块是本包该主题的唯一权威落点：`AGENTS.md` 与命令正文只留摘要与指针，同一段话在两边各写一遍即视为缺陷。

### 4. 提交时的文档与 CHANGELOG

- `CHANGELOG.md` 按 Keep a Changelog **保留已发布历史段**，`[Unreleased]` 只写尚未发行的净结果：发版由 `build-release` 工作流切出 notes、校验 SemVer（`⚠` 破坏性变更必须升主版本、拒绝重名/回退 tag），打**一笔** commit 同时写入 `package.json` 版本号、把 `[Unreleased]` 定名为版本段并新建空白 `[Unreleased]` 段（不重置历史），随后打 tag 建 Release 并覆盖 notes 为 `Publish`。版本号与 CHANGELOG 同 commit，不在手上改。含 `⚠` 条目须给出迁移口径。诊断来龙去脉写提交正文，不进 CHANGELOG。
- `CHANGELOG.md` 按**后覆盖**维护：一条只写当前仍然成立的净结果。加了又删的开关、改到一半的命名、逐轮刷新的测试格数与成员计数、当时判为"不采纳"的观察一律不立条目；同一件事被后续提交推翻时，改掉或删掉原条目，不要再追加一条把它推翻。
- 提交信息两段式：subject 一行 `type(scope): 中文摘要` 说清净结果（沿用 Conventional Commits 类型 feat/fix/refactor/chore/docs/test/perf），正文至多 **3 行要点**——只收「为什么改 / 边界与不变式 / 未验证事项与收口指针」，条目化优先；逐文件流水账与 CHANGELOG 内容不进正文。
- **长度硬约束**：整条提交信息（subject + 正文合计，按字符数）控制在 **100 字以内**，subject 本身 ≤ 50 字为宜、100 字为硬上限（merge 提交的 GitHub 生成标题豁免）。写完自检：过程性叙述（验证轮次、实测读数、括注证据、"见后续提交"式交叉引用）一律删掉，只留净结果；破坏性变更的 ⚠ 标记保留在对应要点行上。
- 诊断过程与来龙去脉的要点写进 commit message，不进 CHANGELOG；CHANGELOG 面向 release note 读者——只写净结果与迁移口径，一条一行不折行。破坏性变更前置 ⚠ 并给出迁移口径。
- 模块文档只有中文一份，落在 `Documentation~/<模块>.md`，接口改动同步对应那一篇；文档里的类名、成员名与菜单路径要对着代码核真名——`E` 前缀、单复数这类差别会让照文档写出的代码直接编译不过。

### 5. 提交 PR（标准流程：推送 + 一键预填链接）

用户说「提交PR」时按此流程——不依赖 gh CLI / GitHub API，推送通道与凭据按所在环境的记忆记录取用，不在本文件固化：

1. **推送分支到 origin**：`git push origin <分支>:refs/heads/<分支>`（本包 origin 为 `TeamMoirai/com.moirai.framework`）。
2. **生成预填 PR 链接交用户点击即建**（compare 页的 `title`/`body` 查询参数会预填表单）：
   - 模板：`https://github.com/TeamMoirai/com.moirai.framework/compare/master...<分支>?expand=1&title=<URL编码标题>&body=<URL编码正文>`
   - 标题一行说清主题；正文按批列点 + 验证结果，遵循提交精简纪律。
3. **PR 合并后**：`git fetch origin && git checkout master && git merge --ff-only origin/master` 同步本地主干；已推送分支不 rebase/amend。

