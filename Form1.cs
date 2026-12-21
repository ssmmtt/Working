using System.Drawing.Drawing2D;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Working
{
    public partial class Form1 : Form
    {
        private const int MaxNotifyIconTextLength = 63;

        private static readonly TimeSpan DefaultStartTime = TimeSpan.Zero;
        private static readonly TimeSpan DefaultEndTime = new(23, 59, 59);
        private static readonly string[] TimeFormats = [@"h\:mm\:ss", @"hh\:mm\:ss"];
        private static readonly uint TaskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");

        private readonly IdleManager _power;
        private readonly IniConfig _config;
        private readonly Icon _iconOn;
        private readonly Icon _iconOff;

        private bool _suppressInitialShow;
        private bool _isLoadingConfig;
        private bool _resourcesDisposed;
        private bool _trayHidden;
        private TimeSpan _startTime = DefaultStartTime;
        private TimeSpan _endTime = DefaultEndTime;
        private DimFailureAlert? _latestAlert;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string lpString);

        public Form1() : this(new IniConfig(IniConfig.DefaultPath), isStartupLaunch: false)
        {
        }

        public Form1(IniConfig config, bool isStartupLaunch = false)
        {
            _config = config;
            _iconOn = Properties.Resources.work_on;
            _iconOff = Properties.Resources.work_off;
            _power = new IdleManager(DispatchToUiThread);

            InitializeComponent();
            ApplyDpiAlertWrapWidth();
            Text = GetWindowTitle();
            Icon = _iconOff;
            notifyIcon1.Icon = _iconOff;

            _power.StatusChanged += OnIdleStatusChanged;
            _power.DimFailureAlertRaised += OnDimFailureAlertRaised;

            bool hadHiddenTrayInConfig = LoadConfig(isStartupLaunch);

            if (string.Equals(_config.ReadKey("auto_run"), "true", StringComparison.OrdinalIgnoreCase))
            {
                SetWorking(true);
            }
            else
            {
                ApplyStatusSnapshot(_power.GetStatusSnapshot());
                _power.RefreshDisplaySupportAsync();
            }

            bool autoMini = string.Equals(_config.ReadKey("auto_mini"), "true", StringComparison.OrdinalIgnoreCase);
            bool shouldStartHidden = isStartupLaunch
                ? (autoMini || _trayHidden)
                : (autoMini && !hadHiddenTrayInConfig);

            if (shouldStartHidden)
            {
                _suppressInitialShow = true;
                ShowInTaskbar = false;
                // 确保隐藏启动时已创建窗口句柄，使跨线程 BeginInvoke 与 TaskbarCreated 消息随时可用
                CreateHandle();
            }
        }

        internal void RestoreBrightnessOnCrash() => _power.RestoreOnCrash();

        internal void RequestShowFromBackground()
        {
            if (_resourcesDisposed || IsDisposed) return;
            DispatchToUiThread(RestoreTrayAndShowMainWindow);
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!(_suppressInitialShow && value))
                base.SetVisibleCore(value);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            ApplyDpiAlertWrapWidth();
        }

        private void ApplyDpiAlertWrapWidth()
        {
            int scaledWidth = (int)Math.Round(360.0 * DeviceDpi / 96.0);
            lblAlertText.MaximumSize = new Size(scaledWidth, 0);
        }

        protected override void WndProc(ref Message m)
        {
            if (TaskbarCreatedMessage != 0 && (uint)m.Msg == TaskbarCreatedMessage)
            {
                if (!_resourcesDisposed && !_trayHidden && notifyIcon1 != null)
                {
                    notifyIcon1.Visible = false;
                    notifyIcon1.Visible = true;
                }
            }

            base.WndProc(ref m);
        }

        private void DispatchToUiThread(Action action)
        {
            if (_resourcesDisposed || IsDisposed) return;
            try
            {
                if (InvokeRequired)
                    BeginInvoke(action);
                else
                    action();
            }
            catch { }
        }

        private void DisposeManagedResources()
        {
            if (_resourcesDisposed) return;
            _resourcesDisposed = true;

            _power.StatusChanged -= OnIdleStatusChanged;
            _power.DimFailureAlertRaised -= OnDimFailureAlertRaised;

            if (notifyIcon1 != null)
            {
                notifyIcon1.Visible = false;
                notifyIcon1.Icon = null;
            }
            Icon = null;
            _power.Dispose();
            _iconOn.Dispose();
            _iconOff.Dispose();
        }

        private bool LoadConfig(bool isStartupLaunch)
        {
            _isLoadingConfig = true;
            try
            {
                if (!_config.FileExist())
                {
                    _config.WriteKey("auto_run", "true");
                    _config.WriteKey("start_time", FormatTime(DefaultStartTime));
                    _config.WriteKey("end_time", FormatTime(DefaultEndTime));
                    _config.WriteKey("auto_mini", "true");
                }

                _startTime = ParseTimeOrDefault(_config.ReadKey("start_time"), DefaultStartTime);
                _endTime = ParseTimeOrDefault(_config.ReadKey("end_time"), DefaultEndTime);
                dateTimePicker1.Value = DateTime.Today + _startTime;
                dateTimePicker2.Value = DateTime.Today + _endTime;

                chkAutoRun.Checked = string.Equals(_config.ReadKey("auto_run"), "true", StringComparison.OrdinalIgnoreCase);
                chkAutoMini.Checked = string.Equals(_config.ReadKey("auto_mini"), "true", StringComparison.OrdinalIgnoreCase);
                chkAutoStart.Checked = AutoStartManager.SyncPathIfNeeded();

                bool cfgHideTray = string.Equals(_config.ReadKey("hide_tray"), "true", StringComparison.OrdinalIgnoreCase);
                if (isStartupLaunch)
                {
                    _trayHidden = cfgHideTray;
                    notifyIcon1.Visible = !_trayHidden;
                }
                else
                {
                    _trayHidden = false;
                    if (cfgHideTray)
                        _config.WriteKey("hide_tray", "false");
                    notifyIcon1.Visible = true;
                }

                return cfgHideTray;
            }
            finally
            {
                _isLoadingConfig = false;
            }
        }

        internal static TimeSpan ParseTimeOrDefault(string? raw, TimeSpan fallback)
        {
            if (!string.IsNullOrWhiteSpace(raw)
                && TimeSpan.TryParseExact(raw.Trim(), TimeFormats, CultureInfo.InvariantCulture, out TimeSpan parsed)
                && parsed >= TimeSpan.Zero
                && parsed < TimeSpan.FromDays(1))
            {
                return parsed;
            }

            return fallback;
        }

        internal static string FormatTime(TimeSpan time) =>
            new TimeSpan(time.Hours, time.Minutes, time.Seconds)
                .ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);

        internal static bool IsTimeInWorkHours(TimeSpan now, TimeSpan start, TimeSpan end)
        {
            var nowSec = new TimeSpan(now.Hours, now.Minutes, now.Seconds);
            return start <= end
                ? nowSec >= start && nowSec <= end
                : nowSec >= start || nowSec <= end;
        }

        internal static string FormatTrayTooltip(IdleStatusSnapshot snapshot)
        {
            string state = snapshot.Phase switch
            {
                WorkingRuntimePhase.TestingDim => "正在测试调暗",
                WorkingRuntimePhase.Dimmed => "屏幕已调暗",
                WorkingRuntimePhase.MediaPlaying => "媒体播放中（暂停调暗）",
                WorkingRuntimePhase.OutsideWorkHours => "运行中（非工作时段）",
                WorkingRuntimePhase.ActiveMonitoring => snapshot.ActiveFailureAlert != null
                    ? "运行中（调暗未生效，请排查）"
                    : "运行中（工作时段内）",
                _ => "已暂停",
            };

            string text = $"Working - {state}";
            return text.Length <= MaxNotifyIconTextLength ? text : text[..MaxNotifyIconTextLength];
        }

        private static string GetWindowTitle()
        {
            Version? ver = Assembly.GetExecutingAssembly().GetName().Version;
            if (ver != null && (ver.Major > 0 || ver.Minor > 0 || ver.Build > 0))
                return $"Working v{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
            return "Working";
        }

        private static string FormatThresholdText(TimeSpan threshold, bool usingDefault)
        {
            string duration;
            if (threshold.TotalHours >= 1)
            {
                duration = threshold.Minutes == 0
                    ? $"{(int)threshold.TotalHours} 小时"
                    : $"{(int)threshold.TotalHours} 小时 {threshold.Minutes} 分钟";
            }
            else if (threshold.TotalMinutes >= 1)
            {
                duration = threshold.Seconds == 0
                    ? $"{(int)threshold.TotalMinutes} 分钟"
                    : $"{(int)threshold.TotalMinutes} 分 {threshold.Seconds} 秒";
            }
            else
            {
                duration = $"{(int)threshold.TotalSeconds} 秒";
            }

            return usingDefault
                ? $"空闲阈值：{duration}（默认策略）"
                : $"空闲阈值：{duration}（跟随系统电源）";
        }

        private bool InWorkHours() => IsTimeInWorkHours(DateTime.Now.TimeOfDay, _startTime, _endTime);

        private void SetWorking(bool on)
        {
            Icon icon = on ? _iconOn : _iconOff;
            if (on)
            {
                timer1.Start();
                toggleToolStripMenuItem.Text = "暂停 Working";
                Icon = icon;
                notifyIcon1.Icon = icon;
                _power.Enable(InWorkHours);
            }
            else
            {
                timer1.Stop();
                toggleToolStripMenuItem.Text = "开启 Working";
                Icon = icon;
                notifyIcon1.Icon = icon;
                _power.Disable();
            }

            UpdateToggleButtonAppearance(on, _power.IsTestInProgress);
        }

        private void UpdateToggleButtonAppearance(bool running, bool testing)
        {
            btnToggleWorking.Enabled = !testing;
            if (running)
            {
                btnToggleWorking.Text = "暂停 Working";
                btnToggleWorking.BackColor = Color.FromArgb(241, 245, 249);
                btnToggleWorking.ForeColor = Color.FromArgb(30, 41, 59);
                btnToggleWorking.FlatAppearance.BorderSize = 1;
                btnToggleWorking.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                btnToggleWorking.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
            }
            else
            {
                btnToggleWorking.Text = "开启 Working";
                btnToggleWorking.BackColor = Color.FromArgb(37, 99, 235);
                btnToggleWorking.ForeColor = Color.White;
                btnToggleWorking.FlatAppearance.BorderSize = 0;
                btnToggleWorking.FlatAppearance.MouseOverBackColor = Color.FromArgb(29, 78, 216);
            }
        }

        private void OnIdleStatusChanged(IdleStatusSnapshot snapshot)
        {
            DispatchToUiThread(() => ApplyStatusSnapshot(snapshot));
        }

        private void OnDimFailureAlertRaised(DimFailureAlert alert)
        {
            DispatchToUiThread(() =>
            {
                if (_resourcesDisposed || IsDisposed) return;
                _latestAlert = alert;
                UpdateAlertBanner(alert);

                if (!_trayHidden && notifyIcon1.Visible)
                {
                    notifyIcon1.ShowBalloonTip(
                        5000,
                        "Working - 屏幕调暗未生效",
                        "显示器忽略了亮度修改，请点击此提示查看排查指引（常见原因：OSD 省电模式/DCR/低蓝光/HDR）。",
                        ToolTipIcon.Warning);
                }
            });
        }

        private void ApplyStatusSnapshot(IdleStatusSnapshot snapshot)
        {
            if (_resourcesDisposed || IsDisposed) return;

            _latestAlert = snapshot.ActiveFailureAlert;
            notifyIcon1.Text = FormatTrayTooltip(snapshot);

            (string headline, Color dotColor) = snapshot.Phase switch
            {
                WorkingRuntimePhase.TestingDim => ("正在测试调暗（保持 1.5 秒）...", Color.FromArgb(37, 99, 235)),
                WorkingRuntimePhase.Dimmed => ("运行中 · 屏幕已调暗", Color.FromArgb(124, 58, 237)),
                WorkingRuntimePhase.MediaPlaying => ("运行中 · 媒体播放保护中", Color.FromArgb(37, 99, 235)),
                WorkingRuntimePhase.OutsideWorkHours => ("运行中 · 非工作时间段", Color.FromArgb(100, 116, 139)),
                WorkingRuntimePhase.ActiveMonitoring => snapshot.ActiveFailureAlert != null
                    ? ("运行中 · 调暗校验未生效", Color.FromArgb(217, 119, 6))
                    : ("运行中 · 工作时间段内", Color.FromArgb(22, 163, 74)),
                _ => ("已暂停", Color.FromArgb(100, 116, 139)),
            };

            statusDot.DotColor = dotColor;
            lblStatusTitle.Text = headline;
            lblIdleThreshold.Text = FormatThresholdText(snapshot.IdleThreshold, snapshot.UsingDefaultThreshold);
            lblDisplaySupport.Text = $"屏幕能力：{snapshot.DisplaySupport.FormatBrief()}";

            UpdateToggleButtonAppearance(snapshot.Enabled, snapshot.Phase == WorkingRuntimePhase.TestingDim);
            btnTestDim.Enabled = snapshot.Phase != WorkingRuntimePhase.TestingDim;
            btnTestDim.Text = snapshot.Phase == WorkingRuntimePhase.TestingDim ? "测试中..." : "测试调暗";

            UpdateAlertBanner(snapshot.ActiveFailureAlert);
        }

        private void UpdateAlertBanner(DimFailureAlert? alert)
        {
            bool shouldShow = alert != null;
            if (shouldShow)
                lblAlertText.Text = alert!.Summary;

            if (cardAlert.Visible != shouldShow)
            {
                cardAlert.Visible = shouldShow;
                PerformLayout();
            }
        }

        private void RestoreTrayAndShowMainWindow()
        {
            if (_resourcesDisposed || IsDisposed) return;

            if (_trayHidden || !notifyIcon1.Visible)
            {
                _trayHidden = false;
                _config.WriteKey("hide_tray", "false");
                notifyIcon1.Visible = true;
            }

            ShowMainWindow();
        }

        private void ShowMainWindow()
        {
            if (_resourcesDisposed || IsDisposed) return;

            _isLoadingConfig = true;
            try
            {
                chkAutoStart.Checked = AutoStartManager.SyncPathIfNeeded();
            }
            finally
            {
                _isLoadingConfig = false;
            }

            ApplyStatusSnapshot(_power.GetStatusSnapshot());

            _suppressInitialShow = false;
            ShowInTaskbar = true;
            if (!Visible)
                Show();
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            BringToFront();
            Activate();
        }

        private void HideTrayIcon(bool hideMainWindow)
        {
            _trayHidden = true;
            _config.WriteKey("hide_tray", "true");
            notifyIcon1.Visible = false;

            if (hideMainWindow)
                Hide();

            MessageBox.Show(
                "系统托盘图标已隐藏，Working 将继续在后台保持防休眠与空闲自动调暗。\n\n如需恢复显示托盘图标与主窗口，再次双击运行 Working.exe 即可。",
                "托盘图标已隐藏",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private void btnToggleWorking_Click(object? sender, EventArgs e) => SetWorking(!timer1.Enabled);

        private void timer1_Tick(object? sender, EventArgs e)
        {
            if (InWorkHours()) _power.KeepAlive();
        }

        private void Form1_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                Hide();
                e.Cancel = true;
                return;
            }

            notifyIcon1.Visible = false;
            _power.Disable();
        }

        private void notifyIcon1_MouseClick(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ShowMainWindow();
        }

        private void notifyIcon1_BalloonTipClicked(object? sender, EventArgs e) => ShowMainWindow();

        private void toggleToolStripMenuItem_Click(object? sender, EventArgs e) => SetWorking(!timer1.Enabled);

        private void showToolStripMenuItem_Click(object? sender, EventArgs e) => ShowMainWindow();

        private void hideTrayToolStripMenuItem_Click(object? sender, EventArgs e) => HideTrayIcon(hideMainWindow: false);

        private void btnHideTray_Click(object? sender, EventArgs e) => HideTrayIcon(hideMainWindow: true);

        private void exitToolStripMenuItem_Click(object? sender, EventArgs e)
        {
            notifyIcon1.Visible = false;
            Application.Exit();
        }

        private void lnkAlertGuide_LinkClicked(object? sender, LinkLabelLinkClickedEventArgs e)
        {
            string message = _latestAlert?.DetailedMessage ?? DimTestReport.TroubleshootingGuide;
            MessageBox.Show(this, message, "屏幕调暗排查指引", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private async void btnTestDim_Click(object? sender, EventArgs e)
        {
            if (_power.IsTestInProgress) return;

            btnTestDim.Enabled = false;
            btnTestDim.Text = "测试中...";
            btnToggleWorking.Enabled = false;

            try
            {
                DimTestReport? report = await _power.RunDimTestAsync();
                if (_resourcesDisposed || IsDisposed) return;

                if (report == null)
                {
                    MessageBox.Show(
                        this,
                        "当前正在执行亮度操作，请稍后再试。",
                        "测试调暗",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                MessageBoxIcon icon = (report.HasFailure || report.HasRestoreFailure || report.NoSupportedDisplay)
                    ? MessageBoxIcon.Warning
                    : MessageBoxIcon.Information;

                MessageBox.Show(
                    this,
                    report.BuildDetailMessage(),
                    report.SummaryTitle,
                    MessageBoxButtons.OK,
                    icon);
            }
            catch (Exception ex)
            {
                if (!_resourcesDisposed && !IsDisposed)
                {
                    MessageBox.Show(
                        this,
                        $"测试调暗过程中发生异常：{ex.Message}",
                        "测试调暗失败",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
            finally
            {
                if (!_resourcesDisposed && !IsDisposed)
                    ApplyStatusSnapshot(_power.GetStatusSnapshot());
            }
        }

        private void dateTimePicker1_ValueChanged(object? sender, EventArgs e) =>
            SaveTime(dateTimePicker1, ref _startTime, "start_time");

        private void dateTimePicker2_ValueChanged(object? sender, EventArgs e) =>
            SaveTime(dateTimePicker2, ref _endTime, "end_time");

        private void SaveTime(DateTimePicker picker, ref TimeSpan field, string key)
        {
            if (_isLoadingConfig) return;
            var tod = picker.Value.TimeOfDay;
            field = new TimeSpan(tod.Hours, tod.Minutes, tod.Seconds);
            _config.WriteKey(key, FormatTime(field));
            _power.NotifyScheduleChanged();
        }

        private void chkAutoRun_CheckedChanged(object? sender, EventArgs e)
        {
            if (_isLoadingConfig) return;
            _config.WriteKey("auto_run", chkAutoRun.Checked ? "true" : "false");
        }

        private void chkAutoMini_CheckedChanged(object? sender, EventArgs e)
        {
            if (_isLoadingConfig) return;
            _config.WriteKey("auto_mini", chkAutoMini.Checked ? "true" : "false");
        }

        private void chkAutoStart_CheckedChanged(object? sender, EventArgs e)
        {
            if (_isLoadingConfig) return;
            bool want = chkAutoStart.Checked;
            if (!AutoStartManager.SetEnabled(want, out string? error))
            {
                _isLoadingConfig = true;
                try { chkAutoStart.Checked = !want; }
                finally { _isLoadingConfig = false; }

                MessageBox.Show(
                    this,
                    $"设置开机自动启动失败：{error}",
                    "Working",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }

    internal sealed class CardPanel : Panel
    {
        public Color BorderColor { get; set; } = Color.FromArgb(220, 227, 236);
        public Color AccentBarColor { get; set; } = Color.Transparent;

        public CardPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width <= 1 || Height <= 1) return;

            if (AccentBarColor != Color.Transparent)
            {
                using var barBrush = new SolidBrush(AccentBarColor);
                e.Graphics.FillRectangle(barBrush, 0, 0, 4, Height);
            }

            using var pen = new Pen(BorderColor, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    internal sealed class StatusDotPanel : Panel
    {
        private Color _dotColor = Color.FromArgb(100, 116, 139);

        public Color DotColor
        {
            get => _dotColor;
            set
            {
                if (_dotColor == value) return;
                _dotColor = value;
                Invalidate();
            }
        }

        public StatusDotPanel()
        {
            DoubleBuffered = true;
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int d = Math.Min(Width, Height) - 1;
            if (d <= 0) return;
            using var brush = new SolidBrush(_dotColor);
            e.Graphics.FillEllipse(brush, 0, 0, d, d);
        }
    }
}
