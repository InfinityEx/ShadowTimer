using System.Collections.Generic;
using ShandowTimer.Core;

namespace ShandowTimer.Services
{
    public sealed class DisplayTopologySnapshot
    {
        public ProjectionMode Mode { get; set; }
        public int ActiveTargets { get; set; }
        public int ActiveSources { get; set; }

        public bool SameAs(DisplayTopologySnapshot other)
        {
            return other != null && Mode == other.Mode && ActiveTargets == other.ActiveTargets && ActiveSources == other.ActiveSources;
        }
    }

    public static class DisplayTopologyService
    {
        private const uint QdcOnlyActivePaths = 0x00000002;
        private const uint PathActive = 0x00000001;
        private const int ErrorInsufficientBuffer = 122;

        /// <summary>
        /// Uses the Windows display topology API rather than screen count, because clone
        /// mode can expose two outputs mapped to the same desktop. Any native failure is
        /// reported as Unknown so the app fails safe (no secondary timers).
        /// </summary>
        public static DisplayTopologySnapshot Query()
        {
            try
            {
                for (var attempt = 0; attempt < 4; attempt++)
                {
                    uint pathCount;
                    uint modeCount;
                    var result = NativeMethods.GetDisplayConfigBufferSizes(QdcOnlyActivePaths, out pathCount, out modeCount);
                    if (result != 0) return new DisplayTopologySnapshot { Mode = ProjectionMode.Unknown };
                    if (pathCount == 0 || modeCount == 0) return new DisplayTopologySnapshot { Mode = ProjectionMode.Unknown };

                    var paths = new NativeMethods.DisplayConfigPathInfo[pathCount];
                    var modes = new NativeMethods.DisplayConfigModeInfo[modeCount];
                    result = NativeMethods.QueryDisplayConfig(
                        QdcOnlyActivePaths,
                        ref pathCount,
                        paths,
                        ref modeCount,
                        modes,
                        System.IntPtr.Zero);
                    if (result == ErrorInsufficientBuffer) continue;
                    if (result != 0) return new DisplayTopologySnapshot { Mode = ProjectionMode.Unknown };

                    var sources = new HashSet<string>();
                    var targets = new HashSet<string>();
                    for (var i = 0; i < pathCount; i++)
                    {
                        var path = paths[i];
                        if ((path.Flags & PathActive) == 0) continue;
                        if (path.TargetInfo.TargetAvailable == 0) continue;

                        var sourceAdapter = path.SourceInfo.AdapterId;
                        sources.Add(sourceAdapter.HighPart + ":" + sourceAdapter.LowPart + ":" + path.SourceInfo.Id);
                        var targetAdapter = path.TargetInfo.AdapterId;
                        targets.Add(targetAdapter.HighPart + ":" + targetAdapter.LowPart + ":" + path.TargetInfo.Id);
                    }

                    return new DisplayTopologySnapshot
                    {
                        ActiveSources = sources.Count,
                        ActiveTargets = targets.Count,
                        Mode = DisplayTopologyRules.Classify(targets.Count, sources.Count)
                    };
                }
            }
            catch
            {
                // Fall through to the safe default below.
            }

            return new DisplayTopologySnapshot { Mode = ProjectionMode.Unknown };
        }
    }
}
