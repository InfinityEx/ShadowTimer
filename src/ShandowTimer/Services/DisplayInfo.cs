using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ShandowTimer.Services
{
    /// <summary>
    /// A small immutable-by-convention snapshot of one active desktop display. Keeping the
    /// controller on this type (instead of WinForms' static Screen collection) lets the
    /// multi-display reconciliation logic be exercised against simulated extended/duplicate
    /// layouts in tests without changing any production behavior.
    /// </summary>
    public sealed class DisplayInfo
    {
        public string DeviceName { get; set; }
        public Rectangle Bounds { get; set; }
        public Rectangle WorkingArea { get; set; }
        public bool Primary { get; set; }

        public static IReadOnlyList<DisplayInfo> FromActualScreens()
        {
            var result = new List<DisplayInfo>();
            foreach (var screen in Screen.AllScreens)
            {
                result.Add(new DisplayInfo
                {
                    DeviceName = screen.DeviceName,
                    Bounds = screen.Bounds,
                    WorkingArea = screen.WorkingArea,
                    Primary = screen.Primary
                });
            }
            return result;
        }
    }
}
