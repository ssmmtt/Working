#nullable enable
namespace Working
{
    partial class Form1
    {
        private System.ComponentModel.IContainer? components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeManagedResources();
                components?.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            timer1 = new System.Windows.Forms.Timer(components);
            notifyIcon1 = new NotifyIcon(components);
            contextMenuStrip1 = new ContextMenuStrip(components);
            toggleToolStripMenuItem = new ToolStripMenuItem();
            showToolStripMenuItem = new ToolStripMenuItem();
            hideTrayToolStripMenuItem = new ToolStripMenuItem();
            toolStripSeparator1 = new ToolStripSeparator();
            exitToolStripMenuItem = new ToolStripMenuItem();

            rootLayout = new TableLayoutPanel();
            cardStatus = new CardPanel();
            statusCardLayout = new TableLayoutPanel();
            statusTextLayout = new TableLayoutPanel();
            statusHeadlineFlow = new FlowLayoutPanel();
            statusDot = new StatusDotPanel();
            lblStatusTitle = new Label();
            lblIdleThreshold = new Label();
            lblDisplaySupport = new Label();
            btnToggleWorking = new Button();

            cardAlert = new CardPanel();
            alertCardLayout = new TableLayoutPanel();
            lblAlertText = new Label();
            lnkAlertGuide = new LinkLabel();

            cardSchedule = new CardPanel();
            scheduleCardLayout = new TableLayoutPanel();
            scheduleHeaderLayout = new TableLayoutPanel();
            lblScheduleTitle = new Label();
            lblScheduleHint = new Label();
            schedulePickersLayout = new TableLayoutPanel();
            lblStartTime = new Label();
            dateTimePicker1 = new DateTimePicker();
            lblEndTime = new Label();
            dateTimePicker2 = new DateTimePicker();

            cardOptions = new CardPanel();
            optionsCardLayout = new TableLayoutPanel();
            lblOptionsTitle = new Label();
            optionsGridLayout = new TableLayoutPanel();
            chkAutoRun = new CheckBox();
            chkAutoMini = new CheckBox();
            chkAutoStart = new CheckBox();

            footerLayout = new TableLayoutPanel();
            footerLeftFlow = new FlowLayoutPanel();
            btnTestDim = new Button();
            btnHideTray = new Button();
            btnExit = new Button();

            contextMenuStrip1.SuspendLayout();
            rootLayout.SuspendLayout();
            cardStatus.SuspendLayout();
            statusCardLayout.SuspendLayout();
            statusTextLayout.SuspendLayout();
            statusHeadlineFlow.SuspendLayout();
            cardAlert.SuspendLayout();
            alertCardLayout.SuspendLayout();
            cardSchedule.SuspendLayout();
            scheduleCardLayout.SuspendLayout();
            scheduleHeaderLayout.SuspendLayout();
            schedulePickersLayout.SuspendLayout();
            cardOptions.SuspendLayout();
            optionsCardLayout.SuspendLayout();
            optionsGridLayout.SuspendLayout();
            footerLayout.SuspendLayout();
            footerLeftFlow.SuspendLayout();
            SuspendLayout();

            //
            // timer1
            //
            timer1.Interval = 50000;
            timer1.Tick += timer1_Tick;

            //
            // notifyIcon1
            //
            notifyIcon1.ContextMenuStrip = contextMenuStrip1;
            notifyIcon1.Text = "Working";
            notifyIcon1.Visible = true;
            notifyIcon1.MouseClick += notifyIcon1_MouseClick;
            notifyIcon1.BalloonTipClicked += notifyIcon1_BalloonTipClicked;

            //
            // contextMenuStrip1
            //
            contextMenuStrip1.ImageScalingSize = new Size(20, 20);
            contextMenuStrip1.Items.AddRange(new ToolStripItem[]
            {
                toggleToolStripMenuItem,
                showToolStripMenuItem,
                hideTrayToolStripMenuItem,
                toolStripSeparator1,
                exitToolStripMenuItem
            });
            contextMenuStrip1.Name = "contextMenuStrip1";

