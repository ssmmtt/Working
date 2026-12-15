# Design

## Context

`Working` 是基于 `.NET 8 WinForms` 的轻量绿色防休眠与空闲自动调暗工具（单文件发布约 0.75 MB，仅依赖 `System.Management`）。外接显示器通过 `dxva2.dll`（DDC/CI）控制，笔记本内置屏通过 `root\WMI` 控制，媒体播放保护通过精简原生 WASAPI COM 只读接口实现。动机与需求范围参见 `proposal.md` 及各 capability 的 delta specs。

项目核心约束：
- 零重型音频依赖与零新增第三方 UI/工具包依赖；
- 配置极简：不新增自定义调暗目标亮度或自定义空闲超时配置项；
- 单文件绿色便携，配置与亮度恢复状态保存在程序同级 `config.ini`。

## Goals / Non-Goals

**Goals:**
- 为外接屏 DDC/CI 调暗补充非阻塞写后回读校验，消除显示器锁亮度模式导致的“假成功”误判与常亮不息屏问题；
- 提供异步一键「测试调暗」（降至硬件最低亮度保持 1.5 秒并双向回读恢复）与清晰逐屏诊断报告；
- 在零第三方依赖与原生 Windows 标题栏前提下，完成清爽现代卡片主界面重构与完整高 DPI 自适应布局；
- 实现当前用户级免 UAC 开机自启（带 `--startup`）、隐藏托盘图标、重复启动唤醒恢复与 `TaskbarCreated` 重建自愈；
- 同步完善 `README.md` 排查指南与使用说明。

**Non-Goals:**
- 不引入 WPF、WinUI 或第三方 WinForms 皮肤控件库；
- 不实现软件半透明遮罩或 Gamma LUT 模拟调暗；
- 不新增自定义亮度档位或自定义空闲超时配置；
- 不引入管理员提权（UAC）或 Windows 任务计划程序注册。

## Decisions

### 1. DDC/CI 写后延迟回读校验与结构化调暗结果

- **决策**：在 `DdcBrightness` 中新增调暗回读校验辅助方法。`SetMonitorBrightness(handle, min)` 返回 `true` 后，先等待 `200ms` 回读 `GetMonitorBrightness`；若回读值仍未下降（`after >= cur`），再等待 `400ms` 二次复读（与外接显示器实测约 250~400ms I2C 刷新耗时匹配）。
  - 回读成功且 `after <= min + 1 || after < cur`：判定 `Succeeded`，记录 `_saved[key] = cur`；
  - 回读成功且 `after >= cur`：判定 `IgnoredByMonitor`（写入被显示器忽略/假成功），**不**记录 `_saved`；
  - 回读接口本身失败：保守判定 `SucceededUnverified`（记录 `_saved`），兼容部分写有效但回读不稳定的老旧显示器；
  - 调暗前已满足 `cur <= min`：标记 `AlreadyMinimum`，不计为故障。
- **结构化报告**：`MonitorBrightness` 向上返回包含逐屏 `DisplayDimOutcome`（显示器标识、通道 DDC/WMI、状态枚举、原亮度/目标亮度/回读亮度）的聚合结果，同时服务于空闲自动调暗与一键测试调暗。
- **备选方案**：在 `IsSupported()` 启动探测时主动试写 `cur-1` 并恢复。放弃原因：启动时无故改写用户亮度可能引起部分屏幕轻微闪烁或触发 OSD 弹窗，且用户可能在运行中途才切换显示器模式；改为“自动调暗时回读校验 + 用户按需点一键测试”更无侵入且准确。

### 2. 异步后台硬件操作与状态机防重入隔离

- **决策**：硬件调暗/回读（约 200~600ms）与一键测试（保持 1.5s + 双向回读）均通过后台任务执行，避免在 WinForms UI 线程中 `Thread.Sleep` 造成窗体卡顿。
  - 在 `MonitorBrightness` 内使用同步锁串行化所有底层 DDC/WMI 访问；
  - 在 `IdleManager` 内维护并发门控（如 `_dimOpInFlight` 与 `_testInProgress`）：
    - 自动空闲到达阈值时异步触发 `DimToMinimum`，完成后派发回 UI 线程更新状态、电源策略与告警横幅；
    - 一键测试开始前记录当时是否原本处于空闲暗屏状态；测试期间拦截重复点击，并令 `OnTick()` / `PollInput()` 暂停触发空闲调暗或提前打断 1.5 秒暗屏保持；
    - 测试降至最低亮度后立即复用 `BrightnessState.Save` 落盘原始亮度，并在 `finally` 中恢复原亮度且清除临时持久化；若 1.5 秒期间程序退出或崩溃，`Disable()` / `RestoreOnCrash()` 同步读取该原始亮度执行还原。
