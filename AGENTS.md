# Working 项目规则

本文件为仓库级常驻规则，适用于在本项目中进行开发、需求变更与发版的所有操作。

## 1. 发版与版本说明规范（强制）

每次发布新版本（例如 `v2.9.0`、`v2.10.0`）时，**必须**完成以下全部步骤，严禁发布无版本说明的空白 Release：

1. **更新 `CHANGELOG.md`（必填）**
   - 在根目录 `CHANGELOG.md` 顶部新增对应版本章节，标题格式严格遵循：
     ```markdown
     ## [vX.Y.Z] - YYYY-MM-DD
     ```
   - 按 `### 新增`、`### 修复`、`### 优化`（按需选用，如存在破坏性变更须加 `### 破坏性变更`）分条清晰描述用户可感知的变更内容。
   - 发布流水线 `.github/workflows/build_release.yml` 会优先按 `## [vX.Y.Z]` 标题自动提取该章节作为 GitHub Release 正文，并附带与上一版本的 `Full Changelog` 对比链接。
2. **同步项目版本号**
   - 更新 `Working.csproj` 中的 `<Version>X.Y.Z</Version>`，保证本地构建与 CI 按 Tag 注入的版本号保持一致。
3. **验证构建与提交**
   - 发版前执行 `dotnet build -c Release`，确认 **0 警告 0 错误**。
   - 按模块整理原子提交（简体中文 Conventional Commits），确保 `CHANGELOG.md` 与 `Working.csproj` 已包含在待打标签的提交中。
4. **创建带注释标签并推送**
   - 标签格式遵循 `vX.Y.Z`（预发布版本使用 `vX.Y.Z-beta.1` / `vX.Y.Z-rc.1`，流水线会自动标记为 `prerelease`）。
   - 使用带注释标签并保留 Markdown 标题：`git tag -a vX.Y.Z --cleanup=verbatim -F <notes_file>`。
   - 推送分支与标签：`git push origin master`、`git push origin vX.Y.Z`。
5. **发版后核验**
   - 流水线完成后，核对 GitHub Release 页面已完整展示版本说明，且包含 `Working_x86.exe`、`Working_x64.exe` 与 `SHA256SUMS.txt` 三个发布资产。

## 2. 项目设计与实现约束

- **零重型音频依赖与无泄漏**：媒体播放检测使用精简原生 WASAPI COM 只读接口，禁止重新引入 `NAudio` 或注册常驻音频通知回调，所有 COM 对象必须在 `finally` 中确定性释放。
- **配置极简**：不新增自定义调暗目标亮度或自定义空闲超时配置项，保持“调暗至硬件最低亮度、超时跟随系统电源设置（未设置时默认 30 分钟）”的策略。
- **规格驱动**：涉及核心行为变更时，优先通过项目已初始化的 OpenSpec（`openspec/`）完成规格变更与归档，保持 `openspec/specs/` 与代码同步。
