using System;
using System.Drawing;

namespace ShandowTimer.Core
{
    /// <summary>Pure geometry helpers so mirrored placement and edge clamping can be tested offline.</summary>
    public static class WindowPlacement
    {
        public static Point PlaceInWorkingArea(int offsetX, int offsetY, Size windowSize, Rectangle workingArea)
        {
            var maxX = Math.Max(0, workingArea.Width - windowSize.Width);
            var maxY = Math.Max(0, workingArea.Height - windowSize.Height);
            var x = Math.Max(0, Math.Min(maxX, offsetX));
            var y = Math.Max(0, Math.Min(maxY, offsetY));
            return new Point(workingArea.Left + x, workingArea.Top + y);
        }

        public static Rectangle ClampIntoWorkingArea(Rectangle window, Rectangle workingArea)
        {
            var maxX = Math.Max(workingArea.Left, workingArea.Right - window.Width);
            var maxY = Math.Max(workingArea.Top, workingArea.Bottom - window.Height);
            var x = Math.Max(workingArea.Left, Math.Min(maxX, window.Left));
            var y = Math.Max(workingArea.Top, Math.Min(maxY, window.Top));
            return new Rectangle(x, y, window.Width, window.Height);
        }

        public static Point RelativeOffset(Rectangle window, Rectangle workingArea)
        {
            return new Point(window.Left - workingArea.Left, window.Top - workingArea.Top);
        }
    }
}
