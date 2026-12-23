using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using ShandowTimer.Core;

namespace ShandowTimer.UI
{
    /// <summary>
    /// Shared renderer for the layered timer window, the settings preview and test snapshots.
    /// The background, text and outline all carry real per-pixel alpha, so a fully transparent
    /// background leaves only the outlined text visible.
    /// </summary>
    public static class TimerRenderer
    {
        public const float FinishBlockWidth = 560f;

        public static GraphicsPath CreateRoundedRectangle(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            var diameter = Math.Max(0f, Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height)));
            if (diameter <= 0.01f)
            {
                path.AddRectangle(rect);
                return path;
            }

            var arc = new RectangleF(rect.X, rect.Y, diameter, diameter);
            path.AddArc(arc, 180, 90);
            arc.X = rect.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = rect.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = rect.X;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// <summary>
        /// Measures the minimum window for the current display. A finish message is wrapped
        /// to FinishBlockWidth and never shrinks below the normal countdown card, so short
        /// messages replace the digits in-place while longer ones grow the card vertically.
        /// </summary>
        public static Size MeasureWindow(string text, AppSettings settings, float dpiScale, bool isFinishMessage)
        {
            if (!isFinishMessage)
            {
                return MeasureSingleLine(text ?? "", settings.FontSize, settings.OutlineThickness, dpiScale);
            }

            var baseline = MeasureSingleLine(
                TimeFormat.WidestSample(settings.DurationSeconds),
                settings.FontSize,
                settings.OutlineThickness,
                dpiScale);
            if (string.IsNullOrEmpty(text)) return baseline;

            var emSize = settings.FinishMessageFontSize * dpiScale;
            using (var family = CreateFontFamily())
            using (var path = CreateWrappedTextPath(text, family, emSize, FinishBlockWidth * dpiScale))
            {
                var bounds = path.GetBounds();
                var paddingX = emSize * 0.48f;
                var paddingY = emSize * 0.28f;
                var outlineMargin = (float)settings.FinishMessageOutlineThickness * dpiScale;
                var width = (int)Math.Ceiling(bounds.Width + paddingX * 2f + outlineMargin * 2f + 4f);
                var height = (int)Math.Ceiling(bounds.Height + paddingY * 2f + outlineMargin * 2f + 4f);
                return new Size(
                    Math.Max(baseline.Width, Math.Max(160, width)),
                    Math.Max(baseline.Height, Math.Max(72, height)));
            }
        }

        public static Size MeasureWindow(string text, AppSettings settings, float dpiScale)
        {
            return MeasureWindow(text, settings, dpiScale, false);
        }

        public static void Render(Graphics graphics, RectangleF bounds, string text, AppSettings settings, float dpiScale, bool isFinishMessage)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.CompositingQuality = CompositingQuality.HighQuality;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;

            var overallOpacity = Math.Max(30, Math.Min(100, settings.OpacityPercent)) / 100f;
            var backgroundOpacity = Math.Max(0, Math.Min(100, settings.BackgroundOpacityPercent)) / 100f;
            var width = Math.Max(1, (int)Math.Ceiling(bounds.Width));
            var height = Math.Max(1, (int)Math.Ceiling(bounds.Height));
            var localBounds = new RectangleF(0, 0, width, height);

