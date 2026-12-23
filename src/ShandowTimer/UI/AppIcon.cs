using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using ShandowTimer.Services;

namespace ShandowTimer.UI
{
    public static class AppIcon
    {
        public static Bitmap CreateBitmap(int size)
        {
            var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.Clear(Color.Transparent);
                Draw(graphics, new RectangleF(0, 0, size, size));
            }
            return bitmap;
        }

        public static void Draw(Graphics graphics, RectangleF bounds)
        {
            var s = Math.Min(bounds.Width, bounds.Height) / 256f;
            var ox = bounds.X + (bounds.Width - 256f * s) / 2f;
            var oy = bounds.Y + (bounds.Height - 256f * s) / 2f;

            var background = new RectangleF(ox + 8 * s, oy + 8 * s, 240 * s, 240 * s);
            using (var rounded = TimerRenderer.CreateRoundedRectangle(background, 58 * s))
            using (var fill = new LinearGradientBrush(background, Color.FromArgb(28, 57, 84), Color.FromArgb(10, 24, 43), 45f))
            using (var border = new Pen(Color.FromArgb(74, 112, 143), 5 * s))
            {
                graphics.FillPath(fill, rounded);
                graphics.DrawPath(border, rounded);
            }

            var center = new PointF(ox + 128 * s, oy + 128 * s);
            using (var ringPen = new Pen(Color.FromArgb(94, 234, 212), 19 * s))
            {
                ringPen.StartCap = LineCap.Round;
                ringPen.EndCap = LineCap.Round;
                graphics.DrawEllipse(ringPen, center.X - 65 * s, center.Y - 65 * s, 130 * s, 130 * s);
            }

            using (var minutePen = new Pen(Color.FromArgb(248, 250, 252), 17 * s))
            using (var secondPen = new Pen(Color.FromArgb(253, 186, 116), 15 * s))
            {
                minutePen.StartCap = LineCap.Round;
                minutePen.EndCap = LineCap.Round;
                secondPen.StartCap = LineCap.Round;
                secondPen.EndCap = LineCap.Round;
                graphics.DrawLine(minutePen, center.X, center.Y, center.X, center.Y - 38 * s);
                graphics.DrawLine(secondPen, center.X, center.Y, center.X + 36 * s, center.Y + 17 * s);
            }

            using (var brush = new SolidBrush(Color.FromArgb(248, 250, 252)))
            {
                graphics.FillEllipse(brush, center.X - 11 * s, center.Y - 11 * s, 22 * s, 22 * s);
            }
        }

        public static Icon CreateIcon(int size = 64)
        {
            using (var bitmap = CreateBitmap(size))
            {
                var handle = bitmap.GetHicon();
                try
                {
                    using (var temporary = Icon.FromHandle(handle))
                    {
                        return (Icon)temporary.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(handle);
                }
            }
        }
    }
}
