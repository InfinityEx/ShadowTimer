using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using ShadowTimer.Services;
using ShadowTimer.UI;

namespace ShadowTimer
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            string dataDirectory = null;
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                LogUnhandled(dataDirectory ?? Path.Combine(Path.GetTempPath(), "ShadowTimer"), e.Exception);
                MessageBox.Show(
                    "ShadowTimer（影子计时器）遇到一个未处理的错误：\r\n" + e.Exception.Message + "\r\n\r\n详细信息已写入配置目录下的 error.log。",
                    "ShadowTimer",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                LogUnhandled(dataDirectory ?? Path.Combine(Path.GetTempPath(), "ShadowTimer"), e.ExceptionObject as Exception);
            };

            ResolvedDataDirectory resolved;
            try
            {
                resolved = ResolveDataDirectory(args);
            }
            catch (Exception exception)
            {
                LogUnhandled(Path.Combine(Path.GetTempPath(), "ShadowTimer"), exception);
                MessageBox.Show(
                    "ShadowTimer 无法确定配置文件保存位置：\r\n" + exception.Message + "\r\n\r\n详细信息已写入临时目录下的 error.log。",
                    "ShadowTimer",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            if (resolved == null) return;
            dataDirectory = resolved.DataDirectory;

            var mutexName = BuildMutexName(dataDirectory);
            using (var mutex = new Mutex(true, mutexName, out var createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show(
                        "ShadowTimer（影子计时器）已经在运行。\r\n\r\n它现在驻留在系统托盘，点击托盘图标即可打开设置。",
                        "ShadowTimer",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                try
                {
                    using (var controller = new AppController(dataDirectory, resolved.OpenSettingsOnStart))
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
                        "ShadowTimer 启动失败：\r\n" + exception.Message + "\r\n\r\n详细信息已写入配置目录下的 error.log。",
                        "ShadowTimer",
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

        /// <summary>
        /// Chooses the settings directory. Explicit --data-dir and existing configs never
        /// prompt. Only when no config exists anywhere does the first-run dialog ask whether
        /// to use %APPDATA%\ShadowTimer or a settings.json beside the executable.
        /// </summary>
        private static ResolvedDataDirectory ResolveDataDirectory(string[] args)
        {
            var explicitDirectory = GetExplicitDataDirectory(args);
            if (!string.IsNullOrWhiteSpace(explicitDirectory))
            {
                return new ResolvedDataDirectory { DataDirectory = explicitDirectory, OpenSettingsOnStart = false };
            }

            var programDirectory = AppDomain.CurrentDomain.BaseDirectory;
            var appDataRoot = GetAppDataRoot();
            var appDataDirectory = ConfigLocationResolver.GetAppDataDirectory(appDataRoot);
            MigrateLegacySettings(appDataRoot, appDataDirectory);

            var existing = ConfigLocationResolver.FindExistingDataDirectory(
                appDataRoot,
                programDirectory,
                File.Exists(Path.Combine(programDirectory, "portable.flag")));
            if (existing != null)
            {
                return new ResolvedDataDirectory { DataDirectory = existing, OpenSettingsOnStart = false };
            }

            while (true)
            {
                ConfigLocationChoice choice;
                using (var dialog = new ConfigLocationDialog(appDataDirectory, programDirectory))
                {
                    var result = dialog.ShowDialog();
                    choice = result == DialogResult.OK ? dialog.Choice : ConfigLocationChoice.Exit;
                }

                if (choice == ConfigLocationChoice.Exit) return null;
                var selectedDirectory = choice == ConfigLocationChoice.AppData ? appDataDirectory : programDirectory;
                string error;
                if (ConfigLocationResolver.TryCreateInitialSettings(selectedDirectory, out error))
                {
                    return new ResolvedDataDirectory
                    {
                        DataDirectory = selectedDirectory,
                        OpenSettingsOnStart = true
                    };
                }

                MessageBox.Show(
                    "无法在该位置保存配置文件：\r\n" + selectedDirectory + "\r\n\r\n" + error
                    + "\r\n\r\n请改选 AppData，或将程序移动到有写入权限的目录后重试。",
                    "ShadowTimer",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }

        private static string GetExplicitDataDirectory(string[] args)
        {
            if (args == null) return null;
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
                        // Fall through to normal first-run/persisted location resolution.
                    }
                }
            }
            return null;
        }

        private static string GetAppDataRoot()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrWhiteSpace(appData))
            {
                appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }
            if (string.IsNullOrWhiteSpace(appData))
            {
                appData = AppDomain.CurrentDomain.BaseDirectory;
            }
            return appData;
        }

        /// <summary>
        /// Migrates the most recent legacy app-data folder first: the briefly misspelled
        /// ShandowTimer folder (v1.2/v1.3.0) wins over the older TimeClock folder when both
        /// exist. New settings are never overwritten and legacy folders stay untouched.
        /// </summary>
        internal static void MigrateLegacySettings(string appDataRoot, string newDataDirectory)
        {
            TryMigrateLegacySettings(Path.Combine(appDataRoot, "ShandowTimer"), newDataDirectory);
            TryMigrateLegacySettings(Path.Combine(appDataRoot, "TimeClock"), newDataDirectory);
        }

        /// <summary>
        /// One-way, best-effort copy from a legacy data folder. The new settings file is
        /// never overwritten if it already exists, and the legacy folder is left untouched
        /// so the user can roll back to an older build.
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
                return "Local\\ShadowTimer_" + hex;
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

        private sealed class ResolvedDataDirectory
        {
            public string DataDirectory { get; set; }
            public bool OpenSettingsOnStart { get; set; }
        }
    }
}
