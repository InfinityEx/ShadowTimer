using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using ShadowTimer.Core;

namespace ShadowTimer.Services
{
    public sealed class SettingsStore
    {
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024 };

        public SettingsStore(string dataDirectory)
        {
            DataDirectory = dataDirectory;
            SettingsPath = Path.Combine(dataDirectory, "settings.json");
        }

        public string DataDirectory { get; private set; }
        public string SettingsPath { get; private set; }

        public AppSettings Load(out bool isFirstRun)
        {
            isFirstRun = !File.Exists(SettingsPath);
            if (isFirstRun) return new AppSettings().Normalize();

            try
            {
                var json = File.ReadAllText(SettingsPath, Encoding.UTF8);
                var loaded = _serializer.Deserialize<AppSettings>(json);
                if (loaded == null) throw new InvalidDataException("配置文件为空。");
                var normalized = loaded.Normalize();
                HotkeyCatalog.UpgradeLegacyBareDefaults(normalized);
                return normalized;
            }
            catch
            {
                TryBackupBrokenFile();
                return new AppSettings().Normalize();
            }
        }

        public void Save(AppSettings settings)
        {
            Directory.CreateDirectory(DataDirectory);
            var json = _serializer.Serialize(settings);
            var tempPath = SettingsPath + ".tmp";
            var backupPath = SettingsPath + ".bak";
            File.WriteAllText(tempPath, json, new UTF8Encoding(false));

            try
            {
                if (File.Exists(SettingsPath))
                {
                    File.Replace(tempPath, SettingsPath, backupPath, true);
                }
                else
                {
                    File.Move(tempPath, SettingsPath);
                }
            }
            catch (IOException)
            {
                File.Copy(tempPath, SettingsPath, true);
                File.Delete(tempPath);
            }
            catch (UnauthorizedAccessException)
            {
                File.Copy(tempPath, SettingsPath, true);
                File.Delete(tempPath);
            }
        }

        private void TryBackupBrokenFile()
        {
            try
            {
                var backup = SettingsPath + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(SettingsPath, backup, true);
            }
            catch
            {
                // A broken optional config must never prevent the timer from starting.
            }
        }
    }
}
