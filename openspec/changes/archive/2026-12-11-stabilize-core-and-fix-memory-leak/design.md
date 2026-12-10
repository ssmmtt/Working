# Design

## Context

Working 是一个基于 .NET 8 WinForms 的轻量级单文件 Windows 桌面托盘工具，面向 `win-x86` 与 `win-x64` 绿色发布，采用主 STA 线程双定时器模型（50s 防休眠定时器与 5s/1s 空闲检测定时器）。

前期问题背景与动机见 [proposal.md](proposal.md)，各模块可观测行为契约见 `specs/` 下的四份规格文件。代码实施将以远端 `origin/master`（`2.8.0`，已包含 `cfb0380`“非工作时段交还系统电源计划”修复）作为统一基线。

## Goals / Non-Goals

**Goals:**
- 彻底消除长时间后台运行的 450 MB+ 内存泄漏，使进程工作集保持恒定低水位。
- 消除多显示器 DDC/CI 恢复死循环、串值、拔屏死锁以及笔记本 WMI 面板兼容性误判。
- 确保跨线程系统事件、休眠唤醒、异常崩溃、跨区域 12 小时制及 Windows 关机流程下行为可靠。
- 移除不必要的音频第三方依赖，压缩发布体积并清理构建脚本、CI 与死代码。

**Non-Goals:**
- 不新增自定义调暗目标亮度百分比或自定义空闲超时分钟数配置项，保持极简默认策略。
- 不将程序改造为后台 Windows Service 或引入独立的守护进程/网络通信。
- 不引入写文件日志轮转框架，调试日志仍采用按需开启的控制台输出（但防误杀）。

## Decisions

### D1：移除 `NAudio`，采用精简原生 WASAPI COM 接口重构 `MediaPlaybackGuard`

- **背景与原因**：通过反编译项目引用的 `NAudio.Wasapi.dll`（2.2.1）证实，`MMDevice.AudioSessionManager` 构造时会自动执行 `RefreshSessions()` 并调用 `IAudioSessionManager2.RegisterSessionNotification(new AudioSessionNotification(this))`。由于 `AudioSessionNotification` 持有 `parent`（`AudioSessionManager`）强引用，而被 Windows 音频服务作为 CCW 根强引用，未调用 `MMDevice.Dispose()` 时形成**跨托管/非托管边界的永久不可 GC 引用环**，每 5 秒泄漏一整套设备与会话对象。
- **方案设计**：
  1. 在 `Working.csproj` 中移除 `NAudio` 包依赖。
  2. 在 `MediaPlaybackGuard` 中定义最小原生 WASAPI COM 接口与 GUID（`CLSID_MMDeviceEnumerator`、`IMMDeviceEnumerator`、`IMMDeviceCollection`、`IMMDevice`、`IAudioEndpointVolume`、`IAudioSessionManager2`、`IAudioSessionEnumerator`、`IAudioSessionControl`、`IAudioSessionControl2`、`ISimpleAudioVolume`、`IAudioMeterInformation`），仅调用只读查询方法，**完全不注册 `RegisterSessionNotification`**。
  3. 遍历期间所有 COM 对象均在 `try / finally` 中显式调用 `Marshal.ReleaseComObject`（含 `IMMDeviceEnumerator`、`IMMDeviceCollection`、`IMMDevice`、`IAudioEndpointVolume`、`IAudioSessionManager2`、`IAudioSessionEnumerator`、`IAudioSessionControl`、`IAudioSessionControl2`、`ISimpleAudioVolume`、`IAudioMeterInformation`）。
  4. 设备级静音检测：通过 `IMMDevice.Activate(IID_IAudioEndpointVolume)` 查询 `GetMute(out bool muted)`；若为 `true`（或在失败时安全降级为未静音），跳过该设备全部会话。
  5. 按进程防抖与宽限状态机：
     - 移除全局 `_lastAnyAudibleUtc`。
     - 维护 `Dictionary<uint, SessionTrack>`，记录 `ConsecutiveAudible`（连续有声次数）、`Confirmed`（达到 2 次采样即置 `true`）及 `LastAudibleUtc`。
     - 每次扫描收集当前所有活跃且未静音会话的 `pid` 集合 `activePids`；对不在 `activePids` 中的历史 `pid` 立即清理（确保暂停或关闭播放器后立刻退出 3 分钟宽限）。
     - 若某活跃会话 `peak > PeakThreshold`，递增 `ConsecutiveAudible`，达到 `>= 2` 时标记 `Confirmed = true` 并更新 `LastAudibleUtc = now`，判定播放中；若当前静音但 `Confirmed && now - LastAudibleUtc < SilentGapHold`，继续判定播放中；否则若未确认且当前静音则归零 `ConsecutiveAudible`。
