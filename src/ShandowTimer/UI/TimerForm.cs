using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using ShandowTimer.Core;
using ShandowTimer.Services;

namespace ShandowTimer.UI
{
    /// <summary>
    /// A borderless, non-activating countdown window rendered per-pixel with
    /// UpdateLayeredWindow. This allows a transparent or translucent background while the
    /// digits / finish message and their outline keep their own opacity. Clones are also
    /// click-through; transparent pixels of the main timer pass clicks through naturally.
    /// </summary>
    public sealed class TimerForm : Form
    {
        private const int WsExTransparent = 0x00000020;
        private const int WsExToolWindow = 0x00000080;
        private const int WsExNoActivate = 0x08000000;

        private AppSettings _settings;
        private string _displayText = "05:00";
        private bool _isFinishMessage;
        private bool _dragging;
        private bool _movedWhileDragging;
        private Point _dragStartCursor;
        private Point _dragStartLocation;

        public TimerForm(AppSettings settings, bool isClone)
        {
            IsClone = isClone;
            _settings = settings.Clone();

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
            ControlBox = false;
            MinimizeBox = false;
            MaximizeBox = false;
            BackColor = AppSettings.ParseColor(_settings.BackgroundColor, "#14213D");
            ForeColor = AppSettings.ParseColor(_settings.TextColor, "#FFFFFF");
            Cursor = isClone ? Cursors.Default : Cursors.SizeAll;
            AccessibleName = isClone ? "ShandowTimer（影子计时器 · 扩展屏幕）" : "ShandowTimer（影子计时器）";
            AccessibleDescription = isClone
                ? "与主计时器同步的只读显示，不拦截鼠标。"
                : "左键拖动位置，双击打开设置，右键打开菜单；完全透明区域不拦截鼠标。";
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);

            ApplySettings(settings);
        }

        public bool IsClone { get; private set; }
        public string DisplayText { get { return _displayText; } }
        public bool IsShowingFinishMessage { get { return _isFinishMessage; } }