            toggleToolStripMenuItem.Name = "toggleToolStripMenuItem";
            toggleToolStripMenuItem.Text = "开启 Working";
            toggleToolStripMenuItem.Click += toggleToolStripMenuItem_Click;

            showToolStripMenuItem.Name = "showToolStripMenuItem";
            showToolStripMenuItem.Text = "显示主窗口";
            showToolStripMenuItem.Click += showToolStripMenuItem_Click;

            hideTrayToolStripMenuItem.Name = "hideTrayToolStripMenuItem";
            hideTrayToolStripMenuItem.Text = "隐藏托盘图标";
            hideTrayToolStripMenuItem.Click += hideTrayToolStripMenuItem_Click;

            toolStripSeparator1.Name = "toolStripSeparator1";

            exitToolStripMenuItem.Name = "exitToolStripMenuItem";
            exitToolStripMenuItem.Text = "退出";
            exitToolStripMenuItem.Click += exitToolStripMenuItem_Click;

            //
            // rootLayout
            //
            rootLayout.AutoSize = true;
            rootLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            rootLayout.ColumnCount = 1;
            rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            rootLayout.Dock = DockStyle.Fill;
            rootLayout.MinimumSize = new Size(476, 0);
            rootLayout.Padding = new Padding(16, 14, 16, 14);
            rootLayout.RowCount = 5;
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            rootLayout.Controls.Add(cardStatus, 0, 0);
            rootLayout.Controls.Add(cardAlert, 0, 1);
            rootLayout.Controls.Add(cardSchedule, 0, 2);
            rootLayout.Controls.Add(cardOptions, 0, 3);
            rootLayout.Controls.Add(footerLayout, 0, 4);

            //
            // Row 0: 顶部运行状态总览卡片
            //
            cardStatus.AutoSize = true;
            cardStatus.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            cardStatus.BackColor = Color.White;
            cardStatus.BorderColor = Color.FromArgb(220, 227, 236);
            cardStatus.Dock = DockStyle.Fill;
            cardStatus.Margin = new Padding(0, 0, 0, 10);
            cardStatus.Padding = new Padding(16, 14, 16, 14);
            cardStatus.Controls.Add(statusCardLayout);

            statusCardLayout.AutoSize = true;
            statusCardLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            statusCardLayout.ColumnCount = 2;
            statusCardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            statusCardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            statusCardLayout.Dock = DockStyle.Fill;
            statusCardLayout.RowCount = 1;
            statusCardLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            statusCardLayout.Controls.Add(statusTextLayout, 0, 0);
            statusCardLayout.Controls.Add(btnToggleWorking, 1, 0);

            statusTextLayout.AutoSize = true;
            statusTextLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            statusTextLayout.ColumnCount = 1;
            statusTextLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            statusTextLayout.Dock = DockStyle.Fill;
            statusTextLayout.Margin = new Padding(0, 0, 12, 0);
            statusTextLayout.RowCount = 3;
            statusTextLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            statusTextLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            statusTextLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            statusTextLayout.Controls.Add(statusHeadlineFlow, 0, 0);
            statusTextLayout.Controls.Add(lblIdleThreshold, 0, 1);
            statusTextLayout.Controls.Add(lblDisplaySupport, 0, 2);

            statusHeadlineFlow.AutoSize = true;
            statusHeadlineFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            statusHeadlineFlow.FlowDirection = FlowDirection.LeftToRight;
            statusHeadlineFlow.Margin = new Padding(0, 0, 0, 6);
            statusHeadlineFlow.WrapContents = false;
            statusHeadlineFlow.Controls.Add(statusDot);
            statusHeadlineFlow.Controls.Add(lblStatusTitle);

            statusDot.DotColor = Color.FromArgb(100, 116, 139);
            statusDot.Margin = new Padding(0, 6, 8, 0);
            statusDot.Size = new Size(10, 10);