- **备选方案**：直接在 UI 线程同步调用并禁用重绘。放弃原因：1.5 秒保持期间主窗体将出现“未响应”假死状态，且多屏时体验极差。

### 3. 全部调暗失效时的电源降级与非阻塞双通道告警

- **决策**：
  - `IdleManager` 区分三种未进入暗屏的情况：`AlreadyMinimum`（正常跳过，不告警不降级）、`NoSupportedDisplay`（维持原有无支持设备逻辑）、`AllFailedOrIgnored`（存在可读取显示器但全部调暗写入失败或回读未变化）。
  - 发生 `AllFailedOrIgnored` 时：
    - 置 `_dimVerificationFailed = true`，`ApplyPowerState()` 降级为 `ES_CONTINUOUS | ES_SYSTEM_REQUIRED`（释放 `ES_DISPLAY_REQUIRED`，避免屏幕常亮无法息屏）；
    - 通知 `Form1` 展示非阻塞双通道告警：
      1. 主窗口内展示持久琥珀色警告横幅，附「排查原因」点击说明（列出 OSD 省电/Eco 模式、DCR、低蓝光、HDR、OSD 锁、断电重置与线缆检查）；
      2. 若托盘图标可见且本轮故障尚未弹窗提醒，调用 `notifyIcon1.ShowBalloonTip` 弹出一次性去重气泡；
    - 只要多屏中有至少一台成功调暗，仍正常进入 `IsDimmed` 保护已暗屏幕恢复，同时可在主窗口提示部分屏幕未生效。
  - 当后续自动调暗重试成功、一键测试成功，或用户关闭再重新开启 Working 时，自动清除 `_dimVerificationFailed`、隐藏横幅、重置气泡去重标志并在工作时段内恢复 `ES_DISPLAY_REQUIRED`。

### 4. 托盘隐藏、单实例唤醒、`--startup` 区分与 `TaskbarCreated` 自愈

- **决策**（对齐参考项目 `E:\代码仓库\unlock` 的闭环语义）：
  - 在 `config.ini` 的 `[default]` 节新增可选键 `hide_tray`（默认 `false`）；
  - 隐藏入口：
    - 主窗口「隐藏托盘」按钮：隐藏托盘图标 + 隐藏主窗口 + 写 `hide_tray=true` + 弹出一次找回提示；
    - 托盘右键「隐藏托盘图标」菜单项：隐藏托盘图标 + 写 `hide_tray=true` + 弹出一次找回提示；
  - 唤醒恢复：再次双击 `Working.exe` 触发既有 `ShowEventName` 内核事件后，`Form1.RequestShowFromBackground()` 自动将 `hide_tray` 重置为 `false`、恢复 `notifyIcon1.Visible = true` 并置前主窗口；
  - 冷启动区分：命令行传入 `--startup` 时（由开机自启登记传入），遵守 `config.ini` 中的 `hide_tray` 保持静默无托盘；若为无 `--startup` 的手动双击冷启动，强制复位 `hide_tray=false` 并确保托盘可见，避免冷启动时出现“无窗口又无托盘”的失联错觉；
  - 任务栏重建自愈：在 `Form1` 重写 `WndProc` 监听 `RegisterWindowMessage("TaskbarCreated")`，仅在 `!_trayHidden && !_resourcesDisposed` 时重新绑定托盘可见状态（`Visible = false; Visible = true;`）。

### 5. 当前用户级开机自动启动（`HKCU\Run`）

- **决策**：新增独立静态类 `AutoStartManager.cs`，通过 `Microsoft.Win32.Registry.CurrentUser` 读写 `Software\Microsoft\Windows\CurrentVersion\Run` 下的 `Working` 键值，格式为 `"<exePath>" --startup`，其中 `<exePath>` 使用 `Environment.ProcessPath`（回退 `Application.ExecutablePath`）以兼容 .NET 8 单文件发布。
  - 界面复选框状态以真实注册表状态为准；
  - 启动/打开主窗口时若检测到注册表已存在 `Working` 项但路径与当前可执行文件不符（用户移动了便携目录），自动将其更新为当前路径并记录日志，确保绿色便携迁移后自启不断链。
- **备选方案**：Windows 任务计划程序（如 `unlock`）。放弃原因：`Working` 无需管理员提权运行，使用 `HKCU\Run` 无需 UAC、无外部命令行调用开销且完全满足需求。

