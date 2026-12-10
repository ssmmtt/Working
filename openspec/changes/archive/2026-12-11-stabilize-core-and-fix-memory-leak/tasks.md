# Tasks

## 1. 基线同步与工程依赖清理

- [x] 1.1 同步远端 `origin/master`（`2.8.0`）至当前分支，清理 `cfb0380` 误引入 `Form1.Designer.cs` 的未使用 `wake_up()` 与 `keybd_event` 死代码，验证 `git status` 干净且 `dotnet build` 无错误
- [x] 1.2 更新 `Working.csproj`：移除 `NAudio` NuGet 引用、删除冗余 `<Content Include="Resources\work_off.ico" />` 与 `<Compile Remove="_audio_diag/**" />`，并清理工作区残留 `_audio_diag/` 目录；确认 `Working.csproj` 仅保留 `System.Management` 依赖

## 2. 根治内存泄漏与重构原生 WASAPI 媒体检测

- [x] 2.1 在 `MediaPlaybackGuard.cs` 中实现精简原生 WASAPI COM 接口声明（`IMMDeviceEnumerator`、`IMMDeviceCollection`、`IMMDevice`、`IAudioEndpointVolume`、`IAudioSessionManager2`、`IAudioSessionEnumerator`、`IAudioSessionControl`、`IAudioSessionControl2`、`ISimpleAudioVolume`、`IAudioMeterInformation`），仅只读枚举且不注册 `RegisterSessionNotification`，在 `finally` 中对所有 COM 接口调用 `Marshal.ReleaseComObject`，验证编译通过（0 警告 0 错误）
- [x] 2.2 在 `MediaPlaybackGuard.cs` 中实现设备整机静音跳过、移除全局 `_lastAnyAudibleUtc` 兜底、按进程连续 2 次采样有声防抖确认以及活跃会话 3 分钟静音宽限与即时清理逻辑；在开启调试日志时验证：单次短促提示音不触发保护、持续播放 2 次采样后触发保护、暂停播放器或整机静音后下次采样立即退出保护

## 3. 配置存储、外部化日志与持久化安全编解码

- [x] 3.1 重构 `ConfigClass.cs`（`IniConfig` 移入 `namespace Working`）：P/Invoke 升级为 `CharSet.Unicode`、修正 `WritePrivateProfileString` 返回类型为 `bool`、扩大 `ReadKey` 缓冲区至 `4096`，统一 `Form1.cs` 与 `BrightnessState.cs` 的配置路径为 `Path.Combine(AppContext.BaseDirectory, "config.ini")`；验证含中文路径及超过 256 字符的多屏配置可无损读写
- [x] 3.2 更新 `BrightnessState.cs` 对显示器名称执行 `Uri.EscapeDataString` / `Uri.UnescapeDataString` 安全编解码并兼容旧版未编码数据，验证含 `;`、`|`、中文字符的显示器名称往返保存和读取准确无误
- [x] 3.3 改造 `AppLog.cs` 支持通过启动参数 `--debug` 或 `config.ini` 中 `debug=true` 开启调试日志（默认关闭且不写入默认配置），并在 `AllocConsole()` 创建独立控制台时禁用控制台窗口关闭按钮；验证命令行 `--debug`、配置 `debug=true` 及关闭按钮禁用行为生效，并同步更新 `README.md` 中的调试日志说明

## 4. 多显示器亮度控制与电源超时可靠化

- [x] 4.1 重构 `DdcBrightness.cs` 的 `Restore()` 为两阶段匹配（阶段 1 精确匹配并移除 `pending`，阶段 2 仅对未匹配且支持 DDC 的显示器兜底并移除 `pending`），并在 `MonitorBrightness.cs` / `DdcBrightness.cs` 中加入连续恢复失败上限（约 10 次）放弃残留状态与清除持久化逻辑；验证显示器重排后恢复即退出 `IsDimmed` 且模拟不可达外接屏达到重试上限后自动清除残留
- [x] 4.2 加固 `WmiBrightness.cs`：补充 `DimToMinimum()` 入口 `if (IsDimmed) return true;` 守卫、读取 `WmiMonitorBrightness.Level` 最小值作为最低档、`WmiSetBrightness` 使用 `Timeout=0` 并加入短暂延迟复读容错、安全检测 `ReturnValue` 属性、`using` 释放所有 `ManagementObjectCollection`、复用 `ManagementScope` 且仅在开启日志时执行探测；验证无编译警告且在支持 WMI 的设备上调暗/恢复正常
- [x] 4.3 重写 `SystemIdleTimeout.cs` 改用 `powrprof.dll`（`PowerGetActiveScheme` + `LocalFree`、`PowerReadACValueIndex` / `PowerReadDCValueIndex`）读取标准显示超时 GUID，增加短期缓存与失效方法，并修复超 1 小时日志格式化；验证未修改过的系统默认电源方案与 ≥ 1 小时超时的日志输出均准确