            lblStatusTitle.AutoSize = true;
            lblStatusTitle.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold, GraphicsUnit.Point);
            lblStatusTitle.ForeColor = Color.FromArgb(30, 41, 59);
            lblStatusTitle.Margin = new Padding(0);
            lblStatusTitle.Text = "已暂停";

            lblIdleThreshold.AutoSize = true;
            lblIdleThreshold.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
            lblIdleThreshold.ForeColor = Color.FromArgb(100, 116, 139);
            lblIdleThreshold.Margin = new Padding(0, 0, 0, 3);
            lblIdleThreshold.Text = "空闲阈值：读取中...";

            lblDisplaySupport.AutoSize = true;
            lblDisplaySupport.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
            lblDisplaySupport.ForeColor = Color.FromArgb(100, 116, 139);
            lblDisplaySupport.Margin = new Padding(0);
            lblDisplaySupport.Text = "屏幕能力：正在检测...";

            btnToggleWorking.Anchor = AnchorStyles.Right;
            btnToggleWorking.AutoSize = true;
            btnToggleWorking.BackColor = Color.FromArgb(37, 99, 235);
            btnToggleWorking.Cursor = Cursors.Hand;
            btnToggleWorking.FlatAppearance.BorderSize = 0;
            btnToggleWorking.FlatStyle = FlatStyle.Flat;
            btnToggleWorking.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold, GraphicsUnit.Point);
            btnToggleWorking.ForeColor = Color.White;
            btnToggleWorking.Margin = new Padding(0);
            btnToggleWorking.MinimumSize = new Size(104, 34);
            btnToggleWorking.Padding = new Padding(10, 0, 10, 0);
            btnToggleWorking.TabIndex = 0;
            btnToggleWorking.Text = "开启 Working";
            btnToggleWorking.UseVisualStyleBackColor = false;
            btnToggleWorking.Click += btnToggleWorking_Click;

            //
            // Row 1: 动态调暗失败警告横幅（默认折叠隐藏）
            //
            cardAlert.AccentBarColor = Color.FromArgb(245, 158, 11);
            cardAlert.AutoSize = true;
            cardAlert.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            cardAlert.BackColor = Color.FromArgb(255, 251, 235);
            cardAlert.BorderColor = Color.FromArgb(252, 211, 77);
            cardAlert.Dock = DockStyle.Fill;
            cardAlert.Margin = new Padding(0, 0, 0, 10);
            cardAlert.Padding = new Padding(14, 10, 12, 10);
            cardAlert.Visible = false;
            cardAlert.Controls.Add(alertCardLayout);

            alertCardLayout.AutoSize = true;
            alertCardLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            alertCardLayout.ColumnCount = 2;
            alertCardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            alertCardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            alertCardLayout.Dock = DockStyle.Fill;
            alertCardLayout.RowCount = 1;
            alertCardLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            alertCardLayout.Controls.Add(lblAlertText, 0, 0);
            alertCardLayout.Controls.Add(lnkAlertGuide, 1, 0);

            lblAlertText.AutoSize = true;
            lblAlertText.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
            lblAlertText.ForeColor = Color.FromArgb(146, 64, 14);
            lblAlertText.Margin = new Padding(0, 1, 8, 1);
            lblAlertText.MaximumSize = new Size(360, 0);
            lblAlertText.Text = "屏幕调暗未生效：显示器忽略了亮度修改";

            lnkAlertGuide.ActiveLinkColor = Color.FromArgb(180, 83, 9);
            lnkAlertGuide.Anchor = AnchorStyles.Right;
            lnkAlertGuide.AutoSize = true;
            lnkAlertGuide.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold, GraphicsUnit.Point);
            lnkAlertGuide.LinkBehavior = LinkBehavior.HoverUnderline;
            lnkAlertGuide.LinkColor = Color.FromArgb(180, 83, 9);
            lnkAlertGuide.Margin = new Padding(0, 1, 0, 1);
            lnkAlertGuide.Text = "排查指引";
            lnkAlertGuide.VisitedLinkColor = Color.FromArgb(180, 83, 9);
            lnkAlertGuide.LinkClicked += lnkAlertGuide_LinkClicked;

            //
            // Row 2: 工作时间段卡片
            //
            cardSchedule.AutoSize = true;
            cardSchedule.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            cardSchedule.BackColor = Color.White;
            cardSchedule.BorderColor = Color.FromArgb(220, 227, 236);
            cardSchedule.Dock = DockStyle.Fill;
            cardSchedule.Margin = new Padding(0, 0, 0, 10);
            cardSchedule.Padding = new Padding(16, 12, 16, 14);
            cardSchedule.Controls.Add(scheduleCardLayout);

            scheduleCardLayout.AutoSize = true;
            scheduleCardLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            scheduleCardLayout.ColumnCount = 1;
            scheduleCardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            scheduleCardLayout.Dock = DockStyle.Fill;
            scheduleCardLayout.RowCount = 2;
            scheduleCardLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            scheduleCardLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            scheduleCardLayout.Controls.Add(scheduleHeaderLayout, 0, 0);
            scheduleCardLayout.Controls.Add(schedulePickersLayout, 0, 1);

            scheduleHeaderLayout.AutoSize = true;
            scheduleHeaderLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            scheduleHeaderLayout.ColumnCount = 2;
            scheduleHeaderLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            scheduleHeaderLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            scheduleHeaderLayout.Dock = DockStyle.Fill;
            scheduleHeaderLayout.Margin = new Padding(0, 0, 0, 10);
            scheduleHeaderLayout.RowCount = 1;
            scheduleHeaderLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            scheduleHeaderLayout.Controls.Add(lblScheduleTitle, 0, 0);
            scheduleHeaderLayout.Controls.Add(lblScheduleHint, 1, 0);

            lblScheduleTitle.AutoSize = true;
            lblScheduleTitle.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold, GraphicsUnit.Point);
            lblScheduleTitle.ForeColor = Color.FromArgb(51, 65, 85);
            lblScheduleTitle.Margin = new Padding(0);
            lblScheduleTitle.Text = "工作时间段";

            lblScheduleHint.Anchor = AnchorStyles.Right;
            lblScheduleHint.AutoSize = true;
            lblScheduleHint.Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Regular, GraphicsUnit.Point);
            lblScheduleHint.ForeColor = Color.FromArgb(148, 163, 184);
            lblScheduleHint.Margin = new Padding(0, 2, 0, 0);
            lblScheduleHint.Text = "支持跨午夜时段（如 22:00:00 至 06:00:00）";

            schedulePickersLayout.AutoSize = true;
            schedulePickersLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            schedulePickersLayout.ColumnCount = 4;
            schedulePickersLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            schedulePickersLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            schedulePickersLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            schedulePickersLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            schedulePickersLayout.Dock = DockStyle.Fill;
            schedulePickersLayout.Margin = new Padding(0);
            schedulePickersLayout.RowCount = 1;
            schedulePickersLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            schedulePickersLayout.Controls.Add(lblStartTime, 0, 0);
            schedulePickersLayout.Controls.Add(dateTimePicker1, 1, 0);
            schedulePickersLayout.Controls.Add(lblEndTime, 2, 0);
            schedulePickersLayout.Controls.Add(dateTimePicker2, 3, 0);

            lblStartTime.Anchor = AnchorStyles.Left;
            lblStartTime.AutoSize = true;
            lblStartTime.ForeColor = Color.FromArgb(71, 85, 105);
            lblStartTime.Margin = new Padding(0, 0, 6, 0);
            lblStartTime.Text = "开始时间";

            dateTimePicker1.CustomFormat = "HH:mm:ss";
            dateTimePicker1.Dock = DockStyle.Fill;
            dateTimePicker1.Format = DateTimePickerFormat.Custom;
            dateTimePicker1.Margin = new Padding(0, 0, 16, 0);
            dateTimePicker1.Name = "dateTimePicker1";
            dateTimePicker1.ShowUpDown = true;
            dateTimePicker1.TabIndex = 1;
            dateTimePicker1.ValueChanged += dateTimePicker1_ValueChanged;

            lblEndTime.Anchor = AnchorStyles.Left;
            lblEndTime.AutoSize = true;
            lblEndTime.ForeColor = Color.FromArgb(71, 85, 105);
            lblEndTime.Margin = new Padding(0, 0, 6, 0);
            lblEndTime.Text = "结束时间";

            dateTimePicker2.CustomFormat = "HH:mm:ss";
            dateTimePicker2.Dock = DockStyle.Fill;
            dateTimePicker2.Format = DateTimePickerFormat.Custom;
            dateTimePicker2.Margin = new Padding(0);
            dateTimePicker2.Name = "dateTimePicker2";
            dateTimePicker2.ShowUpDown = true;
            dateTimePicker2.TabIndex = 2;
            dateTimePicker2.ValueChanged += dateTimePicker2_ValueChanged;

            //
            // Row 3: 启动与常驻选项卡片
            //
            cardOptions.AutoSize = true;
            cardOptions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            cardOptions.BackColor = Color.White;
            cardOptions.BorderColor = Color.FromArgb(220, 227, 236);
            cardOptions.Dock = DockStyle.Fill;
            cardOptions.Margin = new Padding(0, 0, 0, 12);
            cardOptions.Padding = new Padding(16, 12, 16, 12);
            cardOptions.Controls.Add(optionsCardLayout);

            optionsCardLayout.AutoSize = true;
            optionsCardLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            optionsCardLayout.ColumnCount = 1;
            optionsCardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            optionsCardLayout.Dock = DockStyle.Fill;
            optionsCardLayout.RowCount = 2;
            optionsCardLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            optionsCardLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            optionsCardLayout.Controls.Add(lblOptionsTitle, 0, 0);
            optionsCardLayout.Controls.Add(optionsGridLayout, 0, 1);

            lblOptionsTitle.AutoSize = true;
            lblOptionsTitle.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold, GraphicsUnit.Point);
            lblOptionsTitle.ForeColor = Color.FromArgb(51, 65, 85);
            lblOptionsTitle.Margin = new Padding(0, 0, 0, 8);
            lblOptionsTitle.Text = "启动与常驻";

            optionsGridLayout.AutoSize = true;
            optionsGridLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            optionsGridLayout.ColumnCount = 2;
            optionsGridLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            optionsGridLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            optionsGridLayout.Dock = DockStyle.Fill;
            optionsGridLayout.Margin = new Padding(0);
            optionsGridLayout.RowCount = 2;
            optionsGridLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            optionsGridLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            optionsGridLayout.Controls.Add(chkAutoRun, 0, 0);
            optionsGridLayout.Controls.Add(chkAutoMini, 1, 0);
            optionsGridLayout.Controls.Add(chkAutoStart, 0, 1);
            optionsGridLayout.SetColumnSpan(chkAutoStart, 2);

            chkAutoRun.AutoSize = true;
            chkAutoRun.ForeColor = Color.FromArgb(51, 65, 85);
            chkAutoRun.Margin = new Padding(0, 0, 8, 6);
            chkAutoRun.Name = "chkAutoRun";
            chkAutoRun.TabIndex = 3;
            chkAutoRun.Text = "启动时自动开启";
            chkAutoRun.UseVisualStyleBackColor = true;
            chkAutoRun.CheckedChanged += chkAutoRun_CheckedChanged;

            chkAutoMini.AutoSize = true;
            chkAutoMini.ForeColor = Color.FromArgb(51, 65, 85);
            chkAutoMini.Margin = new Padding(0, 0, 0, 6);
            chkAutoMini.Name = "chkAutoMini";
            chkAutoMini.TabIndex = 4;
            chkAutoMini.Text = "启动后最小化到托盘";
            chkAutoMini.UseVisualStyleBackColor = true;
            chkAutoMini.CheckedChanged += chkAutoMini_CheckedChanged;

            chkAutoStart.AutoSize = true;
            chkAutoStart.ForeColor = Color.FromArgb(51, 65, 85);
            chkAutoStart.Margin = new Padding(0);
            chkAutoStart.Name = "chkAutoStart";
            chkAutoStart.TabIndex = 5;
            chkAutoStart.Text = "开机自动启动（随当前用户登录静默运行）";
            chkAutoStart.UseVisualStyleBackColor = true;
            chkAutoStart.CheckedChanged += chkAutoStart_CheckedChanged;

            //
            // Row 4: 底部快捷操作栏
            //
            footerLayout.AutoSize = true;
            footerLayout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            footerLayout.ColumnCount = 2;
            footerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            footerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footerLayout.Dock = DockStyle.Fill;
            footerLayout.Margin = new Padding(0);
            footerLayout.RowCount = 1;
            footerLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            footerLayout.Controls.Add(footerLeftFlow, 0, 0);
            footerLayout.Controls.Add(btnExit, 1, 0);

            footerLeftFlow.AutoSize = true;
            footerLeftFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            footerLeftFlow.FlowDirection = FlowDirection.LeftToRight;
            footerLeftFlow.Margin = new Padding(0);
            footerLeftFlow.WrapContents = false;
            footerLeftFlow.Controls.Add(btnTestDim);
            footerLeftFlow.Controls.Add(btnHideTray);

            btnTestDim.AutoSize = true;
            btnTestDim.BackColor = Color.White;
            btnTestDim.Cursor = Cursors.Hand;
            btnTestDim.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnTestDim.FlatAppearance.BorderSize = 1;
            btnTestDim.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
            btnTestDim.FlatStyle = FlatStyle.Flat;
            btnTestDim.ForeColor = Color.FromArgb(30, 41, 59);
            btnTestDim.Margin = new Padding(0, 0, 8, 0);
            btnTestDim.MinimumSize = new Size(92, 32);
            btnTestDim.Padding = new Padding(10, 0, 10, 0);
            btnTestDim.TabIndex = 6;
            btnTestDim.Text = "测试调暗";
            btnTestDim.UseVisualStyleBackColor = false;
            btnTestDim.Click += btnTestDim_Click;

            btnHideTray.AutoSize = true;
            btnHideTray.BackColor = Color.White;
            btnHideTray.Cursor = Cursors.Hand;
            btnHideTray.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnHideTray.FlatAppearance.BorderSize = 1;
            btnHideTray.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
            btnHideTray.FlatStyle = FlatStyle.Flat;
            btnHideTray.ForeColor = Color.FromArgb(30, 41, 59);
            btnHideTray.Margin = new Padding(0);
            btnHideTray.MinimumSize = new Size(92, 32);
            btnHideTray.Padding = new Padding(10, 0, 10, 0);
            btnHideTray.TabIndex = 7;
            btnHideTray.Text = "隐藏托盘";
            btnHideTray.UseVisualStyleBackColor = false;
            btnHideTray.Click += btnHideTray_Click;

            btnExit.Anchor = AnchorStyles.Right;
            btnExit.AutoSize = true;
            btnExit.BackColor = Color.White;
            btnExit.Cursor = Cursors.Hand;
            btnExit.FlatAppearance.BorderColor = Color.FromArgb(252, 165, 165);
            btnExit.FlatAppearance.BorderSize = 1;
            btnExit.FlatAppearance.MouseOverBackColor = Color.FromArgb(254, 242, 242);
            btnExit.FlatStyle = FlatStyle.Flat;
            btnExit.ForeColor = Color.FromArgb(220, 38, 38);
            btnExit.Margin = new Padding(8, 0, 0, 0);
            btnExit.MinimumSize = new Size(88, 32);
            btnExit.Padding = new Padding(10, 0, 10, 0);
            btnExit.TabIndex = 8;
            btnExit.Text = "退出程序";
            btnExit.UseVisualStyleBackColor = false;
            btnExit.Click += exitToolStripMenuItem_Click;

            //
            // Form1
            //
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BackColor = Color.FromArgb(244, 246, 249);
            Controls.Add(rootLayout);
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Name = "Form1";
            StartPosition = FormStartPosition.CenterScreen;
            Text = "Working";
            FormClosing += Form1_FormClosing;

            contextMenuStrip1.ResumeLayout(false);
            rootLayout.ResumeLayout(false);
            rootLayout.PerformLayout();
            cardStatus.ResumeLayout(false);
            cardStatus.PerformLayout();
            statusCardLayout.ResumeLayout(false);
            statusCardLayout.PerformLayout();
            statusTextLayout.ResumeLayout(false);
            statusTextLayout.PerformLayout();
            statusHeadlineFlow.ResumeLayout(false);
            statusHeadlineFlow.PerformLayout();
            cardAlert.ResumeLayout(false);
            cardAlert.PerformLayout();
            alertCardLayout.ResumeLayout(false);
            alertCardLayout.PerformLayout();
            cardSchedule.ResumeLayout(false);
            cardSchedule.PerformLayout();
            scheduleCardLayout.ResumeLayout(false);
            scheduleCardLayout.PerformLayout();
            scheduleHeaderLayout.ResumeLayout(false);
            scheduleHeaderLayout.PerformLayout();
            schedulePickersLayout.ResumeLayout(false);
            schedulePickersLayout.PerformLayout();
            cardOptions.ResumeLayout(false);
            cardOptions.PerformLayout();
            optionsCardLayout.ResumeLayout(false);
            optionsCardLayout.PerformLayout();
            optionsGridLayout.ResumeLayout(false);
            optionsGridLayout.PerformLayout();
            footerLayout.ResumeLayout(false);
            footerLayout.PerformLayout();
            footerLeftFlow.ResumeLayout(false);
            footerLeftFlow.PerformLayout();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private System.Windows.Forms.Timer timer1 = null!;
        private NotifyIcon notifyIcon1 = null!;
        private ContextMenuStrip contextMenuStrip1 = null!;
        private ToolStripMenuItem toggleToolStripMenuItem = null!;
        private ToolStripMenuItem showToolStripMenuItem = null!;
        private ToolStripMenuItem hideTrayToolStripMenuItem = null!;
        private ToolStripSeparator toolStripSeparator1 = null!;
        private ToolStripMenuItem exitToolStripMenuItem = null!;

        private TableLayoutPanel rootLayout = null!;
        private CardPanel cardStatus = null!;
        private TableLayoutPanel statusCardLayout = null!;
        private TableLayoutPanel statusTextLayout = null!;
        private FlowLayoutPanel statusHeadlineFlow = null!;
        private StatusDotPanel statusDot = null!;
        private Label lblStatusTitle = null!;
        private Label lblIdleThreshold = null!;
        private Label lblDisplaySupport = null!;
        private Button btnToggleWorking = null!;

        private CardPanel cardAlert = null!;
        private TableLayoutPanel alertCardLayout = null!;
        private Label lblAlertText = null!;
        private LinkLabel lnkAlertGuide = null!;

        private CardPanel cardSchedule = null!;
        private TableLayoutPanel scheduleCardLayout = null!;
        private TableLayoutPanel scheduleHeaderLayout = null!;
        private Label lblScheduleTitle = null!;
        private Label lblScheduleHint = null!;
        private TableLayoutPanel schedulePickersLayout = null!;
        private Label lblStartTime = null!;
        private DateTimePicker dateTimePicker1 = null!;
        private Label lblEndTime = null!;
        private DateTimePicker dateTimePicker2 = null!;

        private CardPanel cardOptions = null!;
        private TableLayoutPanel optionsCardLayout = null!;
        private Label lblOptionsTitle = null!;
        private TableLayoutPanel optionsGridLayout = null!;
        private CheckBox chkAutoRun = null!;
        private CheckBox chkAutoMini = null!;
        private CheckBox chkAutoStart = null!;

        private TableLayoutPanel footerLayout = null!;
        private FlowLayoutPanel footerLeftFlow = null!;
        private Button btnTestDim = null!;
        private Button btnHideTray = null!;
        private Button btnExit = null!;
    }
}
