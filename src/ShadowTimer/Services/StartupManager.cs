using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ShadowTimer.Services
{
    public static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "ShadowTimerDesktopTimer";
        private const string LegacyTimeClockValueName = "TimeClockDesktopTimer";
        private const string LegacyMisspelledValueName = "ShandowTimerDesktopTimer";

        public static void SetEnabled(bool enabled)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true) ?? Registry.CurrentUser.CreateSubKey(RunKeyPath))
            {
                if (key == null) throw new InvalidOperationException("无法打开 Windows 启动项。");
                if (enabled)
                {
                    key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"");
                    // Migration: older installs registered TimeClockDesktopTimer or the
                    // briefly misspelled ShandowTimerDesktopTimer. Remove both old Run
                    // values so Windows does not try to start several executables.
                    key.DeleteValue(LegacyTimeClockValueName, false);
                    key.DeleteValue(LegacyMisspelledValueName, false);
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                    key.DeleteValue(LegacyTimeClockValueName, false);
                    key.DeleteValue(LegacyMisspelledValueName, false);
                }
            }
        }
    }
}
