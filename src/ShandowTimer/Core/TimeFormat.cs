using System;

namespace ShandowTimer.Core
{
    public enum TimerPhase
    {
        Idle,
        Running,
        Paused,
        Finished
    }

    public static class TimeFormat
    {
        public const int MaxDurationSeconds = 23 * 60 * 60 + 59 * 60 + 59;

        /// <summary>Formats a remaining time as mm:ss, or h:mm:ss from one hour upward.</summary>
        public static string Clock(int seconds)
        {
            seconds = Math.Max(0, Math.Min(MaxDurationSeconds, seconds));
            if (seconds >= 3600)
            {
                return string.Format("{0}:{1:00}:{2:00}", seconds / 3600, (seconds % 3600) / 60, seconds % 60);
            }

            return string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
        }

        /// <summary>Returns a wide sample so the timer window never changes size as digits tick down.</summary>
        public static string WidestSample(int durationSeconds)
        {
            return durationSeconds >= 3600 ? "88:88:88" : "88:88";
        }

        public static string PhaseLabel(TimerPhase phase)
        {
            switch (phase)
            {
                case TimerPhase.Running: return "计时中";
                case TimerPhase.Paused: return "已暂停";
                case TimerPhase.Finished: return "时间到";
                default: return "待开始";
            }
        }

        public static string DurationDescription(int seconds)
        {
            var parts = new System.Collections.Generic.List<string>();
            var hours = seconds / 3600;
            var minutes = (seconds % 3600) / 60;
            var secs = seconds % 60;
            if (hours > 0) parts.Add(hours + " 小时");
            if (minutes > 0) parts.Add(minutes + " 分钟");
            if (secs > 0 || parts.Count == 0) parts.Add(secs + " 秒");
            return string.Join(" ", parts);
        }
    }
}
