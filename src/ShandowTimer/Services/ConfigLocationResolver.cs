using System;
using System.IO;
using ShandowTimer.Core;

namespace ShandowTimer.Services
{
    /// <summary>
    /// Resolves where settings live without touching the UI: a local settings.json beside
    /// the exe (chosen on first run) wins, then legacy portable data\, an explicit
    /// portable.flag, and finally the per-user %APPDATA%\ShandowTimer folder.
    /// </summary>
    internal static class ConfigLocationResolver
    {
        public static string GetAppDataDirectory(string appDataRoot)
        {
            return Path.Combine(NormalizeDirectory(appDataRoot), "ShandowTimer");
        }

        public static string GetPortableDataDirectory(string programDirectory)
        {
            return Path.Combine(NormalizeDirectory(programDirectory), "data");
        }

        /// <summary>Returns the existing settings directory, or null when first-run choice is needed.</summary>
        public static string FindExistingDataDirectory(string appDataRoot, string programDirectory, bool portableFlagExists)
        {
            var programRoot = NormalizeDirectory(programDirectory);
            if (File.Exists(Path.Combine(programRoot, "settings.json"))) return programRoot;

            var legacyPortableDirectory = GetPortableDataDirectory(programRoot);
            if (File.Exists(Path.Combine(legacyPortableDirectory, "settings.json"))) return legacyPortableDirectory;
            if (portableFlagExists) return legacyPortableDirectory;

            var appDataDirectory = GetAppDataDirectory(appDataRoot);
            if (File.Exists(Path.Combine(appDataDirectory, "settings.json"))) return appDataDirectory;
            return null;
        }

        /// <summary>
        /// Writes default settings at the selected location. Returns false with a readable
        /// error if the directory is read-only (for example Program Files without rights).
        /// </summary>
        public static bool TryCreateInitialSettings(string directory, out string error)
        {
            try
            {
                var fullPath = NormalizeDirectory(directory);
                var store = new SettingsStore(fullPath);
                if (!File.Exists(store.SettingsPath))
                {
                    store.Save(new AppSettings().Normalize());
                }
                error = null;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.Message;
                return false;
            }
        }

        private static string NormalizeDirectory(string directory)
        {
            var fullPath = Path.GetFullPath(directory);
            var root = Path.GetPathRoot(fullPath);
            if (fullPath.Length > root.Length)
            {
                fullPath = fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            return fullPath;
        }
    }
}
