using System;
using System.Drawing;
using System.Windows.Forms;
using ShandowTimer.Services;

namespace ShandowTimer.UI
{
    internal static class UiTheme
    {
        public static readonly Color Ink = Color.FromArgb(20, 32, 51);
        public static readonly Color InkSoft = Color.FromArgb(61, 77, 99);
        public static readonly Color Muted = Color.FromArgb(99, 115, 138);
        public static readonly Color Canvas = Color.FromArgb(243, 246, 251);
        public static readonly Color Card = Color.White;
        public static readonly Color Line = Color.FromArgb(218, 226, 237);
        public static readonly Color Accent = Color.FromArgb(13, 148, 136);
        public static readonly Color AccentDark = Color.FromArgb(15, 118, 110);
        public static readonly Color AccentSoft = Color.FromArgb(229, 248, 245);
        public static readonly Color Warn = Color.FromArgb(180, 83, 9);
        public static readonly Color Header = Color.FromArgb(16, 29, 48);

        private static float? _systemScale;

        public static float SystemScale
        {
            get
            {
                if (!_systemScale.HasValue)
                {
                    try
                    {
                        _systemScale = Math.Max(1f, NativeMethods.GetDpiForSystem() / 96f);
                    }
                    catch
                    {
                        _systemScale = 1f;
                    }
                }
                return _systemScale.Value;
            }
        }

        public static Font Font(float points, FontStyle style = FontStyle.Regular)
        {
            return new Font("Microsoft YaHei UI", points, style, GraphicsUnit.Point);
        }

        public static Button Button(string text, bool primary = false)
        {
            var button = new Button
            {
                Text = text,
                Font = Font(9.5f, primary ? FontStyle.Bold : FontStyle.Regular),
                FlatStyle = FlatStyle.Flat,
                Height = 36,
                AutoSize = false,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
                BackColor = primary ? Accent : Color.White,
                ForeColor = primary ? Color.White : Ink
            };
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = primary ? Accent : Line;
            button.FlatAppearance.MouseOverBackColor = primary ? AccentDark : Color.FromArgb(242, 247, 252);
            button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(12, 100, 95) : Color.FromArgb(232, 240, 249);
            return button;
        }

        public static Label Label(string text, float points = 9.5f, Color? color = null, FontStyle style = FontStyle.Regular)
        {
            return new Label
            {
                Text = text,
                Font = Font(points, style),
                ForeColor = color ?? Ink,
                BackColor = Color.Transparent,
                AutoSize = true,
                UseMnemonic = false
            };
        }

        public static void EnableDarkTitleBar(Form form)
        {
            try
            {
                var enabled = 1;
                NativeMethods.DwmSetWindowAttribute(form.Handle, NativeMethods.DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
            }
            catch
            {
                // Older Windows versions simply keep the standard title bar.
            }
        }
    }
}
