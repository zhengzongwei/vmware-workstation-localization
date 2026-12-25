using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace VmwareLocalization.Installer
{
    /// <summary>
    /// One-click patch installer UI. All install logic is native (PatchEngine);
    /// this form only shows friendly progress and delegates writes to it.
    /// </summary>
    internal sealed class MainForm : Form
    {
        private const string TargetVersion = "26.5.0";
        private const string TargetBuild = "25993741";

        private static readonly Color Ink = Color.FromArgb(15, 23, 42);
        private static readonly Color Muted = Color.FromArgb(71, 85, 105);
        private static readonly Color Soft = Color.FromArgb(100, 116, 139);
        private static readonly Color Accent = Color.FromArgb(37, 99, 235);
        private static readonly Color Success = Color.FromArgb(4, 120, 87);
        private static readonly Color Danger = Color.FromArgb(185, 28, 28);
        private static readonly Color Warning = Color.FromArgb(180, 83, 9);
        private static readonly Color BodyBack = Color.FromArgb(245, 247, 251);

        private string autoAction;
        private readonly bool exitAfter;

        private Label eyebrowLabel;
        private Label headlineLabel;
        private Label descriptionLabel;
        private Label dotLabel;
        private Label detectedTitleLabel;
        private Label detectedDetailLabel;
        private Label statusLabel;
        private SlimProgressBar progressBar;
        private Button primaryButton;
        private Button restoreButton;
        private LinkLabel logLink;
        private Label footerLabel;

        private InstallInfo detected;
        private bool canInstall;
        private bool busy;
        private bool handedOff;
        private string primaryMode = "install";
        private string currentAction = "install";

        public MainForm(string autoAction, bool exitAfter = false)
        {
            this.autoAction = autoAction;
            this.exitAfter = exitAfter;
            Text = "VMware Workstation 中文补丁（26H2）";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(820, 520);
            MinimumSize = new Size(760, 505);
            BackColor = BodyBack;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Font = UiFont(9.5F, FontStyle.Regular);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            BuildUi();
            RefreshDetectionCard();
            ShowIdle();
        }

        private static Font UiFont(float size, FontStyle style)
        {
            try { return new Font("Microsoft YaHei UI", size, style); }
            catch { return new Font(SystemFonts.MessageBoxFont.FontFamily, size, style); }
        }

        private void BuildUi()
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Margin = new Padding(0);
            root.Padding = new Padding(0);
            root.ColumnCount = 1;
            root.RowCount = 2;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 98F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            HeaderPanel header = new HeaderPanel();
            header.Dock = DockStyle.Fill;
            header.Margin = new Padding(0);
            Label title = new Label();
            title.Text = "VMware Workstation 中文补丁";
            title.AutoSize = true;
            title.BackColor = Color.Transparent;
            title.ForeColor = Color.White;
            title.Font = UiFont(19F, FontStyle.Bold);
            title.Location = new Point(30, 19);
            header.Controls.Add(title);
            Label subtitle = new Label();
            subtitle.Text = "26H2  ·  VMware Workstation 26.5.0 build-25993741  ·  简体中文";
            subtitle.AutoSize = true;
            subtitle.BackColor = Color.Transparent;
            subtitle.ForeColor = Color.FromArgb(191, 219, 254);
            subtitle.Font = UiFont(9.5F, FontStyle.Regular);
            subtitle.Location = new Point(32, 61);
            header.Controls.Add(subtitle);
            Label badge = new Label();
            badge.Text = "一键补丁 · 可恢复";
            badge.AutoSize = true;
            badge.BackColor = Color.FromArgb(30, 64, 175);
            badge.ForeColor = Color.FromArgb(219, 234, 254);
            badge.Font = UiFont(9F, FontStyle.Bold);
            badge.Padding = new Padding(11, 5, 11, 5);
            header.Controls.Add(badge);
            header.Layout += delegate
            {
                badge.Location = new Point(Math.Max(30, header.ClientSize.Width - badge.Width - 28), 25);
            };

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.BackColor = BodyBack;
            body.Margin = new Padding(0);
            body.Padding = new Padding(32, 24, 32, 14);
            body.ColumnCount = 1;
            body.RowCount = 9;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 82F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 14F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 62F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));

            eyebrowLabel = new Label();
            eyebrowLabel.Dock = DockStyle.Fill;
            eyebrowLabel.Margin = new Padding(0);
            eyebrowLabel.Font = UiFont(9F, FontStyle.Bold);
            eyebrowLabel.ForeColor = Accent;
            eyebrowLabel.TextAlign = ContentAlignment.MiddleLeft;
            body.Controls.Add(eyebrowLabel, 0, 0);

            headlineLabel = new Label();
            headlineLabel.Dock = DockStyle.Fill;
            headlineLabel.Margin = new Padding(0);
            headlineLabel.Font = UiFont(21F, FontStyle.Bold);
            headlineLabel.ForeColor = Ink;
            headlineLabel.TextAlign = ContentAlignment.MiddleLeft;
            body.Controls.Add(headlineLabel, 0, 1);

            descriptionLabel = new Label();
            descriptionLabel.Dock = DockStyle.Fill;
            descriptionLabel.Margin = new Padding(0, 0, 0, 2);
            descriptionLabel.Font = UiFont(10F, FontStyle.Regular);
            descriptionLabel.ForeColor = Muted;
            descriptionLabel.TextAlign = ContentAlignment.TopLeft;
            body.Controls.Add(descriptionLabel, 0, 2);

            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 2, 0, 6);
            dotLabel = new Label();
            dotLabel.AutoSize = true;
            dotLabel.Font = UiFont(11F, FontStyle.Regular);
            dotLabel.Location = new Point(16, 14);
            dotLabel.BackColor = Color.Transparent;
            card.Controls.Add(dotLabel);
            detectedTitleLabel = new Label();
            detectedTitleLabel.AutoSize = true;
            detectedTitleLabel.Font = UiFont(11F, FontStyle.Bold);
            detectedTitleLabel.ForeColor = Ink;
            detectedTitleLabel.BackColor = Color.Transparent;
            detectedTitleLabel.Location = new Point(40, 13);
            card.Controls.Add(detectedTitleLabel);
            detectedDetailLabel = new Label();
            detectedDetailLabel.AutoSize = false;
            detectedDetailLabel.Font = UiFont(9F, FontStyle.Regular);
            detectedDetailLabel.ForeColor = Muted;
            detectedDetailLabel.BackColor = Color.Transparent;
            detectedDetailLabel.Location = new Point(40, 42);
            detectedDetailLabel.Height = 24;
            detectedDetailLabel.AutoEllipsis = true;
            detectedDetailLabel.TextAlign = ContentAlignment.MiddleLeft;
            card.Controls.Add(detectedDetailLabel);
            card.Layout += delegate { detectedDetailLabel.Width = Math.Max(100, card.ClientSize.Width - 58); };
            body.Controls.Add(card, 0, 3);

            statusLabel = new Label();
            statusLabel.Dock = DockStyle.Fill;
            statusLabel.Margin = new Padding(0);
            statusLabel.Font = UiFont(9.5F, FontStyle.Bold);
            statusLabel.ForeColor = Ink;
            statusLabel.TextAlign = ContentAlignment.BottomLeft;
            statusLabel.AutoEllipsis = true;
            body.Controls.Add(statusLabel, 0, 4);

            progressBar = new SlimProgressBar();
            progressBar.Dock = DockStyle.Fill;
            progressBar.Margin = new Padding(0, 2, 0, 4);
            body.Controls.Add(progressBar, 0, 5);

            FlowLayoutPanel buttonRow = new FlowLayoutPanel();
            buttonRow.Dock = DockStyle.Fill;
            buttonRow.Margin = new Padding(0);
            buttonRow.Padding = new Padding(0, 5, 0, 0);
            buttonRow.WrapContents = false;
            buttonRow.FlowDirection = FlowDirection.LeftToRight;
            buttonRow.BackColor = Color.Transparent;

            primaryButton = MakeButton("安装中文补丁", 190, true);
            primaryButton.Click += delegate
            {
                if (primaryMode == "close") Close();
                else if (primaryMode == "uninstall") StartAction("uninstall");
                else StartAction("install");
            };
            buttonRow.Controls.Add(primaryButton);
            restoreButton = MakeButton("恢复原版", 146, false);
            restoreButton.Click += delegate { StartAction("uninstall"); };
            buttonRow.Controls.Add(restoreButton);
            body.Controls.Add(buttonRow, 0, 6);

            FlowLayoutPanel footerRow = new FlowLayoutPanel();
            footerRow.Dock = DockStyle.Fill;
            footerRow.Margin = new Padding(0);
            footerRow.Padding = new Padding(0);
            footerRow.WrapContents = false;
            footerRow.BackColor = Color.Transparent;
            footerLabel = new Label();
            footerLabel.Text = "安装前自动关闭空闲的 Workstation 与托盘图标；虚拟机仍在运行时不会强制关闭。";
            footerLabel.AutoSize = true;
            footerLabel.Font = UiFont(8.5F, FontStyle.Regular);
            footerLabel.ForeColor = Soft;
            footerLabel.Margin = new Padding(0, 4, 12, 0);
            footerRow.Controls.Add(footerLabel);
            logLink = new LinkLabel();
            logLink.Text = "打开诊断日志";
            logLink.AutoSize = true;
            logLink.Font = UiFont(8.5F, FontStyle.Regular);
            logLink.LinkColor = Accent;
            logLink.ActiveLinkColor = Success;
            logLink.Visible = false;
            logLink.Margin = new Padding(0, 4, 0, 0);
            logLink.Click += delegate { OpenLog(); };
            footerRow.Controls.Add(logLink);
            body.Controls.Add(footerRow, 0, 8);

            root.Controls.Add(header, 0, 0);
            root.Controls.Add(body, 0, 1);
            Controls.Add(root);
        }

        private static Button MakeButton(string text, int width, bool primary)
        {
            Button button = new Button();
            button.Text = text;
            button.Width = width;
            button.Height = 44;
            button.Margin = new Padding(0, 0, 12, 0);
            button.FlatStyle = FlatStyle.Flat;
            button.Font = UiFont(10.5F, FontStyle.Bold);
            button.Cursor = Cursors.Hand;
            button.UseVisualStyleBackColor = false;
            if (primary)
            {
                button.BackColor = Accent;
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = Accent;
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(29, 78, 216);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(30, 64, 175);
            }
            else
            {
                button.BackColor = Color.White;
                button.ForeColor = Color.FromArgb(30, 41, 59);
                button.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.MouseOverBackColor = Color.FromArgb(239, 246, 255);
                button.FlatAppearance.MouseDownBackColor = Color.FromArgb(219, 234, 254);
            }
            return button;
        }

        private void RefreshDetectionCard()
        {
            detected = PatchEngine.DetectInstallation(null);
            if (detected.Found && !string.IsNullOrEmpty(detected.Version))
            {
                if (detected.Version == TargetVersion && detected.Build == TargetBuild)
                {
                    dotLabel.Text = "●";
                    dotLabel.ForeColor = Color.FromArgb(34, 197, 94);
                    detectedTitleLabel.Text = "已检测到 VMware Workstation";
                    detectedDetailLabel.Text = detected.FileVersion + "   ·   " + detected.InstallPath;
                    canInstall = true;
                }
                else
                {
                    dotLabel.Text = "●";
                    dotLabel.ForeColor = Color.FromArgb(245, 158, 11);
                    detectedTitleLabel.Text = "检测到其他版本，此补丁暂不适用";
                    detectedDetailLabel.Text = "当前：" + detected.FileVersion + "   ·   需要：" + TargetVersion + " build-" + TargetBuild;
                    canInstall = false;
                }
            }
            else
            {
                dotLabel.Text = "●";
                dotLabel.ForeColor = Danger;
                detectedTitleLabel.Text = "未检测到可用的 VMware Workstation";
                detectedDetailLabel.Text = detected.Error ?? "请确认已正确安装 VMware Workstation。";
                canInstall = false;
            }
            detectedTitleLabel.ForeColor = canInstall ? Ink : Danger;
            restoreButton.Enabled = !busy && PatchEngine.HasRestorableBackup(null);
        }

        private void SetProgressColor(Color color)
        {
            progressBar.FillColor = color;
        }

        private void ShowIdle()
        {
            primaryMode = "install";
            primaryButton.Text = "安装中文补丁";
            eyebrowLabel.Text = "VMWARE WORKSTATION 26H2  ·  简体中文补丁";
            if (canInstall)
            {
                headlineLabel.Text = "为 Workstation 换上中文界面";
                headlineLabel.ForeColor = Ink;
                descriptionLabel.Text = "一键安装简体中文补丁。安装时会自动关闭空闲的 Workstation 与托盘图标；若虚拟机正在运行，会先提醒你退出，避免中断工作。";
                statusLabel.Text = "准备就绪。点击“安装中文补丁”开始。";
                statusLabel.ForeColor = Ink;
                primaryButton.Enabled = true;
            }
            else
            {
                headlineLabel.Text = "当前环境暂不能安装此补丁";
                headlineLabel.ForeColor = Ink;
                descriptionLabel.Text = "此补丁仅适用于 VMware Workstation " + TargetVersion + " build-" + TargetBuild + "。请核对上方检测结果。";
                statusLabel.Text = detected.Found ? "版本不匹配，未进行任何修改。" : "未检测到 Workstation。";
                statusLabel.ForeColor = Warning;
                primaryButton.Enabled = false;
            }
            descriptionLabel.ForeColor = Muted;
            SetProgressColor(Accent);
            progressBar.Value = 0;
            logLink.Visible = false;
            restoreButton.Enabled = PatchEngine.HasRestorableBackup(null);
        }

        private void ShowWorking(string action)
        {
            busy = true;
            UseWaitCursor = true;
            primaryMode = action;
            eyebrowLabel.Text = action == "install" ? "正在安装补丁" : (action == "uninstall" ? "正在恢复原版" : "正在检查环境");
            headlineLabel.Text = action == "install" ? "正在安装中文补丁…" : (action == "uninstall" ? "正在恢复为原版…" : "正在检查补丁环境…");
            headlineLabel.ForeColor = Ink;
            descriptionLabel.Text = action == "install"
                ? "补丁会自动处理空闲的 Workstation 和托盘图标，并保留备份。请稍候，不要关闭此窗口。"
                : (action == "uninstall" ? "正在核对当前语言文件并恢复安装前的状态。请稍候，不要关闭此窗口。" : "正在验证版本、基础资源和合并结果，不会写入任何文件。");
            descriptionLabel.ForeColor = Muted;
            statusLabel.Text = "正在准备…";
            statusLabel.ForeColor = Accent;
            primaryButton.Enabled = false;
            restoreButton.Enabled = false;
            logLink.Visible = false;
            SetProgressColor(Accent);
            progressBar.Value = 0;
        }

        private void ShowError(string message)
        {
            busy = false;
            UseWaitCursor = false;
            if (currentAction == "uninstall")
            {
                eyebrowLabel.Text = "恢复未完成";
                headlineLabel.Text = "未能恢复为原版";
                primaryMode = "uninstall";
                primaryButton.Text = "重试恢复";
            }
            else
            {
                eyebrowLabel.Text = currentAction == "dry-run" ? "检查未通过" : "安装未完成";
                headlineLabel.Text = "未能完成安装";
                primaryMode = "install";
                primaryButton.Text = "重试安装";
            }
            headlineLabel.ForeColor = Danger;
            descriptionLabel.Text = message;
            descriptionLabel.ForeColor = Muted;
            statusLabel.Text = "请根据上方提示处理后再试。未完成的操作已尽量自动回滚。";
            statusLabel.ForeColor = Danger;
            SetProgressColor(Danger);
            progressBar.Value = 0;
            primaryButton.Enabled = currentAction == "uninstall" ? true : canInstall;
            restoreButton.Enabled = PatchEngine.HasRestorableBackup(null);
            logLink.Visible = true;
        }

        private void ShowSuccess(PatchOutcome outcome)
        {
            busy = false;
            UseWaitCursor = false;
            RefreshDetectionCard();
            logLink.Visible = false;
            progressBar.Value = 100;
            if (outcome.Action == "dry-run")
            {
                eyebrowLabel.Text = "检查通过";
                headlineLabel.Text = "补丁已就绪";
                headlineLabel.ForeColor = Ink;
                descriptionLabel.Text = outcome.Message;
                statusLabel.Text = "检查通过，可以安装。";
                statusLabel.ForeColor = Success;
                primaryMode = "install";
                primaryButton.Text = "安装中文补丁";
                primaryButton.Enabled = canInstall;
                restoreButton.Enabled = PatchEngine.HasRestorableBackup(null);
            }
            else if (outcome.Action == "install")
            {
                eyebrowLabel.Text = "操作完成";
                headlineLabel.Text = outcome.Headline;
                headlineLabel.ForeColor = Success;
                descriptionLabel.Text = outcome.Message;
                statusLabel.Text = "中文补丁已安装成功，并已保留可恢复的备份。";
                statusLabel.ForeColor = Success;
                primaryMode = "close";
                primaryButton.Text = "完成";
                primaryButton.Enabled = true;
                restoreButton.Enabled = PatchEngine.HasRestorableBackup(null);
            }
            else
            {
                eyebrowLabel.Text = "操作完成";
                headlineLabel.Text = outcome.Headline;
                headlineLabel.ForeColor = Success;
                descriptionLabel.Text = outcome.Message;
                statusLabel.Text = "已恢复安装前的语言目录与偏好设置。";
                statusLabel.ForeColor = Success;
                primaryMode = "close";
                primaryButton.Text = "完成";
                primaryButton.Enabled = true;
                restoreButton.Enabled = false;
            }
            SetProgressColor(Success);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!string.IsNullOrEmpty(autoAction))
            {
                string action = autoAction;
                autoAction = null;
                BeginInvoke(new Action(delegate { StartAction(action); }));
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && !handedOff)
            {
                e.Cancel = true;
                statusLabel.Text = "补丁正在处理中，请稍候完成后再关闭。";
                statusLabel.ForeColor = Warning;
            }
            base.OnFormClosing(e);
        }

        private static bool IsAdministrator()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        private void RequestElevation(string action)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = Application.ExecutablePath;
                info.Arguments = "--auto " + action;
                info.UseShellExecute = true;
                info.Verb = "runas";
                Process.Start(info);
                handedOff = true;
                Close();
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223)
                {
                    statusLabel.Text = "已取消管理员授权，没有进行任何更改。";
                    statusLabel.ForeColor = Warning;
                }
                else
                {
                    ShowError("无法请求管理员权限：" + ex.Message);
                }
            }
            catch (Exception ex)
            {
                ShowError("无法启动管理员窗口：" + ex.Message);
            }
        }

        private void StartAction(string action)
        {
            if (busy || handedOff) return;
            currentAction = action;
            if (action != "dry-run" && !IsAdministrator())
            {
                RequestElevation(action);
                return;
            }
            if (action == "install" && !canInstall)
            {
                ShowError("当前安装的 Workstation 版本或状态不受此补丁支持，未进行任何更改。");
                return;
            }
            ShowWorking(action);

            Thread worker = new Thread(delegate()
            {
                PatchOutcome outcome = null;
                Exception failure = null;
                try
                {
                    PatchOptions options = new PatchOptions();
                    options.SkipProcessCheck = action == "dry-run";
                    PatchEngine engine = new PatchEngine(options, delegate(PatchProgress progress)
                    {
                        PostProgress(progress);
                    });
                    if (action == "install") outcome = engine.Install();
                    else if (action == "uninstall") outcome = engine.Restore();
                    else outcome = engine.DryRun();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                PostCompletion(action, outcome, failure);
            });
            worker.IsBackground = true;
            worker.Name = "vmware-l10n-patch";
            worker.Start();
        }

        private void PostProgress(PatchProgress progress)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate
                {
                    if (!busy) return;
                    statusLabel.Text = progress.Message;
                    progressBar.Value = progress.Percent;
                }));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void PostCompletion(string action, PatchOutcome outcome, Exception failure)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate { Complete(action, outcome, failure); }));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void Complete(string action, PatchOutcome outcome, Exception failure)
        {
            if (failure != null)
            {
                string message = failure is PatchException ? failure.Message : "补丁过程出现内部错误，未完成。诊断日志：" + PatchEngine.DefaultLogPath();
                ShowError(message);
                FinishAutomation(1);
                return;
            }
            ShowSuccess(outcome);
            FinishAutomation(0);
        }

        private void FinishAutomation(int exitCode)
        {
            if (!exitAfter) return;
            Environment.ExitCode = exitCode;
            // Leave the BeginInvoke completion callback before closing; closing
            // synchronously from inside it can re-enter WmClose during dispose.
            BeginInvoke(new Action(delegate { Close(); }));
        }

        private void OpenLog()
        {
            try
            {
                string path = PatchEngine.DefaultLogPath();
                if (!File.Exists(path))
                {
                    MessageBox.Show(this, "本次没有生成诊断日志。", "诊断日志", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                ProcessStartInfo info = new ProcessStartInfo("notepad.exe", "\"" + path + "\"");
                info.UseShellExecute = true;
                Process.Start(info);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开诊断日志：" + ex.Message, "诊断日志", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private sealed class CardPanel : Panel
        {
            public CardPanel()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle rect = new Rectangle(1, 1, Width - 3, Height - 3);
                using (GraphicsPath path = Rounded(rect, 12))
                using (SolidBrush fill = new SolidBrush(Color.White))
                using (Pen border = new Pen(Color.FromArgb(226, 232, 240), 1F))
                {
                    e.Graphics.FillPath(fill, path);
                    e.Graphics.DrawPath(border, path);
                }
            }
        }

        private sealed class SlimProgressBar : Control
        {
            private int progressValue;
            private Color fillColor = Color.FromArgb(37, 99, 235);

            public SlimProgressBar()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            public int Value
            {
                get { return progressValue; }
                set
                {
                    int bounded = Math.Max(0, Math.Min(100, value));
                    if (bounded == progressValue) return;
                    progressValue = bounded;
                    Invalidate();
                }
            }

            public Color FillColor
            {
                get { return fillColor; }
                set { fillColor = value; Invalidate(); }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle track = new Rectangle(0, Math.Max(0, (Height - 8) / 2), Math.Max(1, Width - 1), Math.Min(8, Height));
                using (GraphicsPath trackPath = Rounded(track, 4))
                using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(226, 232, 240)))
                {
                    e.Graphics.FillPath(trackBrush, trackPath);
                }
                if (progressValue <= 0) return;
                int fillWidth = Math.Max(4, (int)Math.Round(track.Width * (progressValue / 100.0)));
                Rectangle fill = new Rectangle(track.X, track.Y, fillWidth, track.Height);
                using (GraphicsPath fillPath = Rounded(track, 4))
                using (SolidBrush fillBrush = new SolidBrush(fillColor))
                {
                    e.Graphics.SetClip(fillPath);
                    e.Graphics.FillRectangle(fillBrush, fill);
                    e.Graphics.ResetClip();
                }
            }
        }

        private static GraphicsPath Rounded(Rectangle rect, int radius)
        {
            int diameter = Math.Max(1, Math.Min(radius * 2, Math.Min(rect.Width, rect.Height)));
            GraphicsPath path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
            path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private sealed class HeaderPanel : Panel
        {
            public HeaderPanel()
            {
                ResizeRedraw = true;
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
                BackColor = Color.FromArgb(15, 23, 42);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                using (LinearGradientBrush brush = new LinearGradientBrush(ClientRectangle, Color.FromArgb(15, 23, 42), Color.FromArgb(30, 64, 175), 12F))
                {
                    e.Graphics.FillRectangle(brush, ClientRectangle);
                }
                using (Pen accent = new Pen(Color.FromArgb(56, 189, 248), 2F))
                {
                    e.Graphics.DrawLine(accent, 0, Height - 1, Width, Height - 1);
                }
            }
        }
    }
}
