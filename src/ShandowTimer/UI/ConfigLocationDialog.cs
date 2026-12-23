using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ShandowTimer.UI
{
    internal enum ConfigLocationChoice
    {
        Exit,
        AppData,
        ProgramDirectory
    }

    /// <summary>
    /// First-run only: let the user pick between per-user AppData and a portable
    /// settings.json beside the executable. Closing the window or pressing Esc exits.
    /// </summary>
    internal sealed class ConfigLocationDialog : Form
    {
        private Button _appDataButton;
        private Button _programButton;
        private Button _exitButton;
        private Bitmap _headerIcon;
        private Icon _windowIcon;

        public ConfigLocationDialog(string appDataDirectory, string programDirectory)
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = UiTheme.Font(9.5f);
            ClientSize = new Size(700, 520);
            Text = "ShandowTimer · 首次启动";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = true;
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Ink;
            DoubleBuffered = true;

            try
            {
                _windowIcon = AppIcon.CreateIcon(32);
                Icon = _windowIcon;
            }
            catch
            {
                _windowIcon = null;
            }

            BuildLayout(
                Path.Combine(appDataDirectory, "settings.json"),
                Path.Combine(programDirectory, "settings.json"));
        }

        public ConfigLocationChoice Choice { get; private set; }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.EnableDarkTitleBar(this);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_headerIcon != null) _headerIcon.Dispose();
            if (_windowIcon != null) _windowIcon.Dispose();
            base.OnFormClosed(e);
        }

        private void BuildLayout(string appDataConfigPath, string programConfigPath)
        {
            var header = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Header, Margin = new Padding(0) };
            _headerIcon = AppIcon.CreateBitmap(50);
            header.Controls.Add(new PictureBox
            {
                Image = _headerIcon,
                SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(24, 18),
                Size = new Size(50, 50),
                BackColor = UiTheme.Header
            });
            header.Controls.Add(new Label
            {
                Text = "选择配置文件保存位置",
                Font = UiTheme.Font(16f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = UiTheme.Header,
                AutoSize = true,
                Location = new Point(88, 16),
                UseMnemonic = false
            });
            header.Controls.Add(new Label
            {
                Text = "ShandowTimer · 影子计时器首次启动，只需选择一次",
                Font = UiTheme.Font(9.2f),
                ForeColor = Color.FromArgb(160, 181, 205),
                BackColor = UiTheme.Header,
                AutoSize = true,
                Location = new Point(90, 51),
                UseMnemonic = false
            });

            var body = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(0) };
            var intro = new Label
            {
                Text = "没有找到现有配置文件。请选择以后保存时长、颜色、快捷键、投影设置和结束提示的位置：",
                AutoSize = false,
                Size = new Size(650, 24),
                Location = new Point(24, 18),
                Font = UiTheme.Font(9.5f),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                UseMnemonic = false
            };
            body.Controls.Add(intro);

            body.Controls.Add(UiTheme.Label("推荐 · 跟随当前 Windows 用户保存", 9.5f, UiTheme.AccentDark, FontStyle.Bold));
            body.Controls[body.Controls.Count - 1].Location = new Point(24, 56);

            _appDataButton = UiTheme.Button("使用 AppData（推荐）", true);
            _appDataButton.Size = new Size(300, 40);
            _appDataButton.Location = new Point(24, 80);
            _appDataButton.Click += delegate { Choose(ConfigLocationChoice.AppData); };
            body.Controls.Add(_appDataButton);

            body.Controls.Add(CreatePathLabel("文件位置：" + appDataConfigPath, 128));
            body.Controls.Add(CreateDescription("每个 Windows 用户各自保存；程序目录保持干净，升级或移动程序不会丢失配置。", 152, 24));

            var rule = new Panel { Location = new Point(24, 188), Size = new Size(650, 1), BackColor = UiTheme.Line };
            body.Controls.Add(rule);

            body.Controls.Add(UiTheme.Label("便携 · 配置跟着程序文件夹走", 9.5f, UiTheme.InkSoft, FontStyle.Bold));
            body.Controls[body.Controls.Count - 1].Location = new Point(24, 204);

            _programButton = UiTheme.Button("保存在程序所在目录（便携）", false);
            _programButton.Size = new Size(300, 40);
            _programButton.Location = new Point(24, 228);
            _programButton.Click += delegate { Choose(ConfigLocationChoice.ProgramDirectory); };
            body.Controls.Add(_programButton);

            body.Controls.Add(CreatePathLabel("文件位置：" + programConfigPath, 276));
            body.Controls.Add(CreateDescription("需要程序目录可写（不要放在 Program Files 等只读位置）；拷贝整个程序文件夹即可带走配置。", 300, 36));

            var footer = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Canvas, Margin = new Padding(0) };
            footer.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (var pen = new Pen(UiTheme.Line)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            var hint = UiTheme.Label("选择后会立即保存一份默认配置，随后打开设置窗口；之后启动会自动沿用，不再询问。", 8.8f, UiTheme.Muted);
            hint.Location = new Point(24, 23);
            _exitButton = UiTheme.Button("退出");
            _exitButton.Size = new Size(88, 36);
            _exitButton.Location = new Point(588, 14);
            _exitButton.Click += delegate { Choose(ConfigLocationChoice.Exit); };
            footer.Resize += delegate
            {
                _exitButton.Location = new Point(footer.ClientSize.Width - 24 - _exitButton.Width, 14);
            };
            footer.Controls.Add(hint);
            footer.Controls.Add(_exitButton);
            CancelButton = _exitButton;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 86f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64f));
            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(body, 0, 1);
            layout.Controls.Add(footer, 0, 2);
            Controls.Add(layout);
        }

        private static Label CreatePathLabel(string text, int y)
        {
            return new Label
            {
                Text = text,
                AutoSize = false,
                AutoEllipsis = true,
                Size = new Size(650, 22),
                Location = new Point(24, y),
                Font = UiTheme.Font(8.8f, FontStyle.Bold),
                ForeColor = UiTheme.InkSoft,
                BackColor = Color.White,
                UseMnemonic = false
            };
        }

        private static Label CreateDescription(string text, int y, int height)
        {
            return new Label
            {
                Text = text,
                AutoSize = false,
                Size = new Size(650, height),
                Location = new Point(24, y),
                Font = UiTheme.Font(8.7f),
                ForeColor = UiTheme.Muted,
                BackColor = Color.White,
                UseMnemonic = false
            };
        }

        private void Choose(ConfigLocationChoice choice)
        {
            Choice = choice;
            DialogResult = choice == ConfigLocationChoice.Exit ? DialogResult.Cancel : DialogResult.OK;
            Close();
        }
    }
}
