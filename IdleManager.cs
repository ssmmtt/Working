using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Working
{
    internal enum WorkingRuntimePhase
    {
        Disabled,
        OutsideWorkHours,
        ActiveMonitoring,
        MediaPlaying,
        Dimmed,
        TestingDim,
    }

    internal sealed record DimFailureAlert(
        string Summary,
        string DetailedMessage,
        IReadOnlyList<DisplayDimOutcome> FailedDisplays);

    internal sealed record IdleStatusSnapshot(
        bool Enabled,
        WorkingRuntimePhase Phase,
        TimeSpan IdleThreshold,
        bool UsingDefaultThreshold,
        DisplaySupportSummary DisplaySupport,
        DimFailureAlert? ActiveFailureAlert);

    /// <summary>
    /// 空闲检测、DDC/WMI 调暗/恢复亮度、F24 防离开与系统会话/电源生命周期管理。
    /// </summary>
    internal sealed class IdleManager : IDisposable
    {
        private const uint ES_CONTINUOUS = 0x80000000;
        private const uint ES_SYSTEM_REQUIRED = 0x00000001;
        private const uint ES_DISPLAY_REQUIRED = 0x00000002;

        private const uint InputKeyboard = 1;
        private const ushort VK_F24 = 0x87;
        private const uint MAPVK_VK_TO_VSC = 0;
        private const uint KeyeventfKeyup = 0x0002;
        private const uint SyntheticTickGraceMs = 50;

        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan DimmedPollInterval = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan DefaultThreshold = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan KeepAliveInputGrace = TimeSpan.FromSeconds(45);
        private static readonly TimeSpan DimRetryCooldown = TimeSpan.FromSeconds(60);

        [StructLayout(LayoutKind.Sequential)]
        private struct LastInputInfo { public uint cbSize; public uint dwTime; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public uint type;
            public InputUnion u;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MouseInput mi;
            [FieldOffset(0)] public KeybdInput ki;
            [FieldOffset(0)] public HardwareInput hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeybdInput
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HardwareInput
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        private readonly MonitorBrightness _brightness = new();
        private readonly System.Windows.Forms.Timer _timer = new();
        private readonly Action<Action>? _uiDispatcher;

        private DateTime _lastActivity;
        private DateTime _nextDimRetryUtc = DateTime.MinValue;
        private uint _lastInputTick;
        private bool _hasLastInputTick;
        private uint _syntheticStartTick;
        private uint _syntheticEndTick;
        private bool _hasSynthetic;
        private bool _canDim;
        private bool _dimVerificationFailed;
        private bool _alertNotifiedInCycle;
        private DisplaySupportSummary _displaySupport = new(false, 0, false);
        private DimFailureAlert? _activeFailureAlert;
        private Func<bool>? _inWorkHours;
        private bool _wasInWorkHours;
        private bool _wasMediaPlaying;
        private DateTime _lastDimmedLog;
        private DateTime _lastMediaLog;
        private bool _disposed;
        private CancellationTokenSource? _testCts;
        private WorkingRuntimePhase _lastPublishedPhase = WorkingRuntimePhase.Disabled;
        private TimeSpan _lastPublishedThreshold = DefaultThreshold;

        private volatile bool _enabled;
        private volatile bool _pendingLocalRestore;
        private volatile bool _suppressRestore;
        private volatile bool _remoteSessionActive;
        private volatile bool _pendingResumeReset;
        private volatile bool _dimOpInFlight;
        private volatile bool _testInProgress;

        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo i);
        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint nInputs, Input[] pInputs, int cbSize);
        [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);

        public event Action<IdleStatusSnapshot>? StatusChanged;
        public event Action<DimFailureAlert>? DimFailureAlertRaised;

        public bool IsTestInProgress => _testInProgress;

        public IdleManager(Action<Action>? uiDispatcher = null)
        {
            _uiDispatcher = uiDispatcher;
            _timer.Tick += (_, _) => OnTick();
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
        }

        public IdleStatusSnapshot GetStatusSnapshot()
        {
            var sys = SystemIdleTimeout.GetIdleThreshold();
            TimeSpan threshold = sys ?? DefaultThreshold;
            bool usingDefault = sys == null;
            return new IdleStatusSnapshot(
                _enabled,
                ComputeCurrentPhase(),
                threshold,
                usingDefault,
                _displaySupport,
                _activeFailureAlert);
        }

        /// <summary>后台探测当前受支持显示器能力并刷新主界面状态（不修改屏幕亮度）。</summary>
        public void RefreshDisplaySupportAsync()
        {
            if (_disposed) return;

            Task.Run(() =>
            {
                var support = _brightness.ProbeSupport();
                DispatchToUi(() =>
                {
                    if (_disposed) return;
                    _displaySupport = support;
                    _canDim = support.AnySupported;
                    if (_enabled)
                        UpdatePowerState(_inWorkHours?.Invoke() == true);
                    NotifyStatusChanged(force: true);
                });
            });
        }

        public void Enable(Func<bool> inWorkHours)
        {
            if (_disposed) return;

            _inWorkHours = inWorkHours;
            _enabled = true;
            _hasSynthetic = false;
            _wasInWorkHours = false;
            _wasMediaPlaying = false;
            _pendingLocalRestore = false;
            _pendingResumeReset = false;
            _nextDimRetryUtc = DateTime.MinValue;
            _dimVerificationFailed = false;
            _activeFailureAlert = null;
            _alertNotifiedInCycle = false;

            bool isRemote = SystemInformation.TerminalServerSession;
            _remoteSessionActive = isRemote;
            _suppressRestore = isRemote;

            MediaPlaybackGuard.Reset();
            RefreshInputTickBaseline();
            _lastActivity = DateTime.UtcNow;

            _displaySupport = _brightness.ProbeSupport();
            _canDim = _displaySupport.AnySupported;

            // 上次调暗后异常关机时，显示器硬件亮度可能仍为最低；非远程会话启动后立即尝试恢复
            if (!isRemote && _brightness.RestoreFromPreviousSession() && _brightness.IsDimmed)
                _pendingLocalRestore = true;

            var sys = SystemIdleTimeout.GetIdleThreshold();
            AppLog.Print("空闲", sys == null
                ? $"调暗阈值默认 {DefaultThreshold.TotalMinutes:F0} 分钟"
                : $"调暗阈值 {sys.Value.TotalSeconds:F0}s（跟随系统电源）");

            UpdatePowerState(_inWorkHours?.Invoke() == true);
            SetPollInterval();
            _timer.Start();
            AppLog.Print("空闲", $"已启用，检测间隔 {_timer.Interval} ms{(isRemote ? "（远程会话）" : "")}");
            NotifyStatusChanged(force: true);
        }

        public void Disable()
        {
            _enabled = false;
            _timer.Stop();
            CancelActiveTest();
            MediaPlaybackGuard.Reset();
            _brightness.Restore();
            SetThreadExecutionState(ES_CONTINUOUS);
            NotifyStatusChanged(force: true);
        }

        /// <summary>进程发生未捕获异常时尽力恢复屏幕亮度与电源状态。</summary>
        public void RestoreOnCrash()
        {
            try
            {
                _enabled = false;
                CancelActiveTest();
                if (_brightness.IsDimmed)
                    _brightness.Restore();
                SetThreadExecutionState(ES_CONTINUOUS);
            }
            catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            Disable();
            _timer.Dispose();
        }

        /// <summary>
        /// 执行手动一键测试调暗：与空闲状态机防重入隔离，后台调暗至最低保持 1.5 秒并自动恢复。
        /// 若正在执行调暗或测试，返回 null。
        /// </summary>
        public async Task<DimTestReport?> RunDimTestAsync()
        {
            if (_disposed || _testInProgress || _dimOpInFlight)
                return null;

            _testInProgress = true;
            var cts = new CancellationTokenSource();
            _testCts = cts;
            NotifyStatusChanged(force: true);

            DimTestReport? report = null;
            DisplaySupportSummary? refreshedSupport = null;

            try
            {
                (report, refreshedSupport) = await Task.Run(async () =>
                {
                    var r = await _brightness.RunDimTestAsync(cts.Token).ConfigureAwait(false);
                    var s = _brightness.ProbeSupport();
                    return (r, s);
                });
            }
            finally
            {
                _testInProgress = false;
                if (ReferenceEquals(_testCts, cts))
                    _testCts = null;
                cts.Dispose();

                if (!_disposed)
                {
                    if (refreshedSupport != null)
                    {
                        _displaySupport = refreshedSupport;
                        _canDim = refreshedSupport.AnySupported;
                    }

                    RefreshInputTickBaseline();
                    _lastActivity = DateTime.UtcNow;
                    _nextDimRetryUtc = DateTime.MinValue;

                    if (report != null)
                        ApplyTestOutcome(report);

                    if (_enabled)
                    {
                        _pendingLocalRestore = _brightness.IsDimmed;
                        UpdatePowerState(_inWorkHours?.Invoke() == true);
                        SetPollInterval();
                    }

                    NotifyStatusChanged(force: true);
                }
            }

            return report;
        }

        public void KeepAlive()
        {
            if (!_enabled || _disposed || _testInProgress) return;

            ApplyPowerState();

            // 用户近期有真实键鼠操作（打游戏、办公等）时不模拟按键，避免干扰前台应用
            if (HasRecentRealInput(KeepAliveInputGrace))
                return;

            // F24：普通键盘无实体键，且不会像 F15(0x7E) 被 Xshell 当成 ~ 字符
            ushort scan = (ushort)MapVirtualKey(VK_F24, MAPVK_VK_TO_VSC);
            Input[] inputs =
            [
                CreateKeyInput(VK_F24, scan, 0),
                CreateKeyInput(VK_F24, scan, KeyeventfKeyup),
            ];

            uint startTick = unchecked((uint)Environment.TickCount);
            uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
            uint endTick = unchecked((uint)Environment.TickCount);

            if (sent == inputs.Length)
            {
                MarkSynthetic(startTick, endTick);
                AppLog.Print("防休眠", "F24");
            }
            else
            {
                AppLog.Print("防休眠", $"SendInput F24 返回 {sent}/{inputs.Length}");
            }
        }

        public void NotifyScheduleChanged()
        {
            if (_disposed) return;
            if (_enabled)
                UpdatePowerState(_inWorkHours?.Invoke() == true);
            NotifyStatusChanged(force: true);
        }

        private void OnTick()
        {
            if (!_enabled || _disposed || _testInProgress) return;

            if (_pendingResumeReset)
            {
                _pendingResumeReset = false;
                RefreshInputTickBaseline();
                _lastActivity = DateTime.UtcNow;
                _hasSynthetic = false;
                _nextDimRetryUtc = DateTime.MinValue;
            }

            bool inWorkHours = _inWorkHours?.Invoke() == true;

            if (_pendingLocalRestore)
            {
                _pendingLocalRestore = false;
                RefreshInputTickBaseline();
                _lastActivity = DateTime.UtcNow;
                _nextDimRetryUtc = DateTime.MinValue;
                if (_brightness.IsDimmed)
                {
                    _brightness.Restore();
                    if (_brightness.IsDimmed)
                    {
                        AppLog.Print("空闲", "恢复亮度未完成，将自动重试");
                        _pendingLocalRestore = true;
                    }
                    else
                    {
                        AppLog.Print("空闲", "已恢复亮度或结束残留重试");
                    }
                }
            }

            if (!inWorkHours)
            {
                if (_brightness.IsDimmed)
                {
                    _brightness.Restore();
                    if (_brightness.IsDimmed)
                        _pendingLocalRestore = true;
                    AppLog.Print("空闲", "已离开工作时间段，恢复亮度");
                }
                else if (_wasInWorkHours)
                {
                    AppLog.Print("空闲", "已离开工作时间段");
                }

                // 交还系统电源计划，允许系统超时息屏
                UpdatePowerState(false);
                _wasInWorkHours = false;
                SetPollInterval();
                NotifyStatusChanged();
                return;
            }

            // 刚进入生效时段：重置空闲计时，并重新声明保持显示（否则可能立刻调暗 / 长时间无 ES_DISPLAY_REQUIRED）
            if (!_wasInWorkHours)
            {
                RefreshInputTickBaseline();
                _lastActivity = DateTime.UtcNow;
                _hasSynthetic = false;
                _nextDimRetryUtc = DateTime.MinValue;
                UpdatePowerState(true);
                AppLog.Print("空闲", "已进入工作时间段");
            }

            _wasInWorkHours = true;
            PollInput();

            if (!_brightness.IsDimmed && HandleMediaPlayback())
            {
                SetPollInterval();
                NotifyStatusChanged();
                return;
            }

            if (_brightness.IsDimmed)
            {
                if (DateTime.UtcNow - _lastDimmedLog >= TimeSpan.FromSeconds(5))
                {
                    AppLog.Print("空闲", "检测：已调暗，等待用户输入恢复亮度");
                    _lastDimmedLog = DateTime.UtcNow;
                }
                SetPollInterval();
                NotifyStatusChanged();
                return;
            }

            var threshold = SystemIdleTimeout.GetIdleThreshold() ?? DefaultThreshold;
            var idle = DateTime.UtcNow - _lastActivity;
            AppLog.Print("空闲", $"检测：空闲 {idle.TotalSeconds:F0}s / 阈值 {threshold.TotalSeconds:F0}s");

            if (idle >= threshold)
            {
                TryDimWithCooldownAsync();
            }

            SetPollInterval();
            NotifyStatusChanged();
        }

        private void TryDimWithCooldownAsync()
        {
            if (_dimOpInFlight || _testInProgress)
                return;

            var now = DateTime.UtcNow;
            if (now < _nextDimRetryUtc)
                return;

            _dimOpInFlight = true;
            bool needProbe = !_canDim;
            bool hadTickBefore = TryQueryInputTick(out uint tickBeforeDim);

            Task.Run(() =>
            {
                DisplaySupportSummary? probedSupport = null;
                DimAttemptResult? attempt = null;

                try
                {
                    if (needProbe)
                    {
                        probedSupport = _brightness.ProbeSupport();
                        if (!probedSupport.AnySupported)
                            return;
                    }

                    attempt = _brightness.DimToMinimumDetailed();
                }
                catch (Exception ex)
                {
                    AppLog.Print("亮度", $"异步调暗异常：{ex.Message}");
                }
                finally
                {
                    DispatchToUi(() => CompleteAutoDimOnUi(probedSupport, attempt, hadTickBefore, tickBeforeDim));
                }
            });
        }

        private void CompleteAutoDimOnUi(
            DisplaySupportSummary? probedSupport,
            DimAttemptResult? attempt,
            bool hadTickBefore,
            uint tickBeforeDim)
        {
            _dimOpInFlight = false;

            if (probedSupport != null)
            {
                _displaySupport = probedSupport;
                _canDim = probedSupport.AnySupported;
            }

            if (_disposed || !_enabled || _testInProgress)
            {
                // 若在调暗执行途中用户关闭了程序或启动了测试，立即还原避免遗留暗屏
                if (attempt?.AnyDimmed == true && !_testInProgress)
                    _brightness.Restore();
                return;
            }

            if (attempt?.AnyDimmed == true
                && hadTickBefore
                && TryQueryInputTick(out uint tickAfterDim)
                && tickAfterDim != tickBeforeDim
                && !(_hasSynthetic && IsTickInSyntheticWindow(tickAfterDim, _syntheticStartTick, _syntheticEndTick, SyntheticTickGraceMs))
                && !_suppressRestore)
            {
                // 异步调暗耗时期间用户恰好操作了键鼠，立即还原亮度
                _lastInputTick = tickAfterDim;
                _hasLastInputTick = true;
                _lastActivity = DateTime.UtcNow;
                _nextDimRetryUtc = DateTime.MinValue;
                _brightness.Restore();
                _pendingLocalRestore = _brightness.IsDimmed;
                SetPollInterval();
                AppLog.Print("用户活动", "异步调暗期间检测到用户输入，立即恢复亮度");
                NotifyStatusChanged(force: true);
                return;
            }

            var now = DateTime.UtcNow;

            if (attempt == null)
            {
                _nextDimRetryUtc = now + DimRetryCooldown;
                AppLog.Print("空闲", $"当前无支持自动调暗的显示器，{DimRetryCooldown.TotalSeconds:F0}s 后再检");
                NotifyStatusChanged(force: true);
                return;
            }

            if (attempt.AnyDimmed)
            {
                _nextDimRetryUtc = DateTime.MinValue;
                _dimVerificationFailed = false;

                if (attempt.HasIgnoredOrFailed)
                {
                    var alert = BuildFailureAlert(attempt.FailedOutcomes, partial: true);
                    _activeFailureAlert = alert;
                    RaiseAlertOnce(alert);
                }
                else
                {
                    _activeFailureAlert = null;
                    _alertNotifiedInCycle = false;
                }

                ApplyPowerState();
                SetPollInterval();
                NotifyStatusChanged(force: true);
                return;
            }

            _nextDimRetryUtc = now + DimRetryCooldown;

            if (attempt.AllFailedOrIgnored)
            {
                // 全部受支持显示器均未生效：降级释放 ES_DISPLAY_REQUIRED，避免屏幕既调不暗又永远不息屏
                _dimVerificationFailed = true;
                var alert = BuildFailureAlert(attempt.FailedOutcomes, partial: false);
                _activeFailureAlert = alert;
                AppLog.Print("空闲", $"已达空闲阈值但调暗未生效（已释放显示保持权），{DimRetryCooldown.TotalSeconds:F0}s 后重试");
                ApplyPowerState();
                NotifyStatusChanged(force: true);
                RaiseAlertOnce(alert);
                return;
            }

            AppLog.Print("空闲", $"已达空闲阈值，但未执行调暗（可能已为最低亮度或硬件暂不可用），{DimRetryCooldown.TotalSeconds:F0}s 后重试");
            NotifyStatusChanged();
        }

        private void ApplyTestOutcome(DimTestReport report)
        {
            if (report.AnySucceeded && !report.HasFailure)
            {
                _dimVerificationFailed = false;
                _activeFailureAlert = null;
                _alertNotifiedInCycle = false;
                return;
            }

            if (report.HasFailure)
            {
                var failed = report.Items
                    .Where(i => i.DimStatus is DisplayDimStatus.IgnoredByMonitor or DisplayDimStatus.WriteFailed)
                    .Select(i => new DisplayDimOutcome(
                        i.DisplayName,
                        i.Channel,
                        i.DimStatus,
                        i.OriginalBrightness,
                        i.TargetBrightness,
                        i.DimmedReadback,
                        i.Detail))
                    .ToList();

                _activeFailureAlert = BuildFailureAlert(failed, partial: report.AnySucceeded);
                _dimVerificationFailed = !report.AnySucceeded;
            }
        }

        private void RaiseAlertOnce(DimFailureAlert alert)
        {
            if (_alertNotifiedInCycle) return;
            _alertNotifiedInCycle = true;
            DimFailureAlertRaised?.Invoke(alert);
        }

        private static DimFailureAlert BuildFailureAlert(IReadOnlyList<DisplayDimOutcome> failed, bool partial)
        {
            bool hasIgnored = failed.Any(f => f.Status == DisplayDimStatus.IgnoredByMonitor);
            string summary = partial
                ? "部分屏幕调暗未生效：显示器忽略了亮度修改"
                : hasIgnored
                    ? "屏幕调暗未生效：显示器忽略了亮度修改，已暂交系统管理息屏"
                    : "屏幕调暗失败：无法向显示器写入亮度";

            var lines = failed.Select(f =>
                f.Status == DisplayDimStatus.IgnoredByMonitor
                    ? $"• [{f.Channel}] {f.DisplayName}：写入 {f.TargetBrightness} 返回成功，但回读仍为 {f.VerifiedBrightness ?? f.OriginalBrightness}（疑似被显示器模式锁定）"
                    : $"• [{f.Channel}] {f.DisplayName}：写入失败（{f.Detail ?? "通信异常"}）");

            string detail = $"{summary}\n\n受影响显示器：\n{string.Join("\n", lines)}\n\n{DimTestReport.TroubleshootingGuide}";
            return new DimFailureAlert(summary, detail, failed);
        }

        /// <summary>未调暗时，播放中跳过调暗。已调暗后不再因音频恢复亮度。</summary>
        private bool HandleMediaPlayback()
        {
            if (!MediaPlaybackGuard.IsActive())
            {
                _wasMediaPlaying = false;
                return false;
            }

            if (!_wasMediaPlaying || DateTime.UtcNow - _lastMediaLog >= TimeSpan.FromSeconds(30))
            {
                AppLog.Print("媒体", "检测到播放中，跳过调暗");
                _lastMediaLog = DateTime.UtcNow;
            }

            _lastActivity = DateTime.UtcNow;
            _nextDimRetryUtc = DateTime.MinValue;
            _wasMediaPlaying = true;
            return true;
        }

        private void PollInput()
        {
            if (!TryQueryInputTick(out uint tick))
                return;

            if (_hasLastInputTick && tick == _lastInputTick)
                return;

            _lastInputTick = tick;
            _hasLastInputTick = true;

            if (_hasSynthetic && IsTickInSyntheticWindow(tick, _syntheticStartTick, _syntheticEndTick, SyntheticTickGraceMs))
            {
                AppLog.Print("用户活动", $"模拟输入 tick={tick}，不计入活动");
                return;
            }

            _lastActivity = DateTime.UtcNow;
            _nextDimRetryUtc = DateTime.MinValue;

            if (_brightness.IsDimmed && !_suppressRestore)
            {
                _brightness.Restore();
                ApplyPowerState();
                if (_brightness.IsDimmed)
                {
                    _pendingLocalRestore = true;
                    AppLog.Print("用户活动", "恢复亮度失败，将自动重试");
                }
                else
                {
                    AppLog.Print("用户活动", "恢复亮度");
                }
                NotifyStatusChanged(force: true);
            }
        }

        private WorkingRuntimePhase ComputeCurrentPhase()
        {
            if (_testInProgress) return WorkingRuntimePhase.TestingDim;
            if (!_enabled) return WorkingRuntimePhase.Disabled;
            if (_brightness.IsDimmed) return WorkingRuntimePhase.Dimmed;
            if (_inWorkHours?.Invoke() != true) return WorkingRuntimePhase.OutsideWorkHours;
            if (_wasMediaPlaying) return WorkingRuntimePhase.MediaPlaying;
            return WorkingRuntimePhase.ActiveMonitoring;
        }

        private void NotifyStatusChanged(bool force = false)
        {
            var snapshot = GetStatusSnapshot();
            if (!force
                && snapshot.Phase == _lastPublishedPhase
                && snapshot.IdleThreshold == _lastPublishedThreshold)
            {
                return;
            }

            _lastPublishedPhase = snapshot.Phase;
            _lastPublishedThreshold = snapshot.IdleThreshold;
            StatusChanged?.Invoke(snapshot);
        }

        private void DispatchToUi(Action action)
        {
            if (_uiDispatcher != null)
            {
                _uiDispatcher(action);
                return;
            }

            action();
        }

        private void CancelActiveTest()
        {
            try { _testCts?.Cancel(); }
            catch { }
        }

        private void MarkSynthetic(uint startTick, uint endTick)
        {
            _syntheticStartTick = startTick;
            _syntheticEndTick = endTick;
            _hasSynthetic = true;
            RefreshInputTickBaseline();
        }

        private void RefreshInputTickBaseline()
        {
            if (TryQueryInputTick(out uint tick))
            {
                _lastInputTick = tick;
                _hasLastInputTick = true;
            }
        }

        /// <summary>近期是否有真实用户键鼠输入（排除本程序模拟的 F24）。</summary>
        private bool HasRecentRealInput(TimeSpan threshold)
        {
            if (!TryQueryInputTick(out uint tick))
                return false;

            if (_hasSynthetic && IsTickInSyntheticWindow(tick, _syntheticStartTick, _syntheticEndTick, SyntheticTickGraceMs))
                return false;

            return ElapsedMs(tick) < (uint)threshold.TotalMilliseconds;
        }

        internal static bool IsTickInSyntheticWindow(uint tick, uint startTick, uint endTick, uint graceMs = SyntheticTickGraceMs)
        {
            uint span = unchecked(endTick - startTick);
            if (span > 1000) span = 0;
            uint offset = unchecked(tick - startTick);
            return offset <= span + graceMs;
        }

        internal static int InputStructSize => Marshal.SizeOf<Input>();

        private static Input CreateKeyInput(ushort vk, ushort scan, uint flags) => new()
        {
            type = InputKeyboard,
            u = new InputUnion
            {
                ki = new KeybdInput
                {
                    wVk = vk,
                    wScan = scan,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero,
                }
            }
        };

        private static uint ElapsedMs(uint fromTick) => unchecked((uint)Environment.TickCount - fromTick);

        private static bool TryQueryInputTick(out uint tick)
        {
            var i = new LastInputInfo { cbSize = (uint)Marshal.SizeOf<LastInputInfo>() };
            if (GetLastInputInfo(ref i))
            {
                tick = i.dwTime;
                return true;
            }
            tick = 0;
            return false;
        }

        private void ApplyPowerState()
        {
            uint f = ES_CONTINUOUS | ES_SYSTEM_REQUIRED;
            // DDC/WMI 可用且未发生全部调暗失效时保持显示输出，由程序调暗亮度而非交给系统处理
            if (_canDim && !_dimVerificationFailed) f |= ES_DISPLAY_REQUIRED;
            SetThreadExecutionState(f);
        }

        /// <summary>生效时段内保持显示/系统唤醒；时段外交还系统电源计划，允许超时息屏。</summary>
        private void UpdatePowerState(bool inWorkHours)
        {
            if (inWorkHours)
                ApplyPowerState();
            else
                SetThreadExecutionState(ES_CONTINUOUS);
        }

        private void SetPollInterval()
        {
            int ms = (int)(_brightness.IsDimmed ? DimmedPollInterval : PollInterval).TotalMilliseconds;
            if (_timer.Interval != ms)
            {
                string mode = _brightness.IsDimmed ? "恢复监视" : "空闲检测";
                AppLog.Print("空闲", $"{mode}间隔：{_timer.Interval} ms -> {ms} ms");
                _timer.Interval = ms;
            }
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (!_enabled) return;

            switch (e.Mode)
            {
                case PowerModes.Resume:
                    _pendingResumeReset = true;
                    SystemIdleTimeout.InvalidateCache();
                    AppLog.Print("空闲", "系统从休眠唤醒，重置空闲计时");
                    break;

                case PowerModes.StatusChange:
                    SystemIdleTimeout.InvalidateCache();
                    DispatchToUi(() => NotifyStatusChanged(force: true));
                    break;
            }
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (!_enabled) return;
            switch (e.Reason)
            {
                case SessionSwitchReason.RemoteConnect:
                    _remoteSessionActive = true;
                    _suppressRestore = true;
                    AppLog.Print("空闲", $"会话切换：{e.Reason}，保持调暗状态");
                    break;

                case SessionSwitchReason.SessionLock:
                    _suppressRestore = true;
                    AppLog.Print("空闲", $"会话切换：{e.Reason}，保持调暗状态");
                    break;

                case SessionSwitchReason.RemoteDisconnect:
                    // 远程已结束；若仍处于锁屏则继续抑制键鼠恢复，等待本机解锁
                    _remoteSessionActive = false;
                    _suppressRestore = true;
                    AppLog.Print("空闲", $"会话切换：{e.Reason}，保持调暗，等待本机解锁");
                    break;

                case SessionSwitchReason.ConsoleConnect:
                    _remoteSessionActive = false;
                    _suppressRestore = false;
                    _pendingLocalRestore = true;
                    AppLog.Print("空闲", $"会话切换：{e.Reason}，本机控制台恢复亮度");
                    break;

                case SessionSwitchReason.SessionLogon:
                    if (!_remoteSessionActive)
                    {
                        _suppressRestore = false;
                        _pendingLocalRestore = true;
                        AppLog.Print("空闲", $"会话切换：{e.Reason}，登录后恢复亮度");
                    }
                    break;

                case SessionSwitchReason.SessionUnlock:
                    if (_remoteSessionActive)
                    {
                        AppLog.Print("空闲", $"会话切换：{e.Reason}，远程会话中，保持调暗");
                    }
                    else
                    {
                        _suppressRestore = false;
                        _pendingLocalRestore = true;
                        AppLog.Print("空闲", $"会话切换：{e.Reason}，本地解锁后恢复亮度");
                    }
                    break;
            }
        }
    }
}
