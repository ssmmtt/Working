using System.Globalization;

namespace Working
{
    public partial class Form1 : Form
    {
        private static readonly TimeSpan DefaultStartTime = TimeSpan.Zero;
        private static readonly TimeSpan DefaultEndTime = new(23, 59, 59);
        private static readonly string[] TimeFormats = [@"h\:mm\:ss", @"hh\:mm\:ss"];

        private readonly IdleManager _power = new();
        private readonly IniConfig _config;
        private readonly Icon _iconOn;
        private readonly Icon _iconOff;

        private bool _suppressInitialShow;
        private bool _isLoadingConfig;
        private bool _resourcesDisposed;
        private TimeSpan _startTime = DefaultStartTime;
        private TimeSpan _endTime = DefaultEndTime;

        public Form1() : this(new IniConfig(IniConfig.DefaultPath))
        {
        }

        public Form1(IniConfig config)
        {
            _config = config;
            _iconOn = Properties.Resources.work_on;
            _iconOff = Properties.Resources.work_off;

            InitializeComponent();
            Icon = _iconOff;
            notifyIcon1.Icon = _iconOff;

            LoadConfig();

            if (string.Equals(_config.ReadKey("auto_run"), "true", StringComparison.OrdinalIgnoreCase))
                SetWorking(true);

            if (string.Equals(_config.ReadKey("auto_mini"), "true", StringComparison.OrdinalIgnoreCase))
            {
                _suppressInitialShow = true;
                ShowInTaskbar = false;
                // 确保隐藏启动时已创建窗口句柄，使跨线程 BeginInvoke 随时可用
                CreateHandle();
            }
        }

        internal void RestoreBrightnessOnCrash() => _power.RestoreOnCrash();

        internal void RequestShowFromBackground()
        {
            if (_resourcesDisposed || IsDisposed) return;
            try
            {
                if (InvokeRequired)
                    BeginInvoke(ShowMainWindow);
                else
                    ShowMainWindow();
            }
            catch { }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!(_suppressInitialShow && value))
                base.SetVisibleCore(value);
        }

        private void DisposeManagedResources()
        {
            if (_resourcesDisposed) return;
            _resourcesDisposed = true;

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

        private void LoadConfig()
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

        private bool InWorkHours() => IsTimeInWorkHours(DateTime.Now.TimeOfDay, _startTime, _endTime);

        private void SetWorking(bool on)
        {
            Icon icon = on ? _iconOn : _iconOff;
            if (on)
            {
                timer1.Start();
                label1.Text = "状态：已打开";
                toggleToolStripMenuItem.Text = "暂停 Working";
                Icon = icon;
                notifyIcon1.Icon = icon;
                _config.WriteKey("auto_run", "true");
                _power.Enable(InWorkHours);
            }
            else
            {
                timer1.Stop();
                label1.Text = "状态：已关闭";
                toggleToolStripMenuItem.Text = "开启 Working";
                Icon = icon;
                notifyIcon1.Icon = icon;
                _config.WriteKey("auto_run", "false");
                _power.Disable();
            }
        }

        private void ShowMainWindow()
        {
            if (_resourcesDisposed || IsDisposed) return;
            _suppressInitialShow = false;
            ShowInTaskbar = true;
            if (!Visible)
                Show();
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            BringToFront();
            Activate();
        }

        private void button1_Click(object sender, EventArgs e) => SetWorking(!timer1.Enabled);

        private void timer1_Tick(object sender, EventArgs e)
        {
            if (InWorkHours()) _power.KeepAlive();
        }

        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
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

        private void notifyIcon1_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ShowMainWindow();
        }

        private void toggleToolStripMenuItem_Click(object sender, EventArgs e) => SetWorking(!timer1.Enabled);

        private void showToolStripMenuItem_Click(object sender, EventArgs e) => ShowMainWindow();

        private void exitToolStripMenuItem_Click(object sender, EventArgs e)
        {
            notifyIcon1.Visible = false;
            Application.Exit();
        }

        private void dateTimePicker1_ValueChanged(object sender, EventArgs e) =>
            SaveTime(dateTimePicker1, ref _startTime, "start_time");

        private void dateTimePicker2_ValueChanged(object sender, EventArgs e) =>
            SaveTime(dateTimePicker2, ref _endTime, "end_time");

        private void SaveTime(DateTimePicker picker, ref TimeSpan field, string key)
        {
            if (_isLoadingConfig) return;
            var tod = picker.Value.TimeOfDay;
            field = new TimeSpan(tod.Hours, tod.Minutes, tod.Seconds);
            _config.WriteKey(key, FormatTime(field));
        }
    }
}
