namespace Working
{
    partial class Form1
    {
        /// <summary>
        ///  Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        ///  Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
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

        /// <summary>
        ///  Required method for Designer support - do not modify
        ///  the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            timer1 = new System.Windows.Forms.Timer(components);
            label1 = new Label();
            button1 = new Button();
            notifyIcon1 = new NotifyIcon(components);
            contextMenuStrip1 = new ContextMenuStrip(components);
            toggleToolStripMenuItem = new ToolStripMenuItem();
            showToolStripMenuItem = new ToolStripMenuItem();
            toolStripSeparator1 = new ToolStripSeparator();
            exitToolStripMenuItem = new ToolStripMenuItem();
            dateTimePicker1 = new DateTimePicker();
            label2 = new Label();
            label3 = new Label();
            dateTimePicker2 = new DateTimePicker();
            contextMenuStrip1.SuspendLayout();
            SuspendLayout();
            //
            // timer1
            //
            timer1.Interval = 50000;
            timer1.Tick += timer1_Tick;
            //
            // label1
            //
            label1.Font = new Font("Microsoft YaHei UI", 30F, FontStyle.Regular, GraphicsUnit.Point);
            label1.ForeColor = Color.Red;
            label1.Location = new Point(-4, 246);
            label1.Margin = new Padding(4, 0, 4, 0);
            label1.Name = "label1";
            label1.Size = new Size(593, 65);
            label1.TabIndex = 1;
            label1.Text = "状态：已关闭";
            label1.TextAlign = ContentAlignment.MiddleCenter;
            //
            // button1
            //
            button1.Font = new Font("Microsoft YaHei UI", 50F, FontStyle.Regular, GraphicsUnit.Point);
            button1.ForeColor = SystemColors.MenuHighlight;
            button1.Location = new Point(45, 8);
            button1.Margin = new Padding(4);
            button1.Name = "button1";
            button1.Size = new Size(504, 178);
            button1.TabIndex = 0;
            button1.Text = "Working";
            button1.UseVisualStyleBackColor = true;
            button1.Click += button1_Click;
            //
            // notifyIcon1
            //
            notifyIcon1.ContextMenuStrip = contextMenuStrip1;
            notifyIcon1.Text = "Working";
            notifyIcon1.Visible = true;
            notifyIcon1.MouseClick += notifyIcon1_MouseClick;
            //
            // contextMenuStrip1
            //
            contextMenuStrip1.ImageScalingSize = new Size(20, 20);
            contextMenuStrip1.Items.AddRange(new ToolStripItem[]
            {
                toggleToolStripMenuItem,
                showToolStripMenuItem,
                toolStripSeparator1,
                exitToolStripMenuItem
            });
            contextMenuStrip1.Name = "contextMenuStrip1";
            contextMenuStrip1.Size = new Size(148, 82);
            //
            // toggleToolStripMenuItem
            //
            toggleToolStripMenuItem.Name = "toggleToolStripMenuItem";
            toggleToolStripMenuItem.Size = new Size(147, 24);
            toggleToolStripMenuItem.Text = "开启 Working";
            toggleToolStripMenuItem.Click += toggleToolStripMenuItem_Click;
            //
            // showToolStripMenuItem
            //
            showToolStripMenuItem.Name = "showToolStripMenuItem";
            showToolStripMenuItem.Size = new Size(147, 24);
            showToolStripMenuItem.Text = "显示主窗口";
            showToolStripMenuItem.Click += showToolStripMenuItem_Click;
            //
            // toolStripSeparator1
            //
            toolStripSeparator1.Name = "toolStripSeparator1";
            toolStripSeparator1.Size = new Size(144, 6);
            //
            // exitToolStripMenuItem
            //
            exitToolStripMenuItem.Name = "exitToolStripMenuItem";
            exitToolStripMenuItem.Size = new Size(147, 24);
            exitToolStripMenuItem.Text = "退出";
            exitToolStripMenuItem.Click += exitToolStripMenuItem_Click;
            //
            // dateTimePicker1
            //
            dateTimePicker1.CustomFormat = "HH:mm:ss";
            dateTimePicker1.Format = DateTimePickerFormat.Custom;
            dateTimePicker1.Location = new Point(137, 200);
            dateTimePicker1.Margin = new Padding(4);
            dateTimePicker1.Name = "dateTimePicker1";
            dateTimePicker1.ShowUpDown = true;
            dateTimePicker1.Size = new Size(149, 27);
            dateTimePicker1.TabIndex = 2;
            dateTimePicker1.ValueChanged += dateTimePicker1_ValueChanged;
            //
            // label2
            //
            label2.AutoSize = true;
            label2.Location = new Point(45, 205);
            label2.Margin = new Padding(4, 0, 4, 0);
            label2.Name = "label2";
            label2.Size = new Size(84, 20);
            label2.TabIndex = 3;
            label2.Text = "开始时间：";
            //
            // label3
            //
            label3.AutoSize = true;
            label3.Location = new Point(308, 205);
            label3.Margin = new Padding(4, 0, 4, 0);
            label3.Name = "label3";
            label3.Size = new Size(84, 20);
            label3.TabIndex = 5;
            label3.Text = "结束时间：";
            //
            // dateTimePicker2
            //
            dateTimePicker2.CustomFormat = "HH:mm:ss";
            dateTimePicker2.Format = DateTimePickerFormat.Custom;
            dateTimePicker2.Location = new Point(400, 200);
            dateTimePicker2.Margin = new Padding(4);
            dateTimePicker2.Name = "dateTimePicker2";
            dateTimePicker2.ShowUpDown = true;
            dateTimePicker2.Size = new Size(149, 27);
            dateTimePicker2.TabIndex = 4;
            dateTimePicker2.ValueChanged += dateTimePicker2_ValueChanged;
            //
            // Form1
            //
            AutoScaleDimensions = new SizeF(9F, 20F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(588, 335);
            Controls.Add(label3);
            Controls.Add(dateTimePicker2);
            Controls.Add(label2);
            Controls.Add(dateTimePicker1);
            Controls.Add(label1);
            Controls.Add(button1);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            Margin = new Padding(4);
            MaximizeBox = false;
            Name = "Form1";
            Text = "Working";
            FormClosing += Form1_FormClosing;
            contextMenuStrip1.ResumeLayout(false);
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion
        private Label label1 = null!;
        private Button button1 = null!;
        private System.Windows.Forms.Timer timer1 = null!;
        private NotifyIcon notifyIcon1 = null!;
        private ContextMenuStrip contextMenuStrip1 = null!;
        private ToolStripMenuItem toggleToolStripMenuItem = null!;
        private ToolStripMenuItem showToolStripMenuItem = null!;
        private ToolStripSeparator toolStripSeparator1 = null!;
        private ToolStripMenuItem exitToolStripMenuItem = null!;
        private DateTimePicker dateTimePicker1 = null!;
        private Label label2 = null!;
        private Label label3 = null!;
        private DateTimePicker dateTimePicker2 = null!;
    }
}
