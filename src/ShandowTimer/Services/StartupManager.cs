using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ShandowTimer.Services
{
    public static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "ShandowTimerDesktopTimer";
        private const string LegacyValueName = "TimeClockDesktopTimer";

        public static void SetEnabled(bool enabled)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true) ?? Registry.CurrentUser.CreateSubKey(RunKeyPath))
            {
                if (key == null) throw new InvalidOperationException("无法打开 Windows 启动项。");
                if (enabled)
                {
                    key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"");
                    // Migration: a pre-rename TimeClock install may have registered the
                    // old Run value. Replace it with the ShandowTimer value so Windows
                    // does not try to start both executables after sign-in.
                    key.DeleteValue(LegacyValueName, false);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                    key.DeleteValue(LegacyValueName, false);
                }
            }
        }
    }
}
