using System;

namespace ShandowTimer.Core
{
    public enum ProjectionMode
    {
        Unknown,
        Single,
        Duplicate,
        Extended
    }

    public static class DisplayTopologyRules
    {
        /// <summary>
        /// Windows represents Clone as several active target paths driven by one source,
        /// and Extend as one active source per independent screen. PC-screen-only and
        /// second-screen-only both have a single source and need no secondary window.
        /// </summary>
        public static ProjectionMode Classify(int activeTargetCount, int distinctSourceCount)
        {
            if (activeTargetCount <= 0 || distinctSourceCount <= 0) return ProjectionMode.Unknown;
            if (distinctSourceCount > 1) return ProjectionMode.Extended;
            if (activeTargetCount > distinctSourceCount) return ProjectionMode.Duplicate;
            return ProjectionMode.Single;
        }
    }
}