        public event EventHandler SettingsRequested;
        public event EventHandler ContextRequested;
        public event EventHandler DragCompleted;

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // Keep the layered style in CreateParams too: WinForms re-applies
                // CreateParams during Show/UpdateStyles, which would otherwise drop it.
                cp.ExStyle |= WsExToolWindow | WsExNoActivate | NativeMethods.WsExLayered;
                if (IsClone) cp.ExStyle |= WsExTransparent;
                return cp;
            }
        }

        public void ApplySettings(AppSettings settings)
        {
            _settings = settings.Clone();
            BackColor = AppSettings.ParseColor(_settings.BackgroundColor, "#14213D");
            ForeColor = AppSettings.ParseColor(_settings.TextColor, "#FFFFFF");
            TopMost = _settings.TopMost;
            ResizeForCurrentDisplay();
            if (IsHandleCreated)
            {
                EnsureLayeredStyle();
                UpdateLayeredSurface();
            }
            Invalidate();
        }

        /// <summary>
        /// Updates the displayed digits or finish message. Returns true when the window size
        /// changed, so the controller can re-clamp the anchor and mirrors into their screens.
        /// </summary>
        public bool SetDisplay(string text, TimerPhase phase, bool isFinishMessage)
        {
            text = text ?? "";
            var visualChanged = !string.Equals(_displayText, text, StringComparison.Ordinal)
                                || _isFinishMessage != isFinishMessage;
            _displayText = text;
            _isFinishMessage = isFinishMessage;

            var title = (IsClone ? "ShandowTimer（扩展屏幕）· " : "ShandowTimer · ")
                        + (isFinishMessage ? "结束提示" : text)
                        + " · " + TimeFormat.PhaseLabel(phase);
            if (!string.Equals(Text, title, StringComparison.Ordinal)) Text = title;

            var desired = MeasureCurrentWindow();
            var sizeChanged = Size != desired;
            if (sizeChanged) Size = desired;

            if (visualChanged || sizeChanged)
            {
                UpdateLayeredSurface();
                Invalidate();
            }
            return sizeChanged;
        }

        public void RefreshLayeredSurface()
        {
            if (!IsHandleCreated) return;
            EnsureLayeredStyle();
            UpdateLayeredSurface();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                var dark = 0;
                NativeMethods.DwmSetWindowAttribute(Handle, NativeMethods.DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
            }
            catch
            {
            }
            EnsureLayeredStyle();
            UpdateLayeredSurface();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && IsHandleCreated) UpdateLayeredSurface();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // WM_PAINT is not the normal presentation path any more, but keeping it
            // alpha-aware lets DrawToBitmap produce useful review snapshots.
            e.Graphics.Clear(Color.Transparent);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.Transparent);
            TimerRenderer.Render(
                e.Graphics,
                new RectangleF(0, 0, Width, Height),
                _displayText,
                _settings,
                UiTheme.SystemScale,
                _isFinishMessage);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (IsClone) return;

            if (e.Button == MouseButtons.Right)
            {
                var handler = ContextRequested;
                if (handler != null) handler(this, EventArgs.Empty);
                return;
            }

            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                _movedWhileDragging = false;
                _dragStartCursor = Cursor.Position;
                _dragStartLocation = Location;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging || IsClone) return;
            var deltaX = Cursor.Position.X - _dragStartCursor.X;
            var deltaY = Cursor.Position.Y - _dragStartCursor.Y;
            if (!_movedWhileDragging && Math.Abs(deltaX) + Math.Abs(deltaY) < 3) return;
            _movedWhileDragging = true;
            Location = new Point(_dragStartLocation.X + deltaX, _dragStartLocation.Y + deltaY);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!IsClone && e.Button == MouseButtons.Left && _dragging)
            {
                _dragging = false;
                Capture = false;
                if (_movedWhileDragging)
                {
                    var handler = DragCompleted;
                    if (handler != null) handler(this, EventArgs.Empty);
                }
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (!IsClone && e.Button == MouseButtons.Left)
            {
                _dragging = false;
                Capture = false;
                var handler = SettingsRequested;
                if (handler != null) handler(this, EventArgs.Empty);
            }
            base.OnMouseDoubleClick(e);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!IsClone && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
            }
            base.OnFormClosing(e);
        }

        private void ResizeForCurrentDisplay()
        {
            var desired = MeasureCurrentWindow();
            if (Size != desired) Size = desired;
        }

        private Size MeasureCurrentWindow()
        {
            if (_isFinishMessage)
            {
                return TimerRenderer.MeasureWindow(_displayText, _settings, UiTheme.SystemScale, true);
            }

            var timeSample = (_displayText != null && _displayText.Length > 5)
                ? "88:88:88"
                : TimeFormat.WidestSample(_settings.DurationSeconds);
            return TimerRenderer.MeasureWindow(timeSample, _settings, UiTheme.SystemScale, false);
        }

        private void EnsureLayeredStyle()
        {
            if (!IsHandleCreated) return;
            var style = NativeMethods.GetWindowLong(Handle, NativeMethods.GwlExStyle);
            style |= NativeMethods.WsExLayered;
            if (IsClone) style |= WsExTransparent | WsExNoActivate | WsExToolWindow;
            else style |= WsExNoActivate | WsExToolWindow;
            NativeMethods.SetWindowLong(Handle, NativeMethods.GwlExStyle, style);
            NativeMethods.SetWindowPos(
                Handle,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                NativeMethods.SwpNoMove |
                NativeMethods.SwpNoSize |
                NativeMethods.SwpNoZOrder |
                NativeMethods.SwpNoActivate |
                NativeMethods.SwpFrameChanged);
        }

        /// <summary>
        /// Pushes a premultiplied 32-bit DIB to the layered window. Only text/message pixels
        /// plus the (optionally translucent) background rectangle have alpha; the rest passes
        /// mouse input to whatever is underneath.
        /// </summary>
        private void UpdateLayeredSurface()
        {
            if (!IsHandleCreated || IsDisposed) return;
            var width = Width;
            var height = Height;
            if (width <= 0 || height <= 0) return;

            IntPtr hBitmap = IntPtr.Zero;
            IntPtr screenDc = IntPtr.Zero;
            IntPtr memoryDc = IntPtr.Zero;
            IntPtr previousObject = IntPtr.Zero;
            try
            {
                using (var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb))
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.Clear(Color.Transparent);
                        TimerRenderer.Render(
                            graphics,
                            new RectangleF(0, 0, width, height),
                            _displayText,
                            _settings,
                            UiTheme.SystemScale,
                            _isFinishMessage);
                    }

                    hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
                    screenDc = NativeMethods.GetDC(IntPtr.Zero);
                    memoryDc = NativeMethods.CreateCompatibleDC(screenDc);
                    if (hBitmap == IntPtr.Zero || screenDc == IntPtr.Zero || memoryDc == IntPtr.Zero) return;
                    previousObject = NativeMethods.SelectObject(memoryDc, hBitmap);

                    var size = new NativeMethods.NativeSize { Cx = width, Cy = height };
                    var source = new NativeMethods.NativePoint { X = 0, Y = 0 };
                    var destination = new NativeMethods.NativePoint { X = Left, Y = Top };
                    var blend = new NativeMethods.BlendFunction
                    {
                        BlendOp = NativeMethods.AcSrcOver,
                        BlendFlags = 0,
                        SourceConstantAlpha = 255,
                        AlphaFormat = NativeMethods.AcSrcAlpha
                    };
                    NativeMethods.UpdateLayeredWindow(
                        Handle,
                        screenDc,
                        ref destination,
                        ref size,
                        memoryDc,
                        ref source,
                        0,
                        ref blend,
                        NativeMethods.UlwAlpha);
                }
            }
            catch
            {
                // A transient DWM/RDP mode change can reject one surface update. The next
                // tick or visibility change retries; mouse/context/settings keep working.
            }
            finally
            {
                if (memoryDc != IntPtr.Zero && previousObject != IntPtr.Zero)
                {
                    NativeMethods.SelectObject(memoryDc, previousObject);
                }
                if (hBitmap != IntPtr.Zero) NativeMethods.DeleteObject(hBitmap);
                if (memoryDc != IntPtr.Zero) NativeMethods.DeleteDC(memoryDc);
                if (screenDc != IntPtr.Zero) NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }
}