- **备选方案与权衡**：
  - *备选：改为仅引用 `NAudio.Wasapi` 并严格 `using Dispose()`*。虽可解除引用环，但每 5 秒仍会反复向 Windows 音频服务做无意义的通知注册/注销 RPC 往返，且 NAudio 内部未对多数 COM 接口做确定性 `ReleaseComObject`，同时保留了第三方包体积。因此选择原生精简 WASAPI COM 方案。

### D2：`DdcBrightness` 两阶段匹配恢复与有限重试放弃机制

- **方案设计**：
  1. **两阶段匹配**：`Restore()` 在单次 `ForEach` 枚举出全部物理显示器句柄后（确保全部句柄最终由 `finally` 中 `DestroyPhysicalMonitor` 释放）：
     - **阶段 1（精确匹配）**：对所有在 `pending` 字典中精确命中 `key` 的显示器执行 `TryRestoreWithVerify(handle, saved)`，成功则 `pending.Remove(key)`；未命中精确 key 的显示器先通过 `GetMonitorBrightness` 探测是否支持 DDC，仅将支持 DDC 的句柄加入 `unmatchedDdc` 列表（天然过滤掉不支持 DDC 的笔记本内置屏）。
     - **阶段 2（受控兜底）**：若 `pending.Count > 0`，将 `pending` 剩余条目转为队列，逐一与 `unmatchedDdc` 配对执行 `TryRestoreWithVerify`，成功时**必须执行 `pending.Remove(pendingKey)`**，彻底消除永久 `IsDimmed = true` 死循环与多屏串值。
  2. **重试上限与拔屏放弃**：在 `DdcBrightness` / `MonitorBrightness` 侧追踪连续恢复失败次数（`MaxRestoreRetries = 10`，约对应 10 秒 1s 轮询）。当所有待恢复设备均无法完成恢复且连续失败达上限时，主动清空残留 `_saved` 与持久化 `[brightness]`，退出 `IsDimmed` 并打印明确日志，避免拔掉外接屏后永久卡死阻塞笔记本内置屏。
  3. **长名称与特殊字符安全编解码**：`BrightnessState` 写入 `ddc` 键值时对显示器名称执行 `Uri.EscapeDataString`，读取时执行 `Uri.UnescapeDataString`（对旧版无转义历史记录完全向后兼容），避免名称含 `;` 或 `|` 时切分错误。

### D3：`WmiBrightness` 硬件兼容加固与资源释放

- **方案设计**：
  1. 入口守卫：`DimToMinimum()` 开头增加 `if (IsDimmed) return true;`。
  2. 读取真实最低亮度档位：查询 `WmiMonitorBrightness` 时同时读取 `CurrentBrightness` 与 `Level`（`byte[]`），取 `Level` 最小值（数组为空或不可读时退回 `0`）作为目标最低亮度 `minLevel`；若 `current <= minLevel` 则返回 `false` 跳过调暗。
  3. 消除 `Timeout=5` 立即回读竞态：调用 `WmiSetBrightness` 时 `Timeout` 改为 `(uint)0`；回读前若首次读取未到位，休眠短暂时间（例如 `150ms`）再复读一次；调暗验收条件改为 `after <= minLevel + 1`，恢复验收条件保持 `after >= target - 1`；通过先检查 `outParams?.Properties` 是否包含 `ReturnValue` 避免 `void` 方法抛 `ManagementException`。
  4. 资源与连接复用：所有 `searcher.Get()` 均以 `using var results = searcher.Get();` 释放并确保异常/提前 `return` 时完整释放集合；单次操作内复用一个 `ManagementScope`；仅在 `AppLog.Enabled` 为 `true` 时执行 `LogProbe()` 与操作前冗余亮度日志查询。

### D4：`SystemIdleTimeout` 升级为 `powrprof.dll` 官方 API 与缓存

- **方案设计**：
  1. 移除手写注册表路径（含非标准 GUID），改用 P/Invoke 调用 `powrprof.dll` 的 `PowerGetActiveScheme`（配合 `kernel32.dll` `LocalFree` 释放非托管 `IntPtr`）和 `PowerReadACValueIndex` / `PowerReadDCValueIndex`，使用标准 `GUID_VIDEO_SUBGROUP (7516b95f-f776-4464-8c53-06167f40cc99)` 与 `GUID_VIDEO_POWERDOWN_TIMEOUT (3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e)`。
  2. 保持“返回 `0`（系统设为从不）或读取失败时返回 `null` 由上层默认 30 分钟”的行为，但在日志中明确区分“系统设为从不”与“API 读取失败”。
  3. 增加短期结果缓存（如 30 秒，并在收到 `PowerModeChanged` 时通过 `InvalidateCache()` 立即失效），减少每 5 秒轮询时的重复系统调用。
  4. 修正超时日志格式化，支持 `>= 1` 小时（输出 `H:mm:ss` 或 `mm:ss`）。

