# Proposal

## Why

Working 长期后台运行时出现了严重的内存泄漏（实测占用超过 450 MB），同时存在多项高危稳定性与交互缺陷：外接屏 DDC/CI 兜底恢复引发永久调暗死循环、IM 提示音误触发 3 分钟媒体保护导致永不调暗、非中文/12 小时制区域下启动即崩溃、默认全天配置在 23:59:59 误亮屏、关闭拦截导致阻止 Windows 正常关机/注销，以及电源超时无法读取系统默认方案等问题。为了彻底解决内存增长与核心可靠性缺陷，并同步精简发布体积、改善托盘与日志体验，需要以远端 `origin/master`（2.8.0）为基线进行一次系统性的稳定性重构与工程清理。

## What Changes

- **根治音频检测内存泄漏并重构媒体判定**：
  - 移除 `NAudio` NuGet 依赖，改为直接通过精简原生 WASAPI COM 接口查询渲染端点与活跃音频会话，不再触发 `IAudioSessionManager2.RegisterSessionNotification`，并对全部 COM 接口确定性释放，消除永久不可 GC 的 CCW 循环引用与发布体积膨胀。
  - 移除全局 `_lastAnyAudibleUtc` 兜底，改为仅对仍处于 `Active` 状态的进程会话保留 3 分钟静音宽限期；增加连续 2 次采样有声防抖（约 5~10 秒）过滤微信/QQ 等短促提示音；当音频输出设备整机静音时不再视为媒体播放。
- **加固多显示器亮度控制与电源超时读取**：
  - 重构 DDC/CI 恢复流程为两阶段匹配（先精确 key 匹配并移出待恢复列表，再仅对剩余支持 DDC 的显示器兜底并移出待恢复列表），消除永久 `IsDimmed` 死循环与多屏串值；外接屏连续恢复失败达上限（约 10 次 / 10 秒）后自动放弃残留状态并解除阻塞。
  - 加固 WMI 内置屏调暗：读取 `WmiMonitorBrightness.Level` 最低档作为目标亮度（兼容最低档非 0 面板）、调整 `WmiSetBrightness` 参数与回读校验、安全读取 `ReturnValue`、显式释放 `ManagementObjectCollection`、复用 `ManagementScope` 并仅在启用日志时执行探测。
  - 调暗失败、硬件不支持或屏幕本已处于最低亮度时加入冷却退避，停止每 5 秒在 UI 线程反复探测硬件；不新增自定义亮度或自定义超时配置项，保持“调暗至最低、跟随系统电源/默认 30 分钟”的简洁定位。
  - 将系统屏幕关闭超时读取由注册表直读升级为 `powrprof.dll` 官方 API，修复未修改过的系统默认电源方案读取失败问题，并修正超 1 小时日志格式化。
- **完善空闲状态机与进程生命周期管理**：
  - 修复 `PollInput()` 恢复亮度失败后未标记自动重试的问题；线程安全化 `SessionSwitch` 跨线程状态；启动时检测 `TerminalServerSession` 初始化远程会话标志；监听 `PowerModeChanged`（`Resume`）避免休眠唤醒瞬间误调暗。
  - 将防休眠模拟按键由 `keybd_event` 升级为 `SendInput`，移除 `VK_F24` 的 `KEYEVENTF_EXTENDEDKEY` 标志，并改进自发输入时间窗防误判。
  - 完善 `IdleManager` 计时器与 `Form1` 资源的 `Dispose` 释放，并注册全局未捕获异常兜底恢复亮度。
- **修复时段/配置/窗口健壮性并优化交互与工程脚本**：
  - `DateTimePicker` 固定使用 `HH:mm:ss` 自定义格式与 `ValueChanged` 事件，增加损坏/缺失配置容错；修复默认 `0:00:00 ~ 23:59:59` 在 `23:59:59.xxx` 误亮屏问题，并支持 `开始时间 > 结束时间` 的跨午夜时段。
  - `FormClosing` 仅拦截 `CloseReason.UserClosing`，放行 Windows 关机/注销/重启；退出改用 `Application.Exit()` 替代 `Environment.Exit(0)`。
  - `IniConfig` 升级为 `CharSet.Unicode`、修正 `WritePrivateProfileString` 签名、扩大读取缓冲并安全编解码多屏亮度持久化数据，统一使用 `Path.Combine(AppContext.BaseDirectory, "config.ini")`。
  - 调试日志改为支持 `--debug` 命令行参数或 `config.ini` 中 `debug=true` 开启（默认不写入配置文件），并禁用调试控制台窗口关闭按钮防误杀进程。
  - 高 DPI 窗体改用 `FormBorderStyle.FixedSingle` 替代硬编码像素极值；缓存复用并同步窗口/托盘图标；托盘右键菜单新增「开启/关闭 Working」与「显示主窗口」；重复启动单实例改为直接唤起并前置已运行主窗口。
  - 同步 `origin/master`（2.8.0）基线后，清理 `cfb0380` 误引入 `Form1.Designer.cs` 的未使用 `wake_up()` 死代码、移除多余 `<Content>` 图标与 `_audio_diag` 残留配置，加固 `build.ps1` 目录清理及升级 GitHub Actions 版本与标签说明提取逻辑。

## Capabilities

### New Capabilities
- `media-playback-guard`: 基于原生 WASAPI COM 的系统音频输出检测，含确定性 COM 生命周期管理、连续采样防抖、活跃会话静音宽限及设备整机静音过滤。
- `brightness-control`: 统一管理外接显示器（DDC/CI）与笔记本内置屏（WMI）的调暗至最低、两阶段容错恢复、失败重试上限与冷却退避、持久化恢复，以及基于 `powrprof.dll` 的系统屏幕空闲超时读取。
- `idle-lifecycle`: 空闲计时状态机、F24 防休眠输入注入与自发输入过滤、锁屏/远程桌面/系统休眠唤醒事件响应，以及计时器与异常崩溃时的亮度恢复兜底。
- `app-config-and-ux`: 跨区域无关的工作时段解析与跨午夜匹配、Unicode INI 配置读写、窗口关机放行与高 DPI 布局、外部化调试日志控制、系统托盘快捷菜单及单实例窗口唤起。

### Modified Capabilities

## Impact

- **代码影响**：涉及项目全部核心文件（`MediaPlaybackGuard.cs`、`DdcBrightness.cs`、`WmiBrightness.cs`、`MonitorBrightness.cs`、`BrightnessState.cs`、`SystemIdleTimeout.cs`、`IdleManager.cs`、`Form1.cs`、`Form1.Designer.cs`、`ConfigClass.cs`、`AppLog.cs`、`Program.cs`）。
- **依赖变化**：移除 `Working.csproj` 中的 `NAudio` 包引用（仅保留 `System.Management`），显著缩小单文件发布体积；清理冗余 `<Content>` 与 `_audio_diag` 配置。
- **构建与 CI**：更新 `build.ps1` 清理逻辑与 `.github/workflows/build_release.yml` Actions 版本及 Release Notes 提取脚本；同步并清理 `origin/master`（2.8.0）中误引入的死代码。
- **兼容性**：完全兼容既有 `config.ini` 配置项（`auto_run`、`auto_mini`、`start_time`、`end_time`）且向后兼容旧的 `[brightness]` 格式，不新增必填配置项。
