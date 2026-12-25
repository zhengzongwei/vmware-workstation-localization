using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace VmwareLocalization.Installer
{
    /// <summary>
    /// Workstation-setup-style wizard for the native patch engine:
    /// purple brand sidebar + white content pane + gray button bar.
    /// Pages: Welcome -> Installing -> Finish, with a friendly Error page.
    /// </summary>
    internal sealed class WizardForm : Form
    {
        private const string TargetVersion = "26.5.0";
        private const string TargetBuild = "25993741";

        private enum WizardPage
        {
            Welcome,
            Progress,
            Finish,
            Error
        }

        private static readonly Color Accent = Color.FromArgb(93, 63, 143);
        private static readonly Color Heading = Color.FromArgb(15, 23, 42);
        private static readonly Color Muted = Color.FromArgb(55, 65, 81);
        private static readonly Color Soft = Color.FromArgb(100, 116, 139);
        private static readonly Color Success = Color.FromArgb(4, 120, 87);
        private static readonly Color Danger = Color.FromArgb(185, 28, 28);
        private static readonly Color ButtonBarBack = Color.FromArgb(240, 240, 240);

        private string autoAction;
        private readonly bool exitAfter;

        private Label headerTitleLabel;
        private Label headerSubtitleLabel;
        private Panel pageHost;
        private Panel contentHost;
        private Panel welcomePage;
        private Panel progressPage;
        private Panel finishPage;
        private Panel errorPage;
        private Panel buttonBar;
        private Button backButton;
        private Button nextButton;
        private Button cancelButton;

        private Label welcomeHeadingLabel;
        private Label welcomeBodyLabel;
        private Label welcomeDetectedLabel;
        private Label progressHeadlineLabel;
        private Label progressDetailLabel;
        private ProgressBar progressBar;
        private Label finishHeadingLabel;
        private Label finishBodyLabel;
        private Label errorHeadingLabel;
        private Label errorBodyLabel;

        private WizardPage currentPage;
        private InstallInfo detected;
        private bool canInstall;
        private bool busy;
        private bool handedOff;
        private string lastAction = "install";

        public WizardForm(string autoAction, bool exitAfter = false)
        {
            this.autoAction = autoAction;
            this.exitAfter = exitAfter;

            Text = "VMware Workstation Pro 26H2 简体中文补丁安装向导";
            Font = UiFont(9F, FontStyle.Regular);
            BackColor = Color.White;
            ClientSize = new Size(650, 470);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            BuildUi();
            RefreshDetection();
            ShowWelcome();
        }

        private static Font UiFont(float size, FontStyle style)
        {
            return NamedFont("Microsoft YaHei UI", size, style);
        }

        private static Font NamedFont(string family, float size, FontStyle style)
        {
            try { return new Font(family, size, style); }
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
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));

            TableLayoutPanel main = new TableLayoutPanel();
            main.Dock = DockStyle.Fill;
            main.Margin = new Padding(0);
            main.Padding = new Padding(0);
            main.ColumnCount = 2;
            main.RowCount = 1;
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 166F));
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            BrandSidebar sidebar = new BrandSidebar();
            sidebar.Dock = DockStyle.Fill;
            sidebar.Margin = new Padding(0);

            pageHost = new Panel();
            pageHost.Dock = DockStyle.Fill;
            pageHost.Margin = new Padding(0);
            pageHost.BackColor = Color.White;

            headerTitleLabel = new Label();
            headerTitleLabel.AutoSize = false;
            headerTitleLabel.BackColor = Color.White;
            headerTitleLabel.Font = UiFont(12.5F, FontStyle.Bold);
            headerTitleLabel.ForeColor = Heading;
            headerTitleLabel.Location = new Point(22, 18);
            headerTitleLabel.Size = new Size(438, 52);
            pageHost.Controls.Add(headerTitleLabel);

            headerSubtitleLabel = new Label();
            headerSubtitleLabel.AutoSize = false;
            headerSubtitleLabel.BackColor = Color.White;
            headerSubtitleLabel.Font = UiFont(9F, FontStyle.Regular);
            headerSubtitleLabel.ForeColor = Muted;
            headerSubtitleLabel.Location = new Point(22, 70);
            headerSubtitleLabel.Size = new Size(438, 22);
            pageHost.Controls.Add(headerSubtitleLabel);

            contentHost = new Panel();
            contentHost.Location = new Point(0, 96);
            contentHost.Size = new Size(484, 326);
            contentHost.BackColor = Color.White;
            pageHost.Controls.Add(contentHost);
            pageHost.Layout += delegate
            {
                int width = Math.Max(120, pageHost.ClientSize.Width - 44);
                headerTitleLabel.Width = width;
                headerSubtitleLabel.Width = width;
                contentHost.Bounds = new Rectangle(0, 96, pageHost.ClientSize.Width, Math.Max(120, pageHost.ClientSize.Height - 96));
            };

            welcomePage = CreatePage();
            BuildWelcomePage();
            progressPage = CreatePage();
            BuildProgressPage();
            finishPage = CreatePage();
            BuildFinishPage();
            errorPage = CreatePage();
            BuildErrorPage();
            contentHost.Controls.Add(welcomePage);
            contentHost.Controls.Add(progressPage);
            contentHost.Controls.Add(finishPage);
            contentHost.Controls.Add(errorPage);

            main.Controls.Add(sidebar, 0, 0);
            main.Controls.Add(pageHost, 1, 0);

            buttonBar = new Panel();
            buttonBar.Dock = DockStyle.Fill;
            buttonBar.Margin = new Padding(0);
            buttonBar.BackColor = ButtonBarBack;
            buttonBar.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen line = new Pen(Color.FromArgb(217, 217, 217), 1F))
                {
                    e.Graphics.DrawLine(line, 0, 0, buttonBar.Width, 0);
                }
            };

            backButton = MakeWizardButton("上一步(&B)", 86);
            backButton.Click += delegate { };
            buttonBar.Controls.Add(backButton);
            nextButton = MakeWizardButton("下一步(&N) >", 98);
            nextButton.Click += delegate { OnNext(); };
            buttonBar.Controls.Add(nextButton);
            cancelButton = MakeWizardButton("取消", 84);
            cancelButton.Click += delegate { if (!busy) Close(); };
            buttonBar.Controls.Add(cancelButton);
            buttonBar.Layout += delegate { PositionButtons(); };

            root.Controls.Add(main, 0, 0);
            root.Controls.Add(buttonBar, 0, 1);
            Controls.Add(root);
            AcceptButton = nextButton;
            CancelButton = cancelButton;
        }

        private Panel CreatePage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.Margin = new Padding(0);
            page.BackColor = Color.White;
            page.Visible = false;
            return page;
        }

        private Button MakeWizardButton(string text, int width)
        {
            Button button = new Button();
            button.Text = text;
            button.Width = width;
            button.Height = 28;
            button.FlatStyle = FlatStyle.System;
            button.Font = UiFont(9F, FontStyle.Regular);
            button.UseVisualStyleBackColor = true;
            button.TabIndex = 0;
            return button;
        }

        private void BuildWelcomePage()
        {
            welcomeHeadingLabel = new Label();
            welcomeHeadingLabel.Text = "新增简体中文语言支持";
            welcomeHeadingLabel.AutoSize = false;
            welcomeHeadingLabel.Location = new Point(22, 0);
            welcomeHeadingLabel.Size = new Size(438, 28);
            welcomeHeadingLabel.Font = UiFont(12F, FontStyle.Bold);
            welcomeHeadingLabel.ForeColor = Accent;
            welcomePage.Controls.Add(welcomeHeadingLabel);

            welcomeBodyLabel = new Label();
            welcomeBodyLabel.Text = "此向导将为已安装的 VMware Workstation 26H2 添加简体中文界面。\r\n\r\n适用版本：VMware Workstation 26H2（26.5.0 build-25993741）\r\n界面语言：简体中文（zh_CN）\r\n\r\n安装时会自动关闭空闲的 Workstation 和托盘图标；如果虚拟机正在运行，会先提示你退出，不会强制中断。";
            welcomeBodyLabel.AutoSize = false;
            welcomeBodyLabel.Location = new Point(22, 34);
            welcomeBodyLabel.Size = new Size(438, 190);
            welcomeBodyLabel.Font = UiFont(9.5F, FontStyle.Regular);
            welcomeBodyLabel.ForeColor = Muted;
            welcomePage.Controls.Add(welcomeBodyLabel);

            welcomeDetectedLabel = new Label();
            welcomeDetectedLabel.AutoSize = false;
            welcomeDetectedLabel.Location = new Point(22, 240);
            welcomeDetectedLabel.Size = new Size(438, 24);
            welcomeDetectedLabel.Font = UiFont(9F, FontStyle.Regular);
            welcomeDetectedLabel.AutoEllipsis = true;
            welcomeDetectedLabel.ForeColor = Soft;
            welcomePage.Controls.Add(welcomeDetectedLabel);
        }

        private void BuildProgressPage()
        {
            progressHeadlineLabel = new Label();
            progressHeadlineLabel.AutoSize = false;
            progressHeadlineLabel.Location = new Point(22, 0);
            progressHeadlineLabel.Size = new Size(438, 30);
            progressHeadlineLabel.Font = UiFont(12F, FontStyle.Bold);
            progressHeadlineLabel.ForeColor = Heading;
            progressHeadlineLabel.AutoEllipsis = true;
            progressPage.Controls.Add(progressHeadlineLabel);

            progressDetailLabel = new Label();
            progressDetailLabel.Text = "请稍候，安装程序正在处理，不要关闭此窗口。";
            progressDetailLabel.AutoSize = false;
            progressDetailLabel.Location = new Point(22, 36);
            progressDetailLabel.Size = new Size(438, 24);
            progressDetailLabel.Font = UiFont(9F, FontStyle.Regular);
            progressDetailLabel.ForeColor = Muted;
            progressPage.Controls.Add(progressDetailLabel);

            progressBar = new ProgressBar();
            progressBar.Location = new Point(22, 76);
            progressBar.Size = new Size(438, 20);
            progressBar.Minimum = 0;
            progressBar.Maximum = 100;
            progressBar.Style = ProgressBarStyle.Continuous;
            progressBar.Value = 0;
            progressPage.Controls.Add(progressBar);
        }

        private void BuildFinishPage()
        {
            finishHeadingLabel = new Label();
            finishHeadingLabel.Text = "补丁已成功安装到您的计算机。";
            finishHeadingLabel.AutoSize = false;
            finishHeadingLabel.Location = new Point(22, 0);
            finishHeadingLabel.Size = new Size(438, 30);
            finishHeadingLabel.Font = UiFont(12F, FontStyle.Bold);
            finishHeadingLabel.ForeColor = Success;
            finishPage.Controls.Add(finishHeadingLabel);

            finishBodyLabel = new Label();
            finishBodyLabel.AutoSize = false;
            finishBodyLabel.Location = new Point(22, 36);
            finishBodyLabel.Size = new Size(438, 210);
            finishBodyLabel.Font = UiFont(9.5F, FontStyle.Regular);
            finishBodyLabel.ForeColor = Muted;
            finishPage.Controls.Add(finishBodyLabel);
        }

        private void BuildErrorPage()
        {
            errorHeadingLabel = new Label();
            errorHeadingLabel.Text = "安装未能完成";
            errorHeadingLabel.AutoSize = false;
            errorHeadingLabel.Location = new Point(22, 0);
            errorHeadingLabel.Size = new Size(438, 30);
            errorHeadingLabel.Font = UiFont(12F, FontStyle.Bold);
            errorHeadingLabel.ForeColor = Danger;
            errorPage.Controls.Add(errorHeadingLabel);

            errorBodyLabel = new Label();
            errorBodyLabel.AutoSize = false;
            errorBodyLabel.Location = new Point(22, 36);
            errorBodyLabel.Size = new Size(438, 200);
            errorBodyLabel.Font = UiFont(9.5F, FontStyle.Regular);
            errorBodyLabel.ForeColor = Heading;
            errorPage.Controls.Add(errorBodyLabel);
        }

        private void PositionButtons()
        {
            if (buttonBar == null) return;
            int right = buttonBar.ClientSize.Width - 22;
            int y = Math.Max(0, (buttonBar.ClientSize.Height - 28) / 2);
            if (cancelButton.Visible)
            {
                cancelButton.Location = new Point(right - cancelButton.Width, y);
                right = cancelButton.Left - 8;
            }
            if (nextButton.Visible)
            {
                nextButton.Location = new Point(right - nextButton.Width, y);
                right = nextButton.Left - 8;
            }
            if (backButton.Visible)
            {
                backButton.Location = new Point(right - backButton.Width, y);
            }
        }

        private void ShowPage(WizardPage page)
        {
            currentPage = page;
            welcomePage.Visible = page == WizardPage.Welcome;
            progressPage.Visible = page == WizardPage.Progress;
            finishPage.Visible = page == WizardPage.Finish;
            errorPage.Visible = page == WizardPage.Error;
            Panel active = page == WizardPage.Welcome ? welcomePage : (page == WizardPage.Progress ? progressPage : (page == WizardPage.Finish ? finishPage : errorPage));
            active.BringToFront();
        }

        private void SetHeader(string title, string subtitle)
        {
            headerTitleLabel.Text = title;
            headerSubtitleLabel.Text = subtitle ?? "";
            headerSubtitleLabel.Visible = !string.IsNullOrEmpty(subtitle);
        }

        private void RefreshDetection()
        {
            detected = PatchEngine.DetectInstallation(null);
            canInstall = detected.Found && string.IsNullOrEmpty(detected.Error) && detected.Version == TargetVersion && detected.Build == TargetBuild;
            if (canInstall)
            {
                welcomeDetectedLabel.Text = "已检测到 VMware Workstation：" + detected.FileVersion;
                welcomeDetectedLabel.ForeColor = Success;
            }
            else if (detected.Found && !string.IsNullOrEmpty(detected.Version))
            {
                welcomeDetectedLabel.Text = "检测到 " + detected.FileVersion + "，此向导仅适用于 " + TargetVersion + " build-" + TargetBuild + "。";
                welcomeDetectedLabel.ForeColor = Danger;
            }
            else
            {
                welcomeDetectedLabel.Text = detected.Error ?? "未检测到 VMware Workstation。";
                welcomeDetectedLabel.ForeColor = Danger;
            }
        }

        private void ShowWelcome()
        {
            busy = false;
            UseWaitCursor = false;
            SetHeader("欢迎使用 VMware Workstation Pro 26H2\r\n简体中文补丁安装向导", "");
            ShowPage(WizardPage.Welcome);
            backButton.Visible = true;
            backButton.Enabled = false;
            nextButton.Visible = true;
            nextButton.Text = "下一步(&N) >";
            nextButton.Enabled = canInstall;
            cancelButton.Visible = true;
            cancelButton.Text = "取消";
            cancelButton.Enabled = true;
            PositionButtons();
        }

        private void ShowProgress(string action)
        {
            busy = true;
            UseWaitCursor = true;
            if (action == "dry-run")
            {
                SetHeader("正在检查", "正在验证安装环境与语言资源。");
                progressHeadlineLabel.Text = "正在准备检查…";
            }
            else
            {
                SetHeader("正在安装", "正在将简体中文语言支持安装到您的计算机。");
                progressHeadlineLabel.Text = "正在准备安装…";
            }
            progressBar.Value = 0;
            SetProgressButtons();
            ShowPage(WizardPage.Progress);
        }

        private void SetProgressButtons()
        {
            backButton.Visible = true;
            backButton.Enabled = false;
            nextButton.Visible = true;
            nextButton.Text = "下一步(&N) >";
            nextButton.Enabled = false;
            cancelButton.Visible = true;
            cancelButton.Text = "取消";
            cancelButton.Enabled = false;
            PositionButtons();
        }

        private void ShowFinish(bool wasDryRun, PatchOutcome outcome)
        {
            busy = false;
            UseWaitCursor = false;
            if (wasDryRun)
            {
                SetHeader("检查完成", "安装环境和资源校验通过，未写入任何文件。");
                finishHeadingLabel.Text = "检查通过，可以安装。";
                finishHeadingLabel.ForeColor = Success;
                finishBodyLabel.Text = "环境、基础资源与 26H2 合并目录均校验通过。\r\n\r\n单击“完成”退出安装向导。";
            }
            else
            {
                SetHeader("安装完成", "向导已完成 VMware Workstation 26H2 简体中文补丁的安装。");
                finishHeadingLabel.Text = "补丁已成功安装到您的计算机。";
                finishHeadingLabel.ForeColor = Success;
                finishBodyLabel.Text = "已新增简体中文语言支持。\r\n\r\n重新打开 VMware Workstation 后，即可看到简体中文界面。\r\n\r\n单击“完成”退出安装向导。";
            }
            progressBar.Value = 100;
            backButton.Visible = false;
            cancelButton.Visible = false;
            nextButton.Visible = true;
            nextButton.Text = "完成(&F)";
            nextButton.Enabled = true;
            PositionButtons();
            ShowPage(WizardPage.Finish);
        }

        private void ShowError(string message)
        {
            busy = false;
            UseWaitCursor = false;
            SetHeader("安装失败", "向导未能完成请求的操作。");
            errorHeadingLabel.Text = lastAction == "dry-run" ? "检查未能完成" : "安装未能完成";
            errorBodyLabel.Text = message;
            ShowPage(WizardPage.Error);
            backButton.Visible = false;
            nextButton.Visible = true;
            nextButton.Text = "重试(&R)";
            nextButton.Enabled = true;
            cancelButton.Visible = true;
            cancelButton.Text = "取消";
            cancelButton.Enabled = true;
            PositionButtons();
        }

        private void OnNext()
        {
            if (currentPage == WizardPage.Welcome)
            {
                StartInstall();
            }
            else if (currentPage == WizardPage.Finish)
            {
                Close();
            }
            else if (currentPage == WizardPage.Error && !busy)
            {
                if (lastAction == "dry-run") StartAction("dry-run");
                else StartInstall();
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            PositionButtons();
            if (!string.IsNullOrEmpty(autoAction))
            {
                string action = autoAction;
                autoAction = null;
                BeginInvoke(new Action(delegate
                {
                    if (action == "dry-run") StartAction("dry-run");
                    else StartInstall();
                }));
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && !handedOff)
            {
                e.Cancel = true;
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

        private void StartInstall()
        {
            if (busy || handedOff) return;
            RefreshDetection();
            if (!canInstall)
            {
                lastAction = "install";
                ShowError(welcomeDetectedLabel.Text);
                return;
            }
            if (!IsAdministrator())
            {
                RequestElevation();
                return;
            }
            StartAction("install");
        }

        private void RequestElevation()
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = Application.ExecutablePath;
                info.Arguments = "--auto install";
                info.UseShellExecute = true;
                info.Verb = "runas";
                Process.Start(info);
                handedOff = true;
                Close();
            }
            catch (Win32Exception ex)
            {
                lastAction = "install";
                if (ex.NativeErrorCode == 1223) ShowError("已取消管理员授权，未进行任何更改。\r\n\r\n安装需要管理员权限才能写入 VMware Workstation 的语言目录。");
                else ShowError("无法请求管理员权限：" + ex.Message);
            }
            catch (Exception ex)
            {
                lastAction = "install";
                ShowError("无法启动管理员窗口：" + ex.Message);
            }
        }

        private void StartAction(string action)
        {
            if (busy || handedOff) return;
            lastAction = action;
            if (action != "dry-run" && !IsAdministrator())
            {
                RequestElevation();
                return;
            }
            ShowProgress(action);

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
                    outcome = action == "dry-run" ? engine.DryRun() : engine.Install();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                PostCompletion(outcome, failure);
            });
            worker.IsBackground = true;
            worker.Name = "vmware-l10n-wizard";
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
                    progressHeadlineLabel.Text = progress.Message;
                    progressBar.Value = progress.Percent;
                }));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void PostCompletion(PatchOutcome outcome, Exception failure)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(delegate { Complete(outcome, failure); }));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        private void Complete(PatchOutcome outcome, Exception failure)
        {
            if (failure != null)
            {
                string message = failure is PatchException ? failure.Message : "向导遇到内部错误，未完成操作。诊断日志：" + PatchEngine.DefaultLogPath();
                ShowError(message);
                FinishAutomation(1);
                return;
            }
            ShowFinish(outcome.Action == "dry-run", outcome);
            FinishAutomation(0);
        }

        private void FinishAutomation(int exitCode)
        {
            if (!exitAfter) return;
            Environment.ExitCode = exitCode;
            BeginInvoke(new Action(delegate { Close(); }));
        }

        /// <summary>
        /// Purple Workstation-style brand rail modeled after the official setup
        /// wizard layout. It is a project illustration, not an official asset.
        /// </summary>
        private sealed class BrandSidebar : Control
        {
            public BrandSidebar()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Color.FromArgb(93, 63, 143);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                using (LinearGradientBrush background = new LinearGradientBrush(ClientRectangle, Color.FromArgb(112, 83, 164), Color.FromArgb(82, 57, 137), 90F))
                {
                    g.FillRectangle(background, ClientRectangle);
                }

                // Faint ornamental curves/outlines inspired by the setup wallpaper.
                using (Pen deco = new Pen(Color.FromArgb(42, 218, 209, 246), 1.4F))
                {
                    g.DrawBezier(deco, -18, Height - 122, 38, Height - 158, 94, Height - 128, 184, Height - 190);
                    g.DrawBezier(deco, -22, Height - 94, 47, Height - 131, 99, Height - 100, 184, Height - 162);
                    g.DrawLine(deco, -8, Height - 56, 112, Height - 176);
                    g.DrawLine(deco, 16, Height - 38, 134, Height - 156);
                }
                using (Pen decoFill = new Pen(Color.FromArgb(46, 54, 34, 102), 2F))
                {
                    g.DrawBezier(decoFill, 74, Height - 192, 106, Height - 190, 137, Height - 211, 166, Height - 240);
                }

                using (SolidBrush white = new SolidBrush(Color.White))
                using (SolidBrush softWhite = new SolidBrush(Color.FromArgb(230, 244, 241, 255)))
                using (Font brand = NamedFont("Segoe UI", 18F, FontStyle.Bold))
                using (Font byLine = NamedFont("Segoe UI", 6.5F, FontStyle.Regular))
                using (Font product = NamedFont("Segoe UI", 12.5F, FontStyle.Bold))
                using (Font zhTitle = NamedFont("Microsoft YaHei UI", 11F, FontStyle.Bold))
                using (Font zhBody = NamedFont("Microsoft YaHei UI", 9.5F, FontStyle.Regular))
                {
                    g.DrawString("vmware", brand, white, 12F, 14F);
                    g.DrawString("by Broadcom", byLine, white, 15F, 43F);
                    g.DrawString("WORKSTATION", product, white, 12F, 79F);
                    g.DrawString("PRO\u2122 26H2", product, white, 12F, 99F);

                    g.DrawString("简体中文补丁", zhTitle, white, 12F, Height - 76F);
                    g.DrawString("非官方", zhBody, softWhite, 13F, Height - 46F);
                }
            }
        }
    }
}
