using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ShadowTimer.Services
{
    /// <summary>One top-level window observation used by the fullscreen classifier.</summary>
    public sealed class PresentationWindowCandidate
    {
        public IntPtr Handle { get; set; }
        public int ProcessId { get; set; }
        public string ProcessName { get; set; }
        public string WindowTitle { get; set; }
        public Rectangle Bounds { get; set; }
        public Rectangle MonitorBounds { get; set; }
        public bool IsVisible { get; set; } = true;
        public bool IsMinimized { get; set; }
        public bool IsCloaked { get; set; }
        public bool IsOwnProcess { get; set; }
    }

    /// <summary>Result of one presentation-fullscreen probe. Unknown means detection failed and must not trigger a state change.</summary>
    public sealed class FullscreenPresentationSnapshot
    {
        public bool IsKnown { get; private set; }
        public bool IsActive { get; private set; }
        public string ProcessName { get; private set; }
        public string ApplicationName { get; private set; }
        public string WindowTitle { get; private set; }

        public static FullscreenPresentationSnapshot Unknown()
        {
            return new FullscreenPresentationSnapshot { IsKnown = false, IsActive = false, ProcessName = "", ApplicationName = "", WindowTitle = "" };
        }

        public static FullscreenPresentationSnapshot Inactive()
        {
            return new FullscreenPresentationSnapshot { IsKnown = true, IsActive = false, ProcessName = "", ApplicationName = "", WindowTitle = "" };
        }

        public static FullscreenPresentationSnapshot Active(string processName, string applicationName, string windowTitle)
        {
            return new FullscreenPresentationSnapshot
            {
                IsKnown = true,
                IsActive = true,
                ProcessName = processName ?? "",
                ApplicationName = applicationName ?? "",
                WindowTitle = windowTitle ?? ""
            };
        }
    }

    public static class PresentationApplications
    {
        private static readonly Dictionary<string, string> Supported = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "powerpnt", "Microsoft PowerPoint" },
            { "wpp", "WPS 演示" },
            { "wpspresentation", "WPS 演示" },
            { "soffice", "LibreOffice Impress" },
            { "soffice.bin", "LibreOffice Impress" }
        };

        public static string NormalizeProcessName(string processFileName)
        {
            if (string.IsNullOrWhiteSpace(processFileName)) return "";
            var file = Path.GetFileName(processFileName.Trim()).ToLowerInvariant();
            if (file.EndsWith(".exe", StringComparison.Ordinal)) file = file.Substring(0, file.Length - 4);
            return file;
        }

        public static string GetDisplayName(string processName)
        {
            var normalized = NormalizeProcessName(processName);
            string displayName;
            return Supported.TryGetValue(normalized, out displayName) ? displayName : null;
        }

        public static bool IsSupported(string processName)
        {
            return GetDisplayName(processName) != null;
        }
    }

    /// <summary>
    /// Detects an active slide-show by enumerating visible top-level windows of supported
    /// presentation applications and checking whether any borderless/fullscreen window
    /// covers its entire monitor. It is presence-based rather than foreground-based so
    /// PowerPoint Presenter View (slideshow fullscreen on the projector, Presenter View
    /// focused on the laptop) still counts as active. A regular maximized window only
    /// covers the work area and is intentionally not fullscreen.
    /// </summary>
    public static class FullscreenPresentationDetector
    {
        private const int FullscreenTolerancePixels = 2;
        private const int DwmwaCloaked = 14;

        public static FullscreenPresentationSnapshot Detect()
        {
            try
            {
                var ownProcessId = (uint)Process.GetCurrentProcess().Id;
                var processNames = new Dictionary<uint, string>();
                var candidates = new List<PresentationWindowCandidate>();

                NativeMethods.EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
                {
                    try
                    {
                        if (!NativeMethods.IsWindowVisible(hwnd)) return true;
                        if (NativeMethods.IsIconic(hwnd)) return true;

                        uint processId;
                        NativeMethods.GetWindowThreadProcessId(hwnd, out processId);
                        if (processId == 0) return true;

                        string processName;
                        if (!processNames.TryGetValue(processId, out processName))
                        {
                            processName = GetNormalizedProcessName(processId);
                            processNames[processId] = processName ?? "";
                        }
                        if (string.IsNullOrEmpty(processName) || !PresentationApplications.IsSupported(processName)) return true;

                        var cloaked = 0;
                        try
                        {
                            if (NativeMethods.DwmGetWindowAttribute(hwnd, DwmwaCloaked, out cloaked, sizeof(int)) != 0) cloaked = 0;
                        }
                        catch
                        {
                            cloaked = 0;
                        }
                        if (cloaked != 0) return true;

                        NativeMethods.NativeRect windowRect;
                        if (!NativeMethods.GetWindowRect(hwnd, out windowRect)) return true;

                        var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MonitorDefaultToNearest);
                        if (monitor == IntPtr.Zero) return true;
                        var monitorInfo = new NativeMethods.MonitorInfo
                        {
                            CbSize = Marshal.SizeOf(typeof(NativeMethods.MonitorInfo))
                        };
                        if (!NativeMethods.GetMonitorInfo(monitor, ref monitorInfo)) return true;

                        candidates.Add(new PresentationWindowCandidate
                        {
                            Handle = hwnd,
                            ProcessId = (int)processId,
                            ProcessName = processName,
                            WindowTitle = GetWindowTitle(hwnd),
                            Bounds = new Rectangle(windowRect.Left, windowRect.Top, windowRect.Right - windowRect.Left, windowRect.Bottom - windowRect.Top),
                            MonitorBounds = new Rectangle(
                                monitorInfo.RcMonitor.Left,
                                monitorInfo.RcMonitor.Top,
                                monitorInfo.RcMonitor.Right - monitorInfo.RcMonitor.Left,
                                monitorInfo.RcMonitor.Bottom - monitorInfo.RcMonitor.Top),
                            IsVisible = true,
                            IsMinimized = false,
                            IsCloaked = false,
                            IsOwnProcess = processId == ownProcessId
                        });
                    }
                    catch
                    {
                        // A single inaccessible/protected window must never break detection.
                    }
                    return true;
                }, IntPtr.Zero);

                return Classify(candidates, (int)ownProcessId);
            }
            catch
            {
                return FullscreenPresentationSnapshot.Unknown();
            }
        }

        /// <summary>Pure classifier used by tests and by Detect().</summary>
        public static FullscreenPresentationSnapshot Classify(IEnumerable<PresentationWindowCandidate> candidates, int ownProcessId = 0)
        {
            if (candidates == null) return FullscreenPresentationSnapshot.Inactive();
            foreach (var candidate in candidates)
            {
                if (candidate == null) continue;
                if (candidate.IsOwnProcess || (ownProcessId != 0 && candidate.ProcessId == ownProcessId)) continue;
                if (!candidate.IsVisible || candidate.IsMinimized || candidate.IsCloaked) continue;
                var processName = PresentationApplications.NormalizeProcessName(candidate.ProcessName);
                var displayName = PresentationApplications.GetDisplayName(processName);
                if (displayName == null) continue;
                if (!IsFullscreen(candidate.Bounds, candidate.MonitorBounds)) continue;
                return FullscreenPresentationSnapshot.Active(processName, displayName, candidate.WindowTitle ?? "");
            }
            return FullscreenPresentationSnapshot.Inactive();
        }

        public static bool IsFullscreen(Rectangle windowBounds, Rectangle monitorBounds)
        {
            if (windowBounds.Width <= 0 || windowBounds.Height <= 0 || monitorBounds.Width <= 0 || monitorBounds.Height <= 0) return false;
            return windowBounds.Left <= monitorBounds.Left + FullscreenTolerancePixels
                   && windowBounds.Top <= monitorBounds.Top + FullscreenTolerancePixels
                   && windowBounds.Right >= monitorBounds.Right - FullscreenTolerancePixels
                   && windowBounds.Bottom >= monitorBounds.Bottom - FullscreenTolerancePixels;
        }

        private static string GetNormalizedProcessName(uint processId)
        {
            var handle = NativeMethods.OpenProcess(NativeMethods.ProcessQueryLimitedInformation, false, processId);
            if (handle != IntPtr.Zero)
            {
                try
                {
                    var buffer = new StringBuilder(1024);
                    uint length = (uint)buffer.Capacity;
                    if (NativeMethods.QueryFullProcessImageName(handle, 0, buffer, ref length))
                    {
                        return PresentationApplications.NormalizeProcessName(buffer.ToString());
                    }
                }
                finally
                {
                    NativeMethods.CloseHandle(handle);
                }
            }

            try
            {
                using (var process = Process.GetProcessById((int)processId))
                {
                    return PresentationApplications.NormalizeProcessName(process.ProcessName);
                }
            }
            catch
            {
                return "";
            }
        }

        private static string GetWindowTitle(IntPtr hwnd)
        {
            var builder = new StringBuilder(512);
            NativeMethods.GetWindowText(hwnd, builder, builder.Capacity);
            return builder.ToString();
        }
    }
}
