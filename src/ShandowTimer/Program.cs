using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using ShandowTimer.UI;

namespace ShandowTimer
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            var dataDirectory = ResolveDataDirectory(args);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                LogUnhandled(dataDirectory, e.Exception);
                MessageBox.Show(
                    "ShandowTimer（影子计时器）遇到一个未处理的错误：\r\n" + e.Exception.Message + "\r\n\r\n详细信息已写入配置目录下的 error.log。",
                    "ShandowTimer",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                LogUnhandled(dataDirectory, e.ExceptionObject as Exception);
            };

            var mutexName = BuildMutexName(dataDirectory);
            using (var mutex = new Mutex(true, mutexName, out var createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        "ShandowTimer（影子计时器）已经在运行。\r\n\r\n它现在驻留在系统托盘，点击托盘图标即可打开设置。",
                        "ShandowTimer",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                try
                {
                    using (var controller = new AppController(dataDirectory))
                    {
                        controller.ExitRequested += delegate { Application.ExitThread(); };
                        controller.Start();
                        Application.Run();
                    }
                }
                catch (Exception exception)
                {
                    LogUnhandled(dataDirectory, exception);
                    MessageBox.Show(
                        "ShandowTimer 启动失败：\r\n" + exception.Message + "\r\n\r\n详细信息已写入配置目录下的 error.log。",
                        "ShandowTimer",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                finally
                {
                    try
                    {
                        mutex.ReleaseMutex();
                    }
                    catch (ApplicationException)
                    {
                    }
                }
            }
        }

        private static string ResolveDataDirectory(string[] args)
        {
            if (args != null)
            {
                for (var i = 0; i < args.Length; i++)
                {
                    string value = null;
                    if (string.Equals(args[i], "--data-dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        value = args[i + 1];
                    }
                    else if (args[i] != null && args[i].StartsWith("--data-dir=", StringComparison.OrdinalIgnoreCase))
                    {
                        value = args[i].Substring("--data-dir=".Length);
                    }

                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        try
                        {
                            return Path.GetFullPath(value);
                        }
                        catch
                        {
                            // Fall back to the standard profile location on malformed input.
                        }
                    }
                }
            }

            // Portable mode: drop an empty "portable.flag" beside the exe to keep
            // settings in a data folder next to the program instead of %APPDATA%.
            var portableMarker = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "portable.flag");
            if (File.Exists(portableMarker))
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
            }

            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrWhiteSpace(appData))
            {
                appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }
            if (string.IsNullOrWhiteSpace(appData))
            {
                appData = AppDomain.CurrentDomain.BaseDirectory;
            }
            var dataDirectory = Path.Combine(appData, "ShandowTimer");
            TryMigrateLegacySettings(Path.Combine(appData, "TimeClock"), dataDirectory);
            return dataDirectory;
        }

        /// <summary>
        /// One-way, best-effort migration from the pre-rename TimeClock data folder. The
        /// new settings file is never overwritten if it already exists, and the legacy
        /// folder is left untouched so the user can roll back to an older build.
        /// </summary>
        internal static void TryMigrateLegacySettings(string legacyDataDirectory, string newDataDirectory)
        {
            try
            {
                var legacySettings = Path.Combine(legacyDataDirectory, "settings.json");
                var newSettings = Path.Combine(newDataDirectory, "settings.json");
                if (File.Exists(newSettings) || !File.Exists(legacySettings)) return;

                Directory.CreateDirectory(newDataDirectory);
                File.Copy(legacySettings, newSettings, false);
                var legacyBackup = Path.Combine(legacyDataDirectory, "settings.json.bak");
                if (File.Exists(legacyBackup))
                {
                    File.Copy(legacyBackup, Path.Combine(newDataDirectory, "settings.json.bak"), true);
                }
            }
            catch
            {
                // Best-effort migration must never block startup. If copying fails the
                // app simply starts with defaults in the new folder.
            }
        }

        private static string BuildMutexName(string dataDirectory)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(dataDirectory.ToUpperInvariant()));
                var hex = BitConverter.ToString(bytes).Replace("-", "").Substring(0, 20);
                return "Local\\ShandowTimer_" + hex;
            }
        }

        private static void LogUnhandled(string dataDirectory, Exception exception)
        {
            if (exception == null) return;
            try
            {
                Directory.CreateDirectory(dataDirectory);
                File.AppendAllText(
                    Path.Combine(dataDirectory, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + exception + Environment.NewLine + Environment.NewLine);
            }
            catch
            {
                // Logging is best-effort and must not mask the original error.
            }
        }
    }
}
