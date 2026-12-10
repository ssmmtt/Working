using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Working
{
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

        private DateTime _lastActivity;
        private DateTime _nextDimRetryUtc = DateTime.MinValue;
        private uint _lastInputTick;
        private bool _hasLastInputTick;
        private uint _syntheticStartTick;
        private uint _syntheticEndTick;
        private bool _hasSynthetic;
        private bool _canDim;
        private Func<bool>? _inWorkHours;
        private bool _wasInWorkHours;
        private bool _wasMediaPlaying;
        private DateTime _lastDimmedLog;
        private DateTime _lastMediaLog;
        private bool _disposed;

        private volatile bool _enabled;
        private volatile bool _pendingLocalRestore;
        private volatile bool _suppressRestore;
        private volatile bool _remoteSessionActive;
        private volatile bool _pendingResumeReset;

        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo i);
        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint nInputs, Input[] pInputs, int cbSize);
        [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
        [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);

        public IdleManager()
        {
            _timer.Tick += (_, _) => OnTick();
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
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

            bool isRemote = SystemInformation.TerminalServerSession;
            _remoteSessionActive = isRemote;
            _suppressRestore = isRemote;

            MediaPlaybackGuard.Reset();
            RefreshInputTickBaseline();
            _lastActivity = DateTime.UtcNow;

            _canDim = _brightness.IsSupported();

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
        }

        public void Disable()
        {
            _enabled = false;
            _timer.Stop();
            MediaPlaybackGuard.Reset();
            _brightness.Restore();
            SetThreadExecutionState(ES_CONTINUOUS);
        }

        /// <summary>进程发生未捕获异常时尽力恢复屏幕亮度与电源状态。</summary>
        public void RestoreOnCrash()
        {
            try
            {
                _enabled = false;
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

        public void KeepAlive()
        {
            if (!_enabled || _disposed) return;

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

        private void OnTick()
        {
            if (!_enabled || _disposed) return;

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
                return;
            }

            var threshold = SystemIdleTimeout.GetIdleThreshold() ?? DefaultThreshold;
            var idle = DateTime.UtcNow - _lastActivity;
            AppLog.Print("空闲", $"检测：空闲 {idle.TotalSeconds:F0}s / 阈值 {threshold.TotalSeconds:F0}s");

            if (idle >= threshold)
            {
                TryDimWithCooldown();
            }

            SetPollInterval();
        }

        private void TryDimWithCooldown()
        {
            var now = DateTime.UtcNow;
            if (now < _nextDimRetryUtc)
                return;

            if (!_canDim)
            {
                _canDim = _brightness.IsSupported();
                if (!_canDim)
                {
                    _nextDimRetryUtc = now + DimRetryCooldown;
                    AppLog.Print("空闲", $"当前无支持自动调暗的显示器，{DimRetryCooldown.TotalSeconds:F0}s 后再检");
                    return;
                }
                ApplyPowerState();
            }

            if (_brightness.DimToMinimum())
            {
                _nextDimRetryUtc = DateTime.MinValue;
                ApplyPowerState();
            }
            else
            {
                _nextDimRetryUtc = now + DimRetryCooldown;
                AppLog.Print("空闲", $"已达空闲阈值，但未执行调暗（可能已为最低亮度或硬件暂不可用），{DimRetryCooldown.TotalSeconds:F0}s 后重试");
            }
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
            }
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
            // DDC/WMI 可用时保持显示输出，由程序调暗亮度而非交给系统处理
            if (_canDim) f |= ES_DISPLAY_REQUIRED;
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
