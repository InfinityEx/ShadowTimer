using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using ShadowTimer.Core;

namespace ShadowTimer.UI
{
    public sealed class SettingsForm : Form
    {
        private const int ContentX = 24;

        private AppSettings _original;
        private readonly Func<AppSettings, List<string>> _onApply;
        private readonly Func<string> _statusProvider;
        private readonly Func<string> _presentationStatusProvider;
        private readonly int[] _presetSeconds = { 300, 600, 900, 1500 };
        private readonly List<Button> _presetButtons = new List<Button>();
        private readonly List<HotkeyRow> _hotkeyRows = new List<HotkeyRow>();

        private TabControl _tabs;
        private FlexibleNumericUpDown _minutes;
        private FlexibleNumericUpDown _seconds;
        private FlexibleNumericUpDown _fontSize;
        private FlexibleNumericUpDown _outlineThickness;
        private TrackBar _opacity;
        private Label _opacityLabel;
        private TrackBar _backgroundOpacity;
        private Label _backgroundOpacityLabel;
        private Label _durationSummary;
        private Label _projectionStatus;
        private Label _presentationStatus;
        private Button _backgroundButton;
        private Button _textColorButton;
        private Button _outlineColorButton;
        private CheckBox _topMostCheck;
        private CheckBox _autoMirrorCheck;
        private CheckBox _autoStartPresentationCheck;
        private CheckBox _startWithWindowsCheck;
        private Button _saveButton;
        private Button _cancelButton;
        private Button _applyButton;
        private Label _footerHint;
        private Button _resetDefaultsButton;
        private Button _resetHotkeysButton;
        private TimerPreview _preview;
        private TimerPreview _finishPreview;
        private CheckBox _finishEnabledCheck;
        private TextBox _finishMessageTextBox;
        private RadioButton _finishTimedRadio;
        private RadioButton _finishPersistentRadio;
        private FlexibleNumericUpDown _finishMinutes;
        private FlexibleNumericUpDown _finishSeconds;
        private FlexibleNumericUpDown _finishFontSize;
        private FlexibleNumericUpDown _finishOutlineThickness;
        private readonly List<FlexibleNumericUpDown> _numericInputs = new List<FlexibleNumericUpDown>();
        private Button _finishTextColorButton;
        private Button _finishOutlineColorButton;
        private System.Windows.Forms.Timer _statusTimer;
        private Bitmap _headerIcon;
        private Icon _windowIcon;

        private Color _backgroundColor;
        private Color _textColor;
        private Color _outlineColor;
        private Color _finishTextColor;
        private Color _finishOutlineColor;
        private bool _loading;
        private bool _dirty;
        private bool _saved;
        private bool _suppressClosePrompt;

        public SettingsForm(
            AppSettings initial,
            Func<AppSettings, List<string>> onApply,
            Func<string> statusProvider,
            Func<string> presentationStatusProvider = null)
        {
            _original = (initial ?? new AppSettings()).Normalize().Clone();
            _onApply = onApply;
            _statusProvider = statusProvider;
            _presentationStatusProvider = presentationStatusProvider;

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = UiTheme.Font(9.5f);
            ClientSize = new Size(760, 652);
            Text = "ShadowTimer · 设置";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = true;
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Ink;
            KeyPreview = true;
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

            BuildLayout();
            LoadFromSettings(_original);

            _statusTimer = new System.Windows.Forms.Timer { Interval = 600 };
            _statusTimer.Tick += delegate { RefreshProjectionStatus(); };
            _statusTimer.Start();
            RefreshProjectionStatus();
        }

        public void SyncDurationFromExternal(int seconds)
        {
            _loading = true;
            _minutes.Value = Math.Min(_minutes.Maximum, Math.Max(0, seconds / 60));
            _seconds.Value = Math.Min(_seconds.Maximum, Math.Max(0, seconds % 60));
            _loading = false;
            UpdateSummaryAndPreview();
        }

        public void SuppressClosePromptAndClose()
        {
            _suppressClosePrompt = true;
            Close();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UiTheme.EnableDarkTitleBar(this);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_suppressClosePrompt && !_saved && _dirty && e.CloseReason == CloseReason.UserClosing)
            {
                var answer = MessageBox.Show(
                    this,
                    "还有未保存的修改，确定放弃吗？",
                    "ShadowTimer",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }

            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_statusTimer != null)
            {
                _statusTimer.Stop();
                _statusTimer.Dispose();
            }
            if (_headerIcon != null) _headerIcon.Dispose();
            if (_windowIcon != null) _windowIcon.Dispose();
            base.OnFormClosed(e);
        }