### D5：`IdleManager` 冷却退避、跨线程事件、`SendInput` 与异常兜底

- **方案设计**：
  1. **调暗失败/无需调暗退避**：维护 `_nextDimRetryUtc`（冷却 `TimeSpan.FromSeconds(60)`）。当 `_canDim == false` 或 `DimToMinimum()` 返回 `false` 时，设置退避窗口；在冷却期内不再重复调用硬件调暗接口；用户产生真实新活动时重置退避，同时支持在显示器重新就绪后再次尝试。
  2. **自动重试与生命周期**：
     - `PollInput()` 中若 `_brightness.Restore()` 失败（仍 `IsDimmed`），立即设置 `_pendingLocalRestore = true`，使其在后续 1s 轮询中自动重试直至成功或触发 D2 的放弃上限。
     - 将 `_enabled`、`_remoteSessionActive`、`_suppressRestore`、`_pendingLocalRestore` 声明为 `volatile`；`Enable()` 使用 `SystemInformation.TerminalServerSession` 初始化 `_remoteSessionActive` 与 `_suppressRestore`。
     - 订阅 `SystemEvents.PowerModeChanged`：收到 `PowerModes.Resume` 时重置 `_lastActivity = DateTime.UtcNow`、刷新 `_lastInputTick` 并清空退避；收到 `PowerModes.PowerStatusChange` 时失效 `SystemIdleTimeout` 缓存。
     - `Dispose()` 中取消 `SessionSwitch` 与 `PowerModeChanged` 订阅，停止并调用 `_timer.Dispose()`。
  3. **`SendInput` 与自发输入时间窗过滤**：
     - 使用 `user32.dll` `SendInput` 注入 2 个键盘 `INPUT` 事件（`VK_F24` 按下与抬起，`dwFlags` 分别为 `0` 与 `KEYEVENTF_KEYUP`，移除 `KEYEVENTF_EXTENDEDKEY`）。
     - 在 `SendInput` 调用前读取 `tickBefore`，调用后读取 `tickAfter`；记录合成输入窗口 `[_syntheticStartTick, _syntheticEndTick + 50ms]`。`PollInput()` 收到新 tick 时若落在该短窗口内即判定为自发 F24 忽略，规避系统 15.6ms 时钟边界导致误唤醒屏幕。
  4. **全局未捕获异常兜底**：在 `Program.Main` 中绑定 `Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)`、`Application.ThreadException` 与 `AppDomain.CurrentDomain.UnhandledException`，通过静态/弱引用持有当前恢复回调，在异常终止前尽力调用一次亮度恢复。

### D6：配置、时段、窗口交互、调试日志与工程构建

- **配置与路径**：
  - `IniConfig` 移入 `namespace Working`，P/Invoke 显式指定 `CharSet = CharSet.Unicode`，`WritePrivateProfileString` 返回 `bool`，`ReadKey` 缓冲区扩大至 `4096`（支持多显示器长值）。
  - 统一使用 `Path.Combine(AppContext.BaseDirectory, "config.ini")`（兼容 .NET 8 单文件发布）。
  - 读取 `auto_run` / `auto_mini` / `debug` 时使用 `StringComparison.OrdinalIgnoreCase`。
- **时段与 `DateTimePicker`**：
  - `dateTimePicker1` / `dateTimePicker2` 改为 `Format = DateTimePickerFormat.Custom`、`CustomFormat = "HH:mm:ss"`，改绑 `ValueChanged` 事件；在 `LoadConfig()` 期间设置 `_isLoadingConfig = true` 屏蔽回写；移除无效的 `label1.Focus()`。
  - `ParseTime` 使用 `TimeSpan.TryParseExact(s, ["H\\:mm\\:ss", "HH\\:mm\\:ss"], CultureInfo.InvariantCulture, out var ts)`，失败回退默认 `00:00:00` / `23:59:59`；保存固定写 `ts.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)`。
  - `InWorkHours()` 取当前时间整秒 `var nowSec = new TimeSpan(now.Hours, now.Minutes, now.Seconds);`：当 `_startTime <= _endTime` 时返回 `nowSec >= _startTime && nowSec <= _endTime`；当 `_startTime > _endTime`（跨午夜）时返回 `nowSec >= _startTime || nowSec <= _endTime`。
- **窗体与托盘交互**：
  - `Form1_FormClosing` 仅在 `e.CloseReason == CloseReason.UserClosing` 时执行 `Hide(); e.Cancel = true;`；托盘「退出」调用 `Application.Exit()`，在 `Form1.Dispose` 中安全释放 `_power` 与缓存的 `_iconOn` / `_iconOff`。
  - 窗体设置 `FormBorderStyle = FormBorderStyle.FixedSingle`，移除硬编码像素的 `MinimumSize` 与 `MaximumSize`，由 WinForms `AutoScaleMode.Font` 按系统 DPI 正确缩放。
  - 托盘右键菜单提供：动态切换项（开启中显示「暂停 Working」，关闭中显示「开启 Working」）、`显示主窗口`、分隔线、`退出`；窗体 `this.Icon` 与 `notifyIcon1.Icon` 同步切换。