## 5. 空闲状态机、防休眠输入与生命周期加固

- [x] 5.1 完善 `IdleManager.cs` 状态机与硬件退避：在 `PollInput()` 恢复失败时设置 `_pendingLocalRestore = true` 触发自动重试；为无支持调暗硬件、屏幕本已最低或调暗失败增加 60 秒冷却退避；将跨线程事件标志声明为 `volatile` 并在 `Enable()` 中按 `SystemInformation.TerminalServerSession` 初始化远程会话态；验证调暗失败后不再每 5 秒高频调用硬件
- [x] 5.2 在 `IdleManager.cs` 中订阅 `SystemEvents.PowerModeChanged`（`Resume` 时重置空闲计时与退避、`PowerStatusChange` 时失效电源超时缓存），在 `Dispose()` 中取消所有 `SystemEvents` 订阅并调用 `_timer.Dispose()`；验证 `IdleManager` 释放后无残留事件订阅
- [x] 5.3 将 `IdleManager.KeepAlive()` 的模拟按键从 `keybd_event` 升级为 `SendInput`（移除 `VK_F24` 的 `KEYEVENTF_EXTENDEDKEY`），并实现发送前后时间窗（+50ms 容差）自发输入过滤；验证已调暗状态下 F24 发送不会误唤醒屏幕
- [x] 5.4 在 `Program.cs` 中注册 `Application.ThreadException` 与 `AppDomain.CurrentDomain.UnhandledException` 兜底钩子，异常终止前尽力执行一次亮度恢复并记录日志；验证异常兜底回调链路可正常编译并绑定

## 6. 窗口、时段兼容、托盘交互与单实例唤起

- [x] 6.1 重构 `Form1.cs` 与 `Form1.Designer.cs` 时段逻辑：`DateTimePicker` 设为 `Format = Custom`、`CustomFormat = "HH:mm:ss"` 并改绑 `ValueChanged`（加载配置期间屏蔽回写、移除 `label1.Focus()`）；`ParseTime` 改用 `TimeSpan.TryParseExact` 容错回退；`InWorkHours()` 按整秒比较并支持 `start > end` 跨午夜时段；验证英文 12 小时制区域格式、损坏配置、`23:59:59.xxx` 及 `22:00:00 ~ 06:00:00` 均表现符合规格
- [x] 6.2 修复 `Form1.cs` 与 `Form1.Designer.cs` 生命周期与高 DPI 布局：`FormClosing` 仅拦截 `CloseReason.UserClosing`，放行关机/注销/重启；退出改为 `Application.Exit()` 并在 `Form1.Dispose` 中释放 `_power` 与缓存的 `Icon`；将窗体改为 `FormBorderStyle.FixedSingle` 并移除硬编码像素 `MinimumSize`/`MaximumSize`；同步更新窗体与托盘图标，扩展托盘右键菜单为「开启/暂停 Working」「显示主窗口」「退出」；验证托盘切换与退出流程无异常
- [x] 6.3 重构 `Program.cs` 与 `Form1.cs` 单实例逻辑：先调用 `ApplicationConfiguration.Initialize()`，使用专属互斥锁名称与命名 `EventWaitHandle`（`ThreadPool.RegisterWaitForSingleObject` + `BeginInvoke`）实现重复启动时唤醒并置前托盘中已运行主窗口；验证二次双击可执行文件能拉起隐藏的主窗口并安全退出第二进程，并同步更新 `README.md` 功能与配置说明

## 7. 构建脚本、CI 升级与整体验收

- [x] 7.1 修复 `build.ps1` 目录清理命令补充 `-Recurse` 防止遇子目录失败，并升级 `.github/workflows/build_release.yml` 至 `actions/setup-dotnet@v4`、`softprops/action-gh-release@v2` 及修复单行 tag 注释提取逻辑；验证脚本语法与工作流 YAML 合法
- [x] 7.2 执行 `dotnet build -c Release` 与 `./build.ps1` 构建 `win-x86` 和 `win-x64` 单文件发布包，核对 0 警告 0 错误且产物体积较移除 `NAudio` 前显著下降
- [x] 7.3 启动发布的 `Working_x64.exe --debug` 执行端到端冒烟与内存长稳验证：确认无启动崩溃、媒体播放防抖/静音过滤生效、工作时段/托盘菜单/单实例唤起正常，且连续多次 5 秒媒体轮询期间工作集内存平稳无持续增长