### 6. 原生标题栏现代卡片主界面与动态 Tooltip

- **决策**：保留 `FormBorderStyle.FixedSingle`、`MaximizeBox = false` 与 Windows 原生标题栏（标题展示 `Working v{Version}`），纯 WinForms + 少量 GDI+ 细边框绘制实现清爽现代卡片层次：
  - 画布采用浅灰背景（`#F5F7FA`），内部由根 `TableLayoutPanel`（配合窗体 `AutoSize = true`、`AutoSizeMode = GrowAndShrink`）垂直组织 5 个区域：
    1. **顶部状态总览卡片**（白底 + 1px `#E2E8F0` 细边）：左侧显示语义状态圆点与加粗主状态（运行中·生效时段内 / 运行中·非工作时段 / 屏幕已调暗 / 媒体播放保护中 / 已暂停），次行显示实时空闲阈值（如 `空闲阈值：15 分钟（跟随系统）`）与屏幕能力（如 `外接屏 DDC/CI 可用`）；右侧放置醒目圆角/扁平主开关按钮（`开启` / `暂停`）；
    2. **动态调暗警告横幅**（琥珀浅底 `#FFFBEB` + `#F59E0B` 边框，平时 `Visible = false` 折叠不占位）：展示调暗失效摘要与「查看排查指引」链接按钮；
    3. **工作时间段卡片**（白底细边）：保留两个固定 `HH:mm:ss` 格式 `DateTimePicker`（含支持跨午夜的辅助说明）；
    4. **启动与常驻选项卡片**（白底细边）：三个 `CheckBox`——`启动时自动开启`（绑定 `auto_run`）、`启动后最小化到托盘`（绑定 `auto_mini`）、`开机自动启动`（绑定 `AutoStartManager`）；
    5. **底部操作栏**：左侧 `测试调暗`（执行中显示 `测试中...` 并禁用）、`隐藏托盘`；右侧 `退出`。
  - 仅在主窗口可见或核心状态变更时刷新顶部状态文本，后台隐藏零 UI 刷新开销；
  - 托盘 `notifyIcon1.Text` 随状态变更动态同步（如 `Working - 运行中（工作时段内）`、`Working - 屏幕已调暗`、`Working - 已暂停`），严格做 ≤63 字符安全截断，防止 WinForms `NotifyIcon.Text` 越界异常。

## Risks / Trade-offs

- **[测试调暗 1.5 秒期间意外退出或系统关机]** → 测试降暗后立即持久化原亮度至 `config.ini` 的 `[brightness]`，并在 `Disable()` / `RestoreOnCrash()` 中优先还原测试亮度；即便意外断电，下次启动也会由 `RestoreFromPreviousSession()` 自动恢复。
- **[多屏混合场景：一台正常调暗、一台被 OSD 锁死]** → 只要至少一台成功调暗，仍保持 `IsDimmed = true` 与 `ES_DISPLAY_REQUIRED` 确保已暗显示器正常响应键鼠恢复，同时在警告横幅中指明未生效的显示器名称与排查原因。
- **[DDC/CI 写后复读耗时波动]** → 采用 `200ms + 400ms` 两段复读策略并在后台线程执行；对不支持回读（回读返回失败）的显示器保守视为成功，避免误报。
- **[WinForms 动态隐藏警告横幅在高 DPI 下触发布局裁剪]** → 摒弃绝对像素硬编码坐标，全面采用 `TableLayoutPanel` + `Padding` + 窗体 `AutoSize(GrowAndShrink)`，在 100%/150%/200% DPI 下均能随横幅显隐自动调整窗体高度且不截断控件。
- **[托盘隐藏后用户忘记找回方式]** → 隐藏时弹出清晰模态提示告知“再次双击 `Working.exe` 即可恢复”，同时无 `--startup` 的手动冷启动与重复启动均会强制恢复托盘与主窗口，彻底杜绝失联。

## Migration Plan

- 完全向后兼容既有 `config.ini`；旧用户升级后 `hide_tray` 默认按 `false` 处理，无需手动修改配置；
- 若用户此前自行在 `shell:startup` 放了快捷方式，新界面的「开机自动启动」开关独立管理 `HKCU\Run`，在 `README.md` 提醒避免重复配置即可；
- 发版时按仓库规范同步更新 `CHANGELOG.md` 与 `Working.csproj` 版本号并执行 `dotnet build -c Release`（0 警告 0 错误）。