- **单实例唤起**：
  - `Program.Main` 调整为先执行 `ApplicationConfiguration.Initialize()`，再用专属互斥锁 `Local\Working_SingleInstance_675BC0A3` 检测单实例。
  - 首实例创建命名内核事件 `EventWaitHandle`（`Local\Working_ShowMainWindow_675BC0A3`，`AutoReset`）并通过 `ThreadPool.RegisterWaitForSingleObject` 监听；隐藏启动时预先 `CreateHandle()` 保证 `BeginInvoke` 可用。第二实例检测到互斥锁已存在时通过 `EventWaitHandle.OpenExisting` 触发 `Set()` 通知已有实例在 UI 线程恢复显示并置前主窗口，规避了 `ShowInTaskbar=false` 隐藏窗体收不到 `HWND_BROADCAST` 的问题；仅在无法触发时回退弹窗。
- **调试日志**：
  - `AppLog.Initialize(string[] args, IniConfig config)` 检测启动参数包含 `--debug`（忽略大小写）或 `config.ReadKey("debug")` 为 `true`（默认关闭，不自动写入 `config.ini`）。
  - 仅在调用 `AllocConsole()` 创建独立调试控制台窗口时，使用 `GetConsoleWindow()` + `GetSystemMenu()` + `DeleteMenu(..., SC_CLOSE, MF_BYCOMMAND)` 禁用关闭按钮，避免误关黑框杀死主程序。
- **工程与 CI 清理**：
  - 删除 `Working.csproj` 中多余的 `<Content Include="Resources\work_off.ico" />`、`<Compile Remove="_audio_diag/**" />` 以及 `NAudio` 包引用，清理工作区遗留的 `_audio_diag/` 空目录。
  - 修复 `build.ps1` 中 `Remove-Item -Force` 为 `Remove-Item -Recurse -Force` 防止遇到子目录卡住。
  - 更新 `.github/workflows/build_release.yml` 至 `actions/setup-dotnet@v4` 与 `softprops/action-gh-release@v2`，并修正单行 tag 注释提取脚本（避免首行含注释时被错误丢弃）。

## Risks / Trade-offs

- **[原生 WASAPI COM 接口 vtable 布局精确性风险]** → 严格对照 Windows SDK `mmdeviceapi.h`、`audiopolicy.h`、`endpointvolume.h` 官方头文件的接口继承顺序与方法签名编写，并在 `win-x64` 与 `win-x86` 双架构发布包上实测音频播放、静音、暂停及长时间内存占用曲线。
- **[SendInput 50ms 自发输入容差窗极低概率吞掉紧随 F24 后的首次真实键鼠动作]** → 50ms 远短于人类连续移动鼠标或打字周期，即便首毫秒事件恰好重合，后续微秒级连续移动仍会立刻在 1s 内唤醒屏幕，远优于自发 F24 误亮屏的负面体验。
- **[不同 OEM 笔记本 WMI 驱动对 `Timeout=0` 响应差异]** → 结合 `Level[0]` 最小值读取与短暂延迟二次回读校验，并在调用 `WmiSetBrightness` 未抛异常且 `after <= minLevel + 1` 时即判定成功，兼顾即时切换与渐变面板。
- **[外接屏拔出 10 次重试放弃后，若用户同次会话内立即插回同一暗屏显示器，不会自动补恢复]** → 该策略为明确取舍（方案 1），换取不阻塞笔记本内置屏与不误覆盖用户手动亮度的简洁稳定性；显示器硬件 OSD 或重启软件后可立即恢复。
- **[本地分支落后 `origin/master` 2 个提交]** → 实施任务第一步先显式执行同步远端基线并核对差异，移除 `cfb0380` 遗留死代码，确保所有后续修改建立在最新代码之上。

## Migration Plan

1. **基线同步**：实施前在工作区执行 `git pull --ff-only` 同步 `origin/master`（2.8.0），核对 `IdleManager.cs` 的 `UpdatePowerState` 逻辑已合入，并清理 `Form1.Designer.cs` 中未使用的 `wake_up()` 代码。
2. **配置向下兼容**：现有用户的 `config.ini`（`auto_run`、`auto_mini`、`start_time`、`end_time` 以及 `[brightness]` 节）保持原路径与原键名，启动时自动平滑读取，无需手工迁移。
3. **发布验证**：运行 `./build.ps1` 验证 `win-x86` 与 `win-x64` 单文件构建成功、体积明显下降且零编译警告，并执行内存长稳测试与核心场景验证。