        private void BuildLayout()
        {
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 92,
                BackColor = UiTheme.Header
            };
            _headerIcon = AppIcon.CreateBitmap(52);
            var iconBox = new PictureBox
            {
                Image = _headerIcon,
                SizeMode = PictureBoxSizeMode.Zoom,
                Location = new Point(24, 20),
                Size = new Size(52, 52),
                BackColor = UiTheme.Header
            };
            var title = new Label
            {
                Text = "ShadowTimer",
                Font = UiTheme.Font(18f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = UiTheme.Header,
                AutoSize = true,
                Location = new Point(90, 19),
                UseMnemonic = false
            };
            var subtitle = new Label
            {
                Text = "影子计时器 · 演示、汇报与课堂的桌面倒计时",
                Font = UiTheme.Font(9.5f),
                ForeColor = Color.FromArgb(160, 181, 205),
                BackColor = UiTheme.Header,
                AutoSize = true,
                Location = new Point(92, 55),
                UseMnemonic = false
            };
            header.Controls.Add(iconBox);
            header.Controls.Add(title);
            header.Controls.Add(subtitle);

            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 64,
                BackColor = UiTheme.Canvas
            };
            footer.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (var pen = new Pen(UiTheme.Line))
                {
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
                }
            };
            _footerHint = UiTheme.Label("修改会在点击“确定”或“应用设置”后立即生效", 9f, UiTheme.Muted);
            _footerHint.Location = new Point(24, 23);
            _cancelButton = UiTheme.Button("取消");
            _cancelButton.Size = new Size(88, 38);
            _cancelButton.Location = new Point(524, 13);
            _cancelButton.Click += delegate { Close(); };
            _saveButton = UiTheme.Button("确定", true);
            _saveButton.Size = new Size(100, 38);
            _saveButton.Location = new Point(412, 13);
            _saveButton.Click += delegate { ApplySettings(true); };
            _applyButton = UiTheme.Button("应用设置");
            _applyButton.Size = new Size(112, 38);
            _applyButton.Location = new Point(624, 13);
            _applyButton.Click += delegate { ApplySettings(false); };
            footer.Resize += delegate
            {
                // Position explicitly instead of anchoring: the footer is still 200px wide
                // when created, so its final width is only known once TableLayoutPanel
                // gives it the row rectangle.
                _applyButton.Location = new Point(footer.ClientSize.Width - 24 - _applyButton.Width, 13);
                _cancelButton.Location = new Point(_applyButton.Left - 12 - _cancelButton.Width, 13);
                _saveButton.Location = new Point(_cancelButton.Left - 12 - _saveButton.Width, 13);
            };
            footer.Controls.Add(_footerHint);
            footer.Controls.Add(_cancelButton);
            footer.Controls.Add(_saveButton);
            footer.Controls.Add(_applyButton);
            CancelButton = _cancelButton;

            var tabHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(233, 239, 247),
                Padding = new Padding(20, 12, 20, 8)
            };
            _tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Font = UiTheme.Font(10f, FontStyle.Bold),
                DrawMode = TabDrawMode.OwnerDrawFixed,
                SizeMode = TabSizeMode.Fixed,
                ItemSize = new Size(136, 40),
                Padding = new Point(0, 0),
                ShowToolTips = false
            };
            _tabs.DrawItem += DrawTab;

            var appearancePage = CreatePage("计时与外观");
            var finishPage = CreatePage("结束提示");
            var hotkeyPage = CreatePage("快捷键");
            var projectionPage = CreatePage("投影与自动化");
            var aboutPage = CreatePage("关于");
            _tabs.TabPages.Add(appearancePage);
            _tabs.TabPages.Add(finishPage);
            _tabs.TabPages.Add(hotkeyPage);
            _tabs.TabPages.Add(projectionPage);
            _tabs.TabPages.Add(aboutPage);

            BuildAppearancePage(appearancePage);
            BuildFinishPage(finishPage);
            BuildHotkeyPage(hotkeyPage);
            BuildProjectionPage(projectionPage);
            BuildAboutPage(aboutPage);

            tabHost.Controls.Add(_tabs);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 92f));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64f));
            header.Dock = DockStyle.Fill;
            footer.Dock = DockStyle.Fill;
            tabHost.Dock = DockStyle.Fill;
            tabHost.Margin = new Padding(0);
            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(tabHost, 0, 1);
            layout.Controls.Add(footer, 0, 2);
            Controls.Add(layout);
        }

        private TabPage CreatePage(string text)
        {
            var page = new TabPage(text)
            {
                BackColor = Color.White,
                ForeColor = UiTheme.Ink,
                UseVisualStyleBackColor = false,
                AutoScroll = true
            };
            return page;
        }

        private void DrawTab(object sender, DrawItemEventArgs e)
        {
            var selected = e.Index == _tabs.SelectedIndex;
            var bounds = e.Bounds;
            using (var background = new SolidBrush(selected ? Color.White : Color.FromArgb(229, 236, 246)))
            {
                e.Graphics.FillRectangle(background, bounds);
            }
            if (selected)
            {
                using (var accent = new SolidBrush(UiTheme.Accent))
                {
                    e.Graphics.FillRectangle(accent, bounds.Left + 24, bounds.Bottom - 4, bounds.Width - 48, 3);
                }
            }

            TextRenderer.DrawText(
                e.Graphics,
                _tabs.TabPages[e.Index].Text,
                _tabs.Font,
                new Rectangle(bounds.Left, bounds.Top - 1, bounds.Width, bounds.Height - 3),
                selected ? UiTheme.AccentDark : UiTheme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        private void BuildAppearancePage(TabPage page)
        {
            var titleDuration = UiTheme.Label("倒计时时长", 11f, UiTheme.Ink, FontStyle.Bold);
            titleDuration.Location = new Point(ContentX, 12);
            page.Controls.Add(titleDuration);

            var presetLabels = new[] { "5 分钟", "10 分钟", "15 分钟", "25 分钟" };
            for (var i = 0; i < _presetSeconds.Length; i++)
            {
                var seconds = _presetSeconds[i];
                var button = UiTheme.Button(presetLabels[i]);
                button.Font = UiTheme.Font(9.5f, FontStyle.Bold);
                button.Size = new Size(78, 32);
                button.Location = new Point(ContentX + i * 86, 36);
                button.Tag = seconds;
                button.Click += delegate(object sender, EventArgs e) { ApplyQuickDuration((int)((Button)sender).Tag); };
                page.Controls.Add(button);
                _presetButtons.Add(button);
            }

            var customLabel = UiTheme.Label("自定义", 9.2f, UiTheme.InkSoft, FontStyle.Bold);
            customLabel.Location = new Point(ContentX + 354, 42);
            page.Controls.Add(customLabel);

            _minutes = CreateNumeric(0, 1439, 0, 0);
            _minutes.Location = new Point(ContentX + 410, 36);
            _minutes.Size = new Size(58, 28);
            _minutes.ValueChanged += OnAppearanceValueChanged;
            page.Controls.Add(_minutes);
            var minuteUnit = UiTheme.Label("分", 9.2f, UiTheme.InkSoft);
            minuteUnit.Location = new Point(ContentX + 472, 42);
            page.Controls.Add(minuteUnit);

            _seconds = CreateNumeric(0, 59, 0, 0);
            _seconds.Location = new Point(ContentX + 500, 36);
            _seconds.Size = new Size(58, 28);
            _seconds.ValueChanged += OnAppearanceValueChanged;
            page.Controls.Add(_seconds);
            var secondUnit = UiTheme.Label("秒", 9.2f, UiTheme.InkSoft);
            secondUnit.Location = new Point(ContentX + 562, 42);
            page.Controls.Add(secondUnit);

            _durationSummary = UiTheme.Label("", 8.7f, UiTheme.Muted);
            _durationSummary.Location = new Point(ContentX, 75);
            page.Controls.Add(_durationSummary);

            page.Controls.Add(CreateRule(ContentX, 101, 650));

            var titleLook = UiTheme.Label("颜色与字体", 11f, UiTheme.Ink, FontStyle.Bold);
            titleLook.Location = new Point(ContentX, 113);
            page.Controls.Add(titleLook);

            page.Controls.Add(CreateFieldLabel("背景颜色", ContentX, 136));
            page.Controls.Add(CreateFieldLabel("时间文字颜色", ContentX + 210, 136));
            page.Controls.Add(CreateFieldLabel("描边颜色", ContentX + 420, 136));

            _backgroundButton = CreateColorButton();
            _backgroundButton.Location = new Point(ContentX, 157);
            _backgroundButton.Click += delegate { PickColor(ref _backgroundColor); };
            page.Controls.Add(_backgroundButton);
            _textColorButton = CreateColorButton();
            _textColorButton.Location = new Point(ContentX + 210, 157);
            _textColorButton.Click += delegate { PickColor(ref _textColor); };
            page.Controls.Add(_textColorButton);
            _outlineColorButton = CreateColorButton();
            _outlineColorButton.Location = new Point(ContentX + 420, 157);
            _outlineColorButton.Click += delegate { PickColor(ref _outlineColor); };
            page.Controls.Add(_outlineColorButton);

            page.Controls.Add(CreateFieldLabel("字号（像素）", ContentX, 205));
            page.Controls.Add(CreateFieldLabel("描边粗细", ContentX + 130, 205));
            page.Controls.Add(CreateFieldLabel("整体不透明度", ContentX + 260, 205));
            page.Controls.Add(CreateFieldLabel("背景不透明度", ContentX + 445, 205));

            _fontSize = CreateNumeric(36, 220, 120, 0, delegate { return _original.FontSize; });
            _fontSize.Location = new Point(ContentX, 226);
            _fontSize.Size = new Size(78, 28);
            _fontSize.ValueChanged += OnAppearanceValueChanged;
            page.Controls.Add(_fontSize);
            var fontUnit = UiTheme.Label("px", 9f, UiTheme.Muted);
            fontUnit.Location = new Point(ContentX + 84, 232);
            page.Controls.Add(fontUnit);

            _outlineThickness = CreateNumeric(0, 8, 2, 1, delegate { return (decimal)_original.OutlineThickness; });
            _outlineThickness.DecimalPlaces = 1;
            _outlineThickness.Increment = 0.5m;
            _outlineThickness.Location = new Point(ContentX + 130, 226);
            _outlineThickness.Size = new Size(72, 28);
            _outlineThickness.ValueChanged += OnAppearanceValueChanged;
            page.Controls.Add(_outlineThickness);
            var outlineUnit = UiTheme.Label("px", 9f, UiTheme.Muted);
            outlineUnit.Location = new Point(ContentX + 208, 232);
            page.Controls.Add(outlineUnit);

            _opacity = new TrackBar
            {
                Minimum = 30,
                Maximum = 100,
                Value = 100,
                SmallChange = 5,
                LargeChange = 10,
                TickStyle = TickStyle.None,
                AutoSize = false,
                BackColor = Color.White,
                Location = new Point(ContentX + 260, 223),
                Size = new Size(118, 30)
            };
            _opacity.ValueChanged += OnAppearanceValueChanged;
            page.Controls.Add(_opacity);
            _opacityLabel = UiTheme.Label("100%", 9.2f, UiTheme.InkSoft, FontStyle.Bold);
            _opacityLabel.Location = new Point(ContentX + 384, 231);
            page.Controls.Add(_opacityLabel);

            _backgroundOpacity = new TrackBar
            {
                Minimum = 0,
                Maximum = 100,
                Value = 100,
                SmallChange = 5,
                LargeChange = 10,
                TickStyle = TickStyle.None,
                AutoSize = false,
                BackColor = Color.White,
                Location = new Point(ContentX + 445, 223),
                Size = new Size(118, 30)
            };
            _backgroundOpacity.ValueChanged += OnAppearanceValueChanged;
            page.Controls.Add(_backgroundOpacity);
            _backgroundOpacityLabel = UiTheme.Label("100%", 9.2f, UiTheme.InkSoft, FontStyle.Bold);
            _backgroundOpacityLabel.Location = new Point(ContentX + 568, 231);
            page.Controls.Add(_backgroundOpacityLabel);

            _topMostCheck = new CheckBox
            {
                Text = "始终置顶显示（演示时推荐开启）",
                AutoSize = true,
                Font = UiTheme.Font(9.5f),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                Location = new Point(ContentX - 3, 270),
                UseVisualStyleBackColor = false
            };
            _topMostCheck.CheckedChanged += delegate { MarkDirty(); };
            page.Controls.Add(_topMostCheck);

            page.Controls.Add(CreateRule(ContentX, 304, 650));

            _preview = new TimerPreview
            {
                Location = new Point(ContentX, 318),
                Size = new Size(250, 82),
                BackColor = Color.White
            };
            page.Controls.Add(_preview);

            var help = new Label
            {
                Text = "左键拖动计时器，双击打开设置，右键打开菜单。\r\n默认 Ctrl+F1 开始/暂停、Ctrl+F2 重置、Ctrl+F3 隐藏、Ctrl+F4 +1 分钟；可在“快捷键”页修改。\r\n背景不透明度 0% 时仅显示时间文字；透明处点击穿透，需要拖动时请按住文字。",
                AutoSize = false,
                Size = new Size(388, 86),
                Location = new Point(ContentX + 270, 316),
                Font = UiTheme.Font(8.5f),
                ForeColor = UiTheme.Muted,
                BackColor = Color.White,
                UseMnemonic = false
            };
            page.Controls.Add(help);
        }

        private void BuildFinishPage(TabPage page)
        {
            var title = UiTheme.Label("倒计时结束后提示信息", 11f, UiTheme.Ink, FontStyle.Bold);
            title.Location = new Point(ContentX, 12);
            page.Controls.Add(title);

            _finishEnabledCheck = new CheckBox
            {
                Text = "倒计时归零后，用提示信息替代计时数字",
                AutoSize = true,
                Font = UiTheme.Font(9.5f, FontStyle.Bold),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                Location = new Point(ContentX - 3, 36),
                UseVisualStyleBackColor = false
            };
            _finishEnabledCheck.CheckedChanged += OnFinishModeChanged;
            page.Controls.Add(_finishEnabledCheck);

            var textLabel = CreateFieldLabel("提示文字", ContentX, 64);
            page.Controls.Add(textLabel);
            _finishMessageTextBox = new TextBox
            {
                Multiline = true,
                AcceptsReturn = true,
                ScrollBars = ScrollBars.Vertical,
                MaxLength = 120,
                Font = UiTheme.Font(10f),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(ContentX, 84),
                Size = new Size(400, 58)
            };
            _finishMessageTextBox.TextChanged += OnFinishTextChanged;
            page.Controls.Add(_finishMessageTextBox);

            var textHint = new Label
            {
                Text = "支持换行，最多 120 个字符。\r\n结束提示会按 560 像素宽度自动换行；超过一行时窗口自动加高。\r\n提示音已关闭，到点后只会显示这里的文字。",
                AutoSize = false,
                Size = new Size(242, 58),
                Location = new Point(ContentX + 412, 86),
                Font = UiTheme.Font(8.4f),
                ForeColor = UiTheme.Muted,
                BackColor = Color.White,
                UseMnemonic = false
            };
            page.Controls.Add(textHint);

            var durationLabel = UiTheme.Label("显示时长", 9.5f, UiTheme.Ink, FontStyle.Bold);
            durationLabel.Location = new Point(ContentX, 152);
            page.Controls.Add(durationLabel);

            _finishTimedRadio = new RadioButton
            {
                Text = "显示一段时间",
                AutoSize = true,
                Checked = true,
                Font = UiTheme.Font(9.5f),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                Location = new Point(ContentX - 3, 174),
                UseVisualStyleBackColor = false
            };
            _finishTimedRadio.CheckedChanged += OnFinishModeChanged;
            page.Controls.Add(_finishTimedRadio);

            _finishMinutes = CreateNumeric(0, 1439, 0, 0);
            _finishMinutes.Location = new Point(ContentX + 134, 171);
            _finishMinutes.Size = new Size(58, 28);
            _finishMinutes.ValueChanged += OnFinishStyleChanged;
            page.Controls.Add(_finishMinutes);
            var finishMinuteUnit = UiTheme.Label("分", 9.2f, UiTheme.InkSoft);
            finishMinuteUnit.Location = new Point(ContentX + 197, 177);
            page.Controls.Add(finishMinuteUnit);

            _finishSeconds = CreateNumeric(0, 59, 10, 0);
            _finishSeconds.Location = new Point(ContentX + 218, 171);
            _finishSeconds.Size = new Size(58, 28);
            _finishSeconds.ValueChanged += OnFinishStyleChanged;
            page.Controls.Add(_finishSeconds);
            var finishSecondUnit = UiTheme.Label("秒", 9.2f, UiTheme.InkSoft);
            finishSecondUnit.Location = new Point(ContentX + 281, 177);
            page.Controls.Add(finishSecondUnit);

            _finishPersistentRadio = new RadioButton
            {
                Text = "始终显示，直到重新计时（重新开始、重置或更改时长）",
                AutoSize = true,
                Font = UiTheme.Font(9.5f),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                Location = new Point(ContentX - 3, 205),
                UseVisualStyleBackColor = false
            };
            _finishPersistentRadio.CheckedChanged += OnFinishModeChanged;
            page.Controls.Add(_finishPersistentRadio);

            page.Controls.Add(CreateRule(ContentX, 240, 650));
            var styleTitle = UiTheme.Label("提示文字样式（独立于倒计时数字）", 10f, UiTheme.Ink, FontStyle.Bold);
            styleTitle.Location = new Point(ContentX, 252);
            page.Controls.Add(styleTitle);

            page.Controls.Add(CreateFieldLabel("文字颜色", ContentX, 276));
            page.Controls.Add(CreateFieldLabel("描边颜色", ContentX + 165, 276));
            page.Controls.Add(CreateFieldLabel("字号", ContentX + 330, 276));
            page.Controls.Add(CreateFieldLabel("描边粗细", ContentX + 495, 276));

            _finishTextColorButton = CreateColorButton();
            _finishTextColorButton.Size = new Size(150, 34);
            _finishTextColorButton.Location = new Point(ContentX, 296);
            _finishTextColorButton.Click += delegate { PickColor(ref _finishTextColor); };
            page.Controls.Add(_finishTextColorButton);

            _finishOutlineColorButton = CreateColorButton();
            _finishOutlineColorButton.Size = new Size(150, 34);
            _finishOutlineColorButton.Location = new Point(ContentX + 165, 296);
            _finishOutlineColorButton.Click += delegate { PickColor(ref _finishOutlineColor); };
            page.Controls.Add(_finishOutlineColorButton);

            _finishFontSize = CreateNumeric(24, 220, 84, 0, delegate { return _original.FinishMessageFontSize; });
            _finishFontSize.Location = new Point(ContentX + 330, 299);
            _finishFontSize.Size = new Size(76, 28);
            _finishFontSize.ValueChanged += OnFinishStyleChanged;
            page.Controls.Add(_finishFontSize);
            var finishFontUnit = UiTheme.Label("px", 9f, UiTheme.Muted);
            finishFontUnit.Location = new Point(ContentX + 412, 305);
            page.Controls.Add(finishFontUnit);

            _finishOutlineThickness = CreateNumeric(0, 8, 2, 1, delegate { return (decimal)_original.FinishMessageOutlineThickness; });
            _finishOutlineThickness.DecimalPlaces = 1;
            _finishOutlineThickness.Increment = 0.5m;
            _finishOutlineThickness.Location = new Point(ContentX + 495, 299);
            _finishOutlineThickness.Size = new Size(72, 28);
            _finishOutlineThickness.ValueChanged += OnFinishStyleChanged;
            page.Controls.Add(_finishOutlineThickness);
            var finishOutlineUnit = UiTheme.Label("px", 9f, UiTheme.Muted);
            finishOutlineUnit.Location = new Point(ContentX + 573, 305);
            page.Controls.Add(finishOutlineUnit);

            _finishPreview = new TimerPreview
            {
                Location = new Point(ContentX, 342),
                Size = new Size(250, 78),
                BackColor = Color.White
            };
            page.Controls.Add(_finishPreview);

            var styleNote = new Label
            {
                Text = "预览中的棋盘格代表透明区域；实际显示时透明处不会拦截鼠标。\r\n背景颜色、背景不透明度和整体不透明度沿用“计时与外观”页的设置。\r\n提示文字使用上方独立的颜色、字号和描边样式。",
                AutoSize = false,
                Size = new Size(388, 76),
                Location = new Point(ContentX + 270, 342),
                Font = UiTheme.Font(8.5f),
                ForeColor = UiTheme.Muted,
                BackColor = Color.White,
                UseMnemonic = false
            };
            page.Controls.Add(styleNote);
        }

        private void BuildHotkeyPage(TabPage page)
        {
            var intro = new Label
            {
                Text = "全局快捷键在任何程序中都会生效。F1–F12 可以单独使用；字母、数字和其他按键需要搭配 Ctrl、Alt、Shift 或 Win。\r\n系统保留组合（如 Alt+F4）不可用。",
                AutoSize = false,
                Size = new Size(650, 46),
                Location = new Point(ContentX, 16),
                Font = UiTheme.Font(9.2f),
                ForeColor = UiTheme.InkSoft,
                BackColor = Color.White,
                UseMnemonic = false
            };
            page.Controls.Add(intro);

            var colAction = UiTheme.Label("功能", 8.8f, UiTheme.Muted, FontStyle.Bold);
            colAction.Location = new Point(ContentX, 74);
            page.Controls.Add(colAction);
            var colMods = UiTheme.Label("修饰键（可多选）", 8.8f, UiTheme.Muted, FontStyle.Bold);
            colMods.Location = new Point(ContentX + 178, 74);
            page.Controls.Add(colMods);
            var colKey = UiTheme.Label("按键", 8.8f, UiTheme.Muted, FontStyle.Bold);
            colKey.Location = new Point(ContentX + 444, 74);
            page.Controls.Add(colKey);

            var actions = HotkeyCatalog.Actions;
            for (var i = 0; i < actions.Length; i++)
            {
                var action = actions[i];
                var row = new HotkeyRow(action, HotkeyCatalog.ActionLabel(action));
                row.Location = new Point(ContentX, 98 + i * 50);
                row.Changed += MarkDirty;
                _hotkeyRows.Add(row);
                page.Controls.Add(row);
            }

            _resetHotkeysButton = UiTheme.Button("恢复默认快捷键");
            _resetHotkeysButton.Size = new Size(166, 34);
            _resetHotkeysButton.Location = new Point(ContentX, 316);
            _resetHotkeysButton.Click += delegate
            {
                _loading = true;
                foreach (var row in _hotkeyRows) row.SetHotkey(HotkeyCatalog.Default(row.Action));
                _loading = false;
                MarkDirty();
            };
            page.Controls.Add(_resetHotkeysButton);
            var hint = UiTheme.Label("保存后立即重新注册；若某个组合被其他程序占用，会给出提示。", 8.8f, UiTheme.Muted);
            hint.Location = new Point(ContentX + 182, 326);
            page.Controls.Add(hint);

            var notePanel = new Panel
            {
                Location = new Point(ContentX, 368),
                Size = new Size(650, 38),
                BackColor = Color.FromArgb(255, 249, 235)
            };
            var note = UiTheme.Label("提示：设置快捷键后，按对应的组合键即可在任何窗口里控制倒计时，无需先点回计时器。", 8.8f, UiTheme.Warn);
            note.Location = new Point(12, 10);
            notePanel.Controls.Add(note);
            page.Controls.Add(notePanel);
        }

        private void BuildProjectionPage(TabPage page)
        {
            var title = UiTheme.Label("扩展屏幕自动同步（实验性功能）", 11f, UiTheme.Ink, FontStyle.Bold);
            title.Location = new Point(ContentX, 10);
            page.Controls.Add(title);

            _autoMirrorCheck = new CheckBox
            {
                Text = "扩展到其他屏幕时，自动在其余屏幕显示同样式的计时器",
                AutoSize = true,
                Font = UiTheme.Font(9.5f, FontStyle.Bold),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                Location = new Point(ContentX - 3, 32),
                UseVisualStyleBackColor = false
            };
            _autoMirrorCheck.CheckedChanged += delegate { MarkDirty(); };
            page.Controls.Add(_autoMirrorCheck);

            var explanation = new Label
            {
                Text = "扩展模式：其余每个活动屏幕显示同样式的只读计时器，点击穿透。\r\n复制 / 单屏模式：自动销毁副屏计时器，主计时器保持原位；约 1 秒内更新。",
                AutoSize = false,
                Size = new Size(650, 36),
                Location = new Point(ContentX, 56),
                Font = UiTheme.Font(8.8f),
                ForeColor = UiTheme.InkSoft,
                BackColor = Color.White,
                UseMnemonic = false
            };
            page.Controls.Add(explanation);

            var statusPanel = new Panel
            {
                Location = new Point(ContentX, 96),
                Size = new Size(650, 32),
                BackColor = Color.FromArgb(229, 248, 245)
            };
            var dot = new Panel
            {
                Location = new Point(14, 11),
                Size = new Size(10, 10),
                BackColor = UiTheme.Accent
            };
            statusPanel.Controls.Add(dot);
            _projectionStatus = UiTheme.Label("", 9.2f, UiTheme.AccentDark, FontStyle.Bold);
            _projectionStatus.Location = new Point(34, 7);
            statusPanel.Controls.Add(_projectionStatus);
            page.Controls.Add(statusPanel);

            var placementNote = new Label
            {
                Text = "位置说明：副屏与主计时器在各自屏幕工作区采用同一左、上偏移；屏幕较小时自动夹紧到可见区域。",
                AutoSize = false,
                Size = new Size(650, 22),
                Location = new Point(ContentX, 134),
                Font = UiTheme.Font(8.5f),
                ForeColor = UiTheme.Muted,
                BackColor = Color.White,
                UseMnemonic = false
            };
            page.Controls.Add(placementNote);

            page.Controls.Add(CreateRule(ContentX, 162, 650));

            var presentationTitle = UiTheme.Label("演示全屏自动计时（实验性功能）", 11f, UiTheme.Ink, FontStyle.Bold);
            presentationTitle.Location = new Point(ContentX, 172);
            page.Controls.Add(presentationTitle);

            _autoStartPresentationCheck = new CheckBox
            {
                Text = "演示软件进入全屏时自动开始计时，退出全屏时自动暂停",
                AutoSize = true,
                Font = UiTheme.Font(9.5f, FontStyle.Bold),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                Location = new Point(ContentX - 3, 194),
                UseVisualStyleBackColor = false
            };
            _autoStartPresentationCheck.CheckedChanged += delegate
            {
                MarkDirty();
                RefreshProjectionStatus();
            };
            page.Controls.Add(_autoStartPresentationCheck);

            var presentationHint = new Label
            {
                Text = "支持 Microsoft PowerPoint、WPS 演示、LibreOffice Impress。暂停中会继续倒计时；退出全屏时自动暂停；手动重置或暂停后不会自动重复触发。",
                AutoSize = false,
                Size = new Size(650, 34),
                Location = new Point(ContentX, 220),
                Font = UiTheme.Font(8.6f),
                ForeColor = UiTheme.InkSoft,
                BackColor = Color.White,
                UseMnemonic = false
            };
            page.Controls.Add(presentationHint);

            var presentationStatusPanel = new Panel
            {
                Location = new Point(ContentX, 258),
                Size = new Size(650, 32),
                BackColor = Color.FromArgb(229, 248, 245)
            };
            var presentationDot = new Panel
            {
                Location = new Point(14, 11),
                Size = new Size(10, 10),
                BackColor = UiTheme.Accent
            };
            presentationStatusPanel.Controls.Add(presentationDot);
            _presentationStatus = UiTheme.Label("", 9.2f, UiTheme.AccentDark, FontStyle.Bold);
            _presentationStatus.Location = new Point(34, 7);
            presentationStatusPanel.Controls.Add(_presentationStatus);
            page.Controls.Add(presentationStatusPanel);

            page.Controls.Add(CreateRule(ContentX, 298, 650));

            var systemTitle = UiTheme.Label("系统与启动", 11f, UiTheme.Ink, FontStyle.Bold);
            systemTitle.Location = new Point(ContentX, 308);
            page.Controls.Add(systemTitle);

            _startWithWindowsCheck = new CheckBox
            {
                Text = "登录 Windows 后自动启动 ShadowTimer（显示计时器并驻留托盘）",
                AutoSize = true,
                Font = UiTheme.Font(9.5f),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                Location = new Point(ContentX - 3, 330),
                UseVisualStyleBackColor = false
            };
            _startWithWindowsCheck.CheckedChanged += delegate { MarkDirty(); };
            page.Controls.Add(_startWithWindowsCheck);

            var trayNote = UiTheme.Label("关闭设置窗口或隐藏计时器都不会退出程序，计时器会继续驻留系统托盘。", 8.5f, UiTheme.Muted);
            trayNote.Location = new Point(ContentX, 356);
            page.Controls.Add(trayNote);

            _resetDefaultsButton = UiTheme.Button("恢复全部默认设置");
            _resetDefaultsButton.Size = new Size(180, 32);
            _resetDefaultsButton.Location = new Point(ContentX, 382);
            _resetDefaultsButton.Click += ResetDefaults;
            page.Controls.Add(_resetDefaultsButton);
            var resetHint = UiTheme.Label("仅重置本窗口中的内容，点击“确定”或“应用设置”后生效。", 8.5f, UiTheme.Muted);
            resetHint.Location = new Point(ContentX + 194, 390);
            page.Controls.Add(resetHint);
        }

        private void BuildAboutPage(TabPage page)
        {
            page.Controls.Add(new Label
            {
                Text = "影子计时器  ShadowTimer",
                AutoSize = false,
                Size = new Size(650, 42),
                Location = new Point(ContentX, 22),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = UiTheme.Font(19f, FontStyle.Bold),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                UseMnemonic = false
            });

            var assemblyVersion = typeof(SettingsForm).Assembly.GetName().Version;
            var version = assemblyVersion == null
                ? ""
                : assemblyVersion.Major + "." + assemblyVersion.Minor + "." + assemblyVersion.Build;
            page.Controls.Add(new Label
            {
                Text = "版本 " + version,
                AutoSize = false,
                Size = new Size(650, 22),
                Location = new Point(ContentX, 66),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = UiTheme.Font(9f),
                ForeColor = UiTheme.Muted,
                BackColor = Color.White,
                UseMnemonic = false
            });

            page.Controls.Add(CreateRule(ContentX, 96, 650));
            AddAboutHeader(page, "开发：", 120);
            AddAboutValue(page, "InfinityEx @ DeepSeekHarness", 142, 12f);
            AddAboutHeader(page, "开发使用模型：", 190);
            AddAboutValue(page, "DeepSeek V4.1 Flash-1214", 212, 11.5f);
            AddAboutHeader(page, "开发者主页：", 260);
            AddAboutLink(page, "https://github.com/InfinityEx", 286);
            AddAboutLink(page, "https://gitee.com/InfinityEx", 320);
        }

        private void AddAboutHeader(TabPage page, string text, int y)
        {
            page.Controls.Add(new Label
            {
                Text = text,
                AutoSize = false,
                Size = new Size(650, 22),
                Location = new Point(ContentX, y),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = UiTheme.Font(8.9f, FontStyle.Bold),
                ForeColor = UiTheme.Muted,
                BackColor = Color.White,
                UseMnemonic = false
            });
        }

        private void AddAboutValue(TabPage page, string text, int y, float fontSize)
        {
            page.Controls.Add(new Label
            {
                Text = text,
                AutoSize = false,
                Size = new Size(650, 30),
                Location = new Point(ContentX, y),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = UiTheme.Font(fontSize, FontStyle.Bold),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                UseMnemonic = false
            });
        }

        private void AddAboutLink(TabPage page, string url, int y)
        {
            var link = new LinkLabel
            {
                Text = url,
                AutoSize = false,
                Size = new Size(650, 28),
                Location = new Point(ContentX, y),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = UiTheme.Font(10f),
                LinkColor = UiTheme.AccentDark,
                ActiveLinkColor = UiTheme.Accent,
                VisitedLinkColor = UiTheme.AccentDark,
                BackColor = Color.White,
                LinkArea = new LinkArea(0, url.Length),
                UseMnemonic = false,
                TabStop = true
            };
            link.LinkClicked += OpenDeveloperLink;
            page.Controls.Add(link);
        }

        private void OpenDeveloperLink(object sender, LinkLabelLinkClickedEventArgs e)
        {
            var link = sender as LinkLabel;
            if (link == null) return;
            try
            {
                Process.Start(link.Text);
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, "无法打开链接：" + link.Text + "\r\n" + exception.Message, "ShadowTimer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static Label CreateFieldLabel(string text, int x, int y)
        {
            var label = UiTheme.Label(text, 8.8f, UiTheme.Muted, FontStyle.Bold);
            label.Location = new Point(x, y);
            return label;
        }

        private static Panel CreateRule(int x, int y, int width)
        {
            var rule = new Panel { Location = new Point(x, y), Size = new Size(width, 1), BackColor = UiTheme.Line };
            return rule;
        }

        private FlexibleNumericUpDown CreateNumeric(int minimum, int maximum, int value, int decimalPlaces, Func<decimal> blankFallback = null)
        {
            var input = new FlexibleNumericUpDown
            {
                Minimum = minimum,
                Maximum = maximum,
                Value = value,
                DecimalPlaces = decimalPlaces,
                BlankFallback = blankFallback ?? delegate { return 0m; },
                ThousandsSeparator = false,
                Font = UiTheme.Font(10f),
                ForeColor = UiTheme.Ink,
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                TextAlign = HorizontalAlignment.Center
            };
            _numericInputs.Add(input);
            return input;
        }

        /// <summary>
        /// Empty time inputs resolve to zero. Empty style inputs (font size / outline)
        /// resolve to the last applied value because zero is not a meaningful font size.
        /// In both cases the resolved number is written back immediately on blur/save so
        /// the box never remains visually blank while a different value is used.
        /// </summary>
        private sealed class FlexibleNumericUpDown : NumericUpDown
        {
            public Func<decimal> BlankFallback { get; set; }

            public void CommitPendingInput()
            {
                if (string.IsNullOrWhiteSpace(Text))
                {
                    ApplyBlankFallback();
                    return;
                }
                ValidateEditText();
            }

            protected override void OnLeave(EventArgs e)
            {
                base.OnLeave(e);
                CommitPendingInput();
            }

            protected override void OnLostFocus(EventArgs e)
            {
                base.OnLostFocus(e);
                CommitPendingInput();
            }

            protected override void ValidateEditText()
            {
                if (string.IsNullOrWhiteSpace(Text))
                {
                    ApplyBlankFallback();
                    return;
                }
                base.ValidateEditText();
            }

            private void ApplyBlankFallback()
            {
                var fallback = BlankFallback != null ? BlankFallback() : 0m;
                if (fallback < Minimum) fallback = Minimum;
                if (fallback > Maximum) fallback = Maximum;
                UserEdit = false;
                Value = fallback;
                ChangingText = true;
                try
                {
                    Text = fallback.ToString((ThousandsSeparator ? "N" : "F") + DecimalPlaces, CultureInfo.CurrentCulture);
                }
                finally
                {
                    ChangingText = false;
                }
            }
        }

        private Button CreateColorButton()
        {
            var button = new Button
            {
                Size = new Size(180, 36),
                FlatStyle = FlatStyle.Flat,
                Font = UiTheme.Font(9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
                TabStop = true
            };
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = Color.FromArgb(120, 132, 150);
            return button;
        }

        private void LoadFromSettings(AppSettings settings)
        {
            _loading = true;
            _backgroundColor = AppSettings.ParseColor(settings.BackgroundColor, "#14213D");
            _textColor = AppSettings.ParseColor(settings.TextColor, "#FFFFFF");
            _outlineColor = AppSettings.ParseColor(settings.OutlineColor, "#07111F");
            _minutes.Value = Math.Min(_minutes.Maximum, Math.Max(0, settings.DurationSeconds / 60));
            _seconds.Value = Math.Min(_seconds.Maximum, Math.Max(0, settings.DurationSeconds % 60));
            _fontSize.Value = Math.Max(_fontSize.Minimum, Math.Min(_fontSize.Maximum, settings.FontSize));
            _outlineThickness.Value = Math.Max(_outlineThickness.Minimum, Math.Min(_outlineThickness.Maximum, (decimal)settings.OutlineThickness));
            _opacity.Value = Math.Max(_opacity.Minimum, Math.Min(_opacity.Maximum, settings.OpacityPercent));
            _backgroundOpacity.Value = Math.Max(_backgroundOpacity.Minimum, Math.Min(_backgroundOpacity.Maximum, settings.BackgroundOpacityPercent));
            _finishEnabledCheck.Checked = settings.FinishMessageEnabled;
            _finishMessageTextBox.Text = settings.FinishMessageText ?? "";
            _finishMinutes.Value = Math.Min(_finishMinutes.Maximum, Math.Max(0, settings.FinishMessageDurationSeconds / 60));
            _finishSeconds.Value = Math.Min(_finishSeconds.Maximum, Math.Max(0, settings.FinishMessageDurationSeconds % 60));
            _finishPersistentRadio.Checked = settings.FinishMessagePersistent;
            _finishTimedRadio.Checked = !settings.FinishMessagePersistent;
            _finishTextColor = AppSettings.ParseColor(settings.FinishMessageTextColor, "#FDE68A");
            _finishOutlineColor = AppSettings.ParseColor(settings.FinishMessageOutlineColor, "#07111F");
            _finishFontSize.Value = Math.Max(_finishFontSize.Minimum, Math.Min(_finishFontSize.Maximum, settings.FinishMessageFontSize));
            _finishOutlineThickness.Value = Math.Max(_finishOutlineThickness.Minimum, Math.Min(_finishOutlineThickness.Maximum, (decimal)settings.FinishMessageOutlineThickness));
            _topMostCheck.Checked = settings.TopMost;
            _autoMirrorCheck.Checked = settings.AutoMirrorInExtended;
            _autoStartPresentationCheck.Checked = settings.AutoStartInPresentationFullscreen;
            _startWithWindowsCheck.Checked = settings.StartWithWindows;
            foreach (var row in _hotkeyRows) row.SetHotkey(HotkeyCatalog.Get(settings, row.Action));
            _loading = false;
            _dirty = false;
            if (_footerHint != null) _footerHint.Text = "修改会在点击“确定”或“应用设置”后立即生效";
            UpdateFinishControlStates();
            UpdateColorButtons();
            UpdateSummaryAndPreview();
        }

        private void ApplyQuickDuration(int seconds)
        {
            _loading = true;
            _minutes.Value = seconds / 60;
            _seconds.Value = seconds % 60;
            _loading = false;
            UpdateSummaryAndPreview();
            MarkDirty();
        }

        private void OnAppearanceValueChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            UpdateSummaryAndPreview();
            MarkDirty();
        }

        private void OnFinishStyleChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            UpdateSummaryAndPreview();
            MarkDirty();
        }

        private void OnFinishModeChanged(object sender, EventArgs e)
        {
            UpdateFinishControlStates();
            if (_loading) return;
            UpdateSummaryAndPreview();
            MarkDirty();
        }

        private void OnFinishTextChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            UpdateSummaryAndPreview();
            MarkDirty();
        }

        private void UpdateFinishControlStates()
        {
            if (_finishEnabledCheck == null) return;
            var enabled = _finishEnabledCheck.Checked;
            var timed = enabled && _finishTimedRadio.Checked;
            _finishMessageTextBox.Enabled = enabled;
            _finishTimedRadio.Enabled = enabled;
            _finishPersistentRadio.Enabled = enabled;
            _finishMinutes.Enabled = timed;
            _finishSeconds.Enabled = timed;
            _finishTextColorButton.Enabled = enabled;
            _finishOutlineColorButton.Enabled = enabled;
            _finishFontSize.Enabled = enabled;
            _finishOutlineThickness.Enabled = enabled;
        }

        private void MarkDirty()
        {
            if (_loading) return;
            _dirty = true;
            if (_footerHint != null) _footerHint.Text = "有未应用的修改";
        }

        private int TotalSeconds()
        {
            return (int)_minutes.Value * 60 + (int)_seconds.Value;
        }

        private int FinishTotalSeconds()
        {
            return (int)_finishMinutes.Value * 60 + (int)_finishSeconds.Value;
        }

        private void UpdateColorButtons()
        {
            StyleColorButton(_backgroundButton, _backgroundColor);
            StyleColorButton(_textColorButton, _textColor);
            StyleColorButton(_outlineColorButton, _outlineColor);
            StyleColorButton(_finishTextColorButton, _finishTextColor);
            StyleColorButton(_finishOutlineColorButton, _finishOutlineColor);
        }

        private static void StyleColorButton(Button button, Color color)
        {
            button.BackColor = color;
            var luminance = 0.299 * color.R + 0.587 * color.G + 0.114 * color.B;
            button.ForeColor = luminance > 150 ? Color.FromArgb(17, 24, 39) : Color.White;
            button.Text = AppSettings.ToHex(color).ToUpperInvariant();
            button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(color, 0.12f);
            button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(color, 0.1f);
        }

        private void PickColor(ref Color field)
        {
            using (var dialog = new ColorDialog())
            {
                dialog.Color = field;
                dialog.FullOpen = true;
                dialog.AnyColor = true;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                field = Color.FromArgb(dialog.Color.R, dialog.Color.G, dialog.Color.B);
            }
            UpdateColorButtons();
            UpdateSummaryAndPreview();
            MarkDirty();
        }

        private void UpdateSummaryAndPreview()
        {
            var total = TotalSeconds();
            _durationSummary.Text = total <= 0
                ? "至少设置 1 秒"
                : "已选 " + TimeFormat.DurationDescription(total) + " · 更改时长会重置当前倒计时";
            _opacityLabel.Text = _opacity.Value + "%";
            _backgroundOpacityLabel.Text = _backgroundOpacity.Value + "%";

            foreach (var button in _presetButtons)
            {
                var active = (int)button.Tag == total;
                button.BackColor = active ? UiTheme.AccentSoft : Color.White;
                button.ForeColor = active ? UiTheme.AccentDark : UiTheme.Ink;
                button.FlatAppearance.BorderColor = active ? UiTheme.Accent : UiTheme.Line;
                button.FlatAppearance.MouseOverBackColor = active ? Color.FromArgb(214, 242, 237) : Color.FromArgb(242, 247, 252);
            }

            var draft = BuildDraft(false);
            var previewText = TimeFormat.Clock(Math.Max(0, total));
            _preview.SetPreview(draft, previewText, false);
            var finishText = string.IsNullOrWhiteSpace(_finishMessageTextBox.Text) ? "（提示文字）" : _finishMessageTextBox.Text;
            _finishPreview.SetPreview(draft, finishText, true);
        }

        private AppSettings BuildDraft(bool normalize)
        {
            var draft = new AppSettings
            {
                DurationSeconds = Math.Max(1, Math.Min(TimeFormat.MaxDurationSeconds, TotalSeconds())),
                BackgroundColor = AppSettings.ToHex(_backgroundColor),
                TextColor = AppSettings.ToHex(_textColor),
                OutlineColor = AppSettings.ToHex(_outlineColor),
                FontSize = (int)_fontSize.Value,
                OutlineThickness = (double)_outlineThickness.Value,
                OpacityPercent = _opacity.Value,
                BackgroundOpacityPercent = _backgroundOpacity.Value,
                FinishMessageEnabled = _finishEnabledCheck.Checked,
                FinishMessageText = AppSettings.LimitFinishMessageText(_finishMessageTextBox.Text),
                FinishMessageDurationSeconds = Math.Max(1, Math.Min(TimeFormat.MaxDurationSeconds, FinishTotalSeconds())),
                FinishMessagePersistent = _finishPersistentRadio.Checked,
                FinishMessageTextColor = AppSettings.ToHex(_finishTextColor),
                FinishMessageOutlineColor = AppSettings.ToHex(_finishOutlineColor),
                FinishMessageOutlineThickness = (double)_finishOutlineThickness.Value,
                FinishMessageFontSize = (int)_finishFontSize.Value,
                TopMost = _topMostCheck.Checked,
                AutoMirrorInExtended = _autoMirrorCheck.Checked,
                AutoStartInPresentationFullscreen = _autoStartPresentationCheck.Checked,
                StartWithWindows = _startWithWindowsCheck.Checked,
                AnchorDeviceName = _original.AnchorDeviceName,
                AnchorOffsetX = _original.AnchorOffsetX,
                AnchorOffsetY = _original.AnchorOffsetY
            };
            foreach (var row in _hotkeyRows) HotkeyCatalog.Set(draft, row.Action, row.GetHotkey());
            if (normalize) draft.Normalize();
            return draft;
        }

        private void ResetDefaults(object sender, EventArgs e)
        {
            _loading = true;
            _minutes.Value = 5;
            _seconds.Value = 0;
            _backgroundColor = AppSettings.ParseColor("#14213D", "#14213D");
            _textColor = AppSettings.ParseColor("#FFFFFF", "#FFFFFF");
            _outlineColor = AppSettings.ParseColor("#07111F", "#07111F");
            _fontSize.Value = 120;
            _outlineThickness.Value = 2.0m;
            _opacity.Value = 100;
            _backgroundOpacity.Value = 100;
            _finishEnabledCheck.Checked = true;
            _finishMessageTextBox.Text = "时间到";
            _finishMinutes.Value = 0;
            _finishSeconds.Value = 10;
            _finishPersistentRadio.Checked = false;
            _finishTimedRadio.Checked = true;
            _finishTextColor = AppSettings.ParseColor("#FDE68A", "#FDE68A");
            _finishOutlineColor = AppSettings.ParseColor("#07111F", "#07111F");
            _finishFontSize.Value = 84;
            _finishOutlineThickness.Value = 2.0m;
            _topMostCheck.Checked = true;
            _autoMirrorCheck.Checked = true;
            _autoStartPresentationCheck.Checked = true;
            _startWithWindowsCheck.Checked = false;
            foreach (var row in _hotkeyRows) row.SetHotkey(HotkeyCatalog.Default(row.Action));
            _loading = false;
            UpdateFinishControlStates();
            UpdateColorButtons();
            UpdateSummaryAndPreview();
            MarkDirty();
        }

        private void ApplySettings(bool closeAfterApply)
        {
            foreach (var input in _numericInputs) input.CommitPendingInput();

            var total = TotalSeconds();
            if (total < 1)
            {
                MessageBox.Show(this, "倒计时时长至少为 1 秒。", "请检查设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _tabs.SelectedIndex = 0;
                _minutes.Focus();
                return;
            }

            if (_finishEnabledCheck.Checked)
            {
                if (string.IsNullOrWhiteSpace(_finishMessageTextBox.Text))
                {
                    MessageBox.Show(this, "请填写倒计时结束提示文字；如果不需要提示，请取消勾选该项。", "请检查设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _tabs.SelectedIndex = 1;
                    _finishMessageTextBox.Focus();
                    return;
                }
                if (!_finishPersistentRadio.Checked && FinishTotalSeconds() < 1)
                {
                    MessageBox.Show(this, "提示信息的显示时长至少为 1 秒；也可以选择“始终显示，直到重新计时”。", "请检查设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _tabs.SelectedIndex = 1;
                    _finishMinutes.Focus();
                    return;
                }
            }

            var draft = BuildDraft(false);
            var errors = HotkeyCatalog.Validate(draft);
            if (errors.Count > 0)
            {
                MessageBox.Show(this, string.Join(Environment.NewLine, errors), "请检查快捷键", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _tabs.SelectedIndex = 2;
                return;
            }

            List<string> warnings;
            try
            {
                warnings = _onApply(draft) ?? new List<string>();
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    this,
                    "应用设置时出现错误，请检查后重试。\r\n" + exception.Message,
                    "ShadowTimer",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            if (warnings.Count > 0)
            {
                var message = "设置已应用，但有以下事项需要注意：\r\n\r\n" + string.Join("\r\n", warnings.Select(w => "• " + w));
                MessageBox.Show(this, message, "设置已应用（有提示）", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            _dirty = false;
            var appliedSnapshot = draft.Normalize().Clone();
            _original = appliedSnapshot;
            if (closeAfterApply)
            {
                _saved = true;
                Close();
                return;
            }

            _saved = false;
            if (_footerHint != null) _footerHint.Text = "当前设置已应用";
            UpdateSummaryAndPreview();
        }

        private void RefreshProjectionStatus()
        {
            if (_projectionStatus != null && !_projectionStatus.IsDisposed && _statusProvider != null)
            {
                try
                {
                    _projectionStatus.Text = _statusProvider();
                }
                catch
                {
                    _projectionStatus.Text = "当前投影模式：读取失败";
                }
            }

            if (_presentationStatus == null || _presentationStatus.IsDisposed) return;
            if (_presentationStatusProvider != null)
            {
                try
                {
                    _presentationStatus.Text = _presentationStatusProvider();
                    return;
                }
                catch
                {
                }
            }
            _presentationStatus.Text = _autoStartPresentationCheck.Checked ? "当前状态：未检测到演示全屏" : "演示全屏自动计时：已关闭";
        }

        private sealed class HotkeyRow : Panel
        {
            private readonly CheckBox _ctrl;
            private readonly CheckBox _alt;
            private readonly CheckBox _shift;
            private readonly CheckBox _win;
            private readonly ComboBox _keyCombo;

            public HotkeyRow(HotkeyAction action, string labelText)
            {
                Action = action;
                Size = new Size(650, 42);
                BackColor = Color.White;

                var label = UiTheme.Label(labelText, 9.5f, UiTheme.Ink);
                label.Location = new Point(0, 9);
                Controls.Add(label);

                _ctrl = CreateModifier("Ctrl", 170);
                _alt = CreateModifier("Alt", 226);
                _shift = CreateModifier("Shift", 280);
                _win = CreateModifier("Win", 342);

                _keyCombo = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Font = UiTheme.Font(9.5f),
                    FlatStyle = FlatStyle.Flat,
                    Location = new Point(444, 6),
                    Size = new Size(130, 28),
                    MaxDropDownItems = 16
                };
                foreach (var option in HotkeyCatalog.All) _keyCombo.Items.Add(option);
                _keyCombo.DisplayMember = "Label";
                _keyCombo.SelectedIndexChanged += delegate { RaiseChanged(); };
                Controls.Add(_keyCombo);
            }

            public HotkeyAction Action { get; private set; }
            public event Action Changed;

            public void SetHotkey(HotkeySetting setting)
            {
                setting = setting ?? new HotkeySetting();
                _ctrl.Checked = setting.Ctrl;
                _alt.Checked = setting.Alt;
                _shift.Checked = setting.Shift;
                _win.Checked = setting.Win;
                var option = HotkeyCatalog.FindKey(setting.Key);
                if (option == null) option = HotkeyCatalog.FindKey(HotkeyCatalog.Default(Action).Key);
                _keyCombo.SelectedItem = option;
            }

            public HotkeySetting GetHotkey()
            {
                var option = _keyCombo.SelectedItem as HotkeyKeyOption;
                return new HotkeySetting
                {
                    Ctrl = _ctrl.Checked,
                    Alt = _alt.Checked,
                    Shift = _shift.Checked,
                    Win = _win.Checked,
                    Key = option != null ? option.Id : ""
                };
            }

            private CheckBox CreateModifier(string text, int x)
            {
                var box = new CheckBox
                {
                    Text = text,
                    AutoSize = true,
                    Font = UiTheme.Font(9.2f),
                    ForeColor = UiTheme.Ink,
                    BackColor = Color.White,
                    Location = new Point(x, 8),
                    UseVisualStyleBackColor = false
                };
                box.CheckedChanged += delegate { RaiseChanged(); };
                Controls.Add(box);
                return box;
            }

            private void RaiseChanged()
            {
                var handler = Changed;
                if (handler != null) handler();
            }
        }

        private sealed class TimerPreview : Control
        {
            private AppSettings _settings;
            private string _text = "05:00";
            private bool _isFinishMessage;

            public TimerPreview()
            {
                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw,
                    true);
            }

            public void SetPreview(AppSettings settings, string text, bool isFinishMessage)
            {
                _settings = settings.Clone();
                _text = text ?? "";
                _isFinishMessage = isFinishMessage;
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                DrawCheckerboard(e.Graphics, ClientRectangle);
                if (_settings == null) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

                var actual = TimerRenderer.MeasureWindow(_text, _settings, 1f, _isFinishMessage);
                var scale = Math.Min((Width - 6f) / actual.Width, (Height - 6f) / actual.Height);
                if (scale <= 0f) return;
                var width = actual.Width * scale;
                var height = actual.Height * scale;
                var rect = new RectangleF((Width - width) / 2f, (Height - height) / 2f, width, height);
                TimerRenderer.Render(e.Graphics, rect, _text, _settings, scale, _isFinishMessage);
            }

            private static void DrawCheckerboard(Graphics graphics, Rectangle bounds)
            {
                const int cell = 8;
                using (var light = new SolidBrush(Color.FromArgb(251, 252, 254)))
                using (var dark = new SolidBrush(Color.FromArgb(229, 235, 244)))
                {
                    for (var y = 0; y < bounds.Height; y += cell)
                    {
                        for (var x = 0; x < bounds.Width; x += cell)
                        {
                            var brush = (((x / cell) + (y / cell)) % 2 == 0) ? light : dark;
                            graphics.FillRectangle(brush, x, y, cell, cell);
                        }
                    }
                }
            }
        }
    }
}