            // Build the whole timer as an isolated group first: background at its own
            // opacity, then fully opaque outlined text on top. Overall opacity is applied
            // exactly once to the composite, so a text pixel over a 100% background at
            // overall 50% ends at 50% alpha rather than becoming darker (75%) than the
            // surrounding background through double alpha accumulation.
            using (var group = new Bitmap(width, height, PixelFormat.Format32bppPArgb))
            {
                using (var groupGraphics = Graphics.FromImage(group))
                {
                    groupGraphics.SmoothingMode = SmoothingMode.AntiAlias;
                    groupGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    groupGraphics.CompositingQuality = CompositingQuality.HighQuality;
                    groupGraphics.Clear(Color.Transparent);

                    var backgroundAlpha = (int)Math.Round(255f * backgroundOpacity);
                    if (backgroundAlpha > 0)
                    {
                        var background = AppSettings.ParseColor(settings.BackgroundColor, "#14213D");
                        using (var path = CreateRoundedRectangle(localBounds, 18f * dpiScale))
                        using (var brush = new SolidBrush(Color.FromArgb(backgroundAlpha, background.R, background.G, background.B)))
                        {
                            groupGraphics.FillPath(brush, path);
                        }
                    }

                    if (!string.IsNullOrEmpty(text))
                    {
                        DrawTextLayer(groupGraphics, localBounds, text, settings, dpiScale, isFinishMessage);
                    }
                }

                using (var attributes = new ImageAttributes())
                {
                    if (overallOpacity < 0.999f)
                    {
                        var matrix = new ColorMatrix();
                        matrix.Matrix33 = overallOpacity;
                        attributes.SetColorMatrix(matrix);
                    }
                    var destination = new[]
                    {
                        new PointF(bounds.Left, bounds.Top),
                        new PointF(bounds.Right, bounds.Top),
                        new PointF(bounds.Left, bounds.Bottom)
                    };
                    graphics.DrawImage(group, destination, new RectangleF(0, 0, width, height), GraphicsUnit.Pixel, attributes);
                }
            }
        }

        /// <summary>
        /// Draws fully opaque outlined text into its own layer, preventing the fill drawn
        /// over its outline from accumulating alpha twice inside the timer group.
        /// </summary>
        private static void DrawTextLayer(
            Graphics target,
            RectangleF bounds,
            string text,
            AppSettings settings,
            float dpiScale,
            bool isFinishMessage)
        {
            var width = Math.Max(1, (int)Math.Ceiling(bounds.Width));
            var height = Math.Max(1, (int)Math.Ceiling(bounds.Height));
            using (var layer = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            using (var family = CreateFontFamily())
            {
                using (var graphics = Graphics.FromImage(layer))
                {
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    graphics.CompositingQuality = CompositingQuality.HighQuality;
                    graphics.Clear(Color.Transparent);
                    var localBounds = new RectangleF(0, 0, width, height);
                    if (isFinishMessage)
                    {
                        var emSize = settings.FinishMessageFontSize * dpiScale;
                        using (var path = CreateWrappedTextPath(text, family, emSize, FinishBlockWidth * dpiScale))
                        {
                            CenterPath(path, localBounds);
                            DrawOutlinedPath(
                                graphics,
                                path,
                                AppSettings.ParseColor(settings.FinishMessageTextColor, "#FDE68A"),
                                AppSettings.ParseColor(settings.FinishMessageOutlineColor, "#07111F"),
                                (float)settings.FinishMessageOutlineThickness * dpiScale);
                        }
                    }
                    else
                    {
                        var emSize = settings.FontSize * dpiScale;
                        using (var path = CreateTextPath(text, family, emSize))
                        {
                            CenterPath(path, localBounds);
                            DrawOutlinedPath(
                                graphics,
                                path,
                                AppSettings.ParseColor(settings.TextColor, "#FFFFFF"),
                                AppSettings.ParseColor(settings.OutlineColor, "#07111F"),
                                (float)settings.OutlineThickness * dpiScale);
                        }
                    }
                }

                var destination = new[]
                {
                    new PointF(bounds.Left, bounds.Top),
                    new PointF(bounds.Right, bounds.Top),
                    new PointF(bounds.Left, bounds.Bottom)
                };
                target.DrawImage(layer, destination, new RectangleF(0, 0, width, height), GraphicsUnit.Pixel);
            }
        }

        public static void Render(Graphics graphics, RectangleF bounds, string text, AppSettings settings, float dpiScale)
        {
            Render(graphics, bounds, text, settings, dpiScale, false);
        }

        private static Size MeasureSingleLine(string text, int fontSize, double outlineThickness, float dpiScale)
        {
            var emSize = fontSize * dpiScale;
            using (var family = CreateFontFamily())
            using (var path = CreateTextPath(text, family, emSize))
            {
                var bounds = path.GetBounds();
                var paddingX = emSize * 0.48f;
                var paddingY = emSize * 0.25f;
                var outlineMargin = (float)outlineThickness * dpiScale;
                var width = (int)Math.Ceiling(bounds.Width + paddingX * 2f + outlineMargin * 2f + 4f);
                var height = (int)Math.Ceiling(bounds.Height + paddingY * 2f + outlineMargin * 2f + 4f);
                return new Size(Math.Max(160, width), Math.Max(72, height));
            }
        }

        private static void CenterPath(GraphicsPath path, RectangleF bounds)
        {
            var textBounds = path.GetBounds();
            var x = bounds.Left + (bounds.Width - textBounds.Width) / 2f - textBounds.X;
            var y = bounds.Top + (bounds.Height - textBounds.Height) / 2f - textBounds.Y;
            using (var matrix = new Matrix())
            {
                matrix.Translate(x, y);
                path.Transform(matrix);
            }
        }

        private static void DrawOutlinedPath(
            Graphics graphics,
            GraphicsPath path,
            Color fillColor,
            Color outlineColor,
            float scaledOutlineThickness)
        {
            var penWidth = scaledOutlineThickness * 2f;
            if (penWidth > 0.01f)
            {
                using (var pen = new Pen(outlineColor, penWidth))
                {
                    pen.LineJoin = LineJoin.Round;
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    graphics.DrawPath(pen, path);
                }
            }

            using (var brush = new SolidBrush(fillColor))
            {
                graphics.FillPath(brush, path);
            }
        }

        private static FontFamily CreateFontFamily()
        {
            try
            {
                return new FontFamily("Segoe UI");
            }
            catch
            {
                return new FontFamily(GenericFontFamilies.SansSerif);
            }
        }

        private static GraphicsPath CreateTextPath(string text, FontFamily family, float emSize)
        {
            var path = new GraphicsPath();
            path.AddString(text ?? "", family, (int)FontStyle.Bold, emSize, PointF.Empty, StringFormat.GenericTypographic);
            return path;
        }

        private static GraphicsPath CreateWrappedTextPath(string text, FontFamily family, float emSize, float maxWidth)
        {
            var normalized = NormalizeLineBreaks(text);
            var path = new GraphicsPath();
            using (var format = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                format.Alignment = StringAlignment.Near;
                format.LineAlignment = StringAlignment.Near;
                path.AddString(
                    normalized,
                    family,
                    (int)FontStyle.Bold,
                    emSize,
                    new RectangleF(0, 0, Math.Max(1f, maxWidth), 100000f),
                    format);
            }
            return path;
        }

        private static string NormalizeLineBreaks(string text)
        {
            return (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
        }
    }
}
