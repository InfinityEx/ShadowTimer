using System;
using System.Runtime.InteropServices;

namespace ShandowTimer.Core
{
    /// <summary>
    /// Monotonic, UI-independent countdown state machine. The display is polled frequently;
    /// remaining time is derived from GetTickCount64 deadlines rather than accumulated
    /// message-loop ticks. GetTickCount64 is monotonic, independent of wall-clock changes,
    /// and keeps advancing while Windows is asleep, so neither UI load nor sleep makes the
    /// countdown drift.
    /// </summary>
    public sealed class TimerEngine
    {
        private int _durationSeconds;
        private long _remainingMilliseconds;
        private long _deadlineMilliseconds;
        private bool _finishEventPending;
        private long _finishedAtMilliseconds;

        public TimerEngine(int durationSeconds)
        {
            _durationSeconds = ClampDuration(durationSeconds);
            Reset();
        }

        public int DurationSeconds
        {
            get { return _durationSeconds; }
        }

        public TimerPhase Phase { get; private set; }

        /// <summary>Monotonic milliseconds since this countdown first entered Finished.</summary>
        public long FinishedElapsedMilliseconds
        {
            get
            {
                if (Phase != TimerPhase.Finished) return 0;
                var elapsed = NowMilliseconds() - _finishedAtMilliseconds;
                return elapsed > 0 ? elapsed : 0;
            }
        }

        public long RemainingMilliseconds
        {
            get
            {
                if (Phase == TimerPhase.Running)
                {
                    var left = _deadlineMilliseconds - NowMilliseconds();
                    return left > 0 ? left : 0;
                }

                return _remainingMilliseconds;
            }
        }

        public int RemainingSeconds
        {
            get
            {
                var milliseconds = RemainingMilliseconds;
                if (milliseconds <= 0) return 0;
                var seconds = (milliseconds + 999) / 1000;
                return (int)Math.Min(TimeFormat.MaxDurationSeconds, seconds);
            }
        }

        public void Configure(int durationSeconds)
        {
            _durationSeconds = ClampDuration(durationSeconds);
            Reset();
        }

        public void ToggleStartPause()
        {
            if (Phase == TimerPhase.Running)
            {
                Pause();
                return;
            }

            if (Phase == TimerPhase.Finished || _remainingMilliseconds <= 0)
            {
                _remainingMilliseconds = SecondsToMilliseconds(_durationSeconds);
            }

            _finishEventPending = false;
            _finishedAtMilliseconds = 0;
            _deadlineMilliseconds = NowMilliseconds() + _remainingMilliseconds;
            Phase = TimerPhase.Running;
        }

        public void Pause()
        {
            if (Phase != TimerPhase.Running) return;
            var left = _deadlineMilliseconds - NowMilliseconds();
            if (left <= 0)
            {
                Finish();
                return;
            }

            _remainingMilliseconds = left;
            Phase = TimerPhase.Paused;
        }

        public void Reset()
        {
            _finishEventPending = false;
            _finishedAtMilliseconds = 0;
            _remainingMilliseconds = SecondsToMilliseconds(_durationSeconds);
            _deadlineMilliseconds = 0;
            Phase = TimerPhase.Idle;
        }

        /// <summary>Call often from the UI loop. Returns true only for the transition to Finished.</summary>
        public bool Poll()
        {
            if (Phase == TimerPhase.Running && _deadlineMilliseconds <= NowMilliseconds())
            {
                Finish();
                return true;
            }

            return false;
        }

        public bool ConsumeFinishedEvent()
        {
            if (!_finishEventPending) return false;
            _finishEventPending = false;
            return true;
        }

        /// <summary>Extends the current countdown without changing its reset duration.</summary>
        public void AddSeconds(int seconds)
        {
            if (seconds <= 0) return;
            var addMilliseconds = SecondsToMilliseconds(seconds);
            var maxMilliseconds = SecondsToMilliseconds(TimeFormat.MaxDurationSeconds);

            if (Phase == TimerPhase.Running)
            {
                var now = NowMilliseconds();
                var left = _deadlineMilliseconds - now;
                if (left < 0) left = 0;
                var newLeft = Math.Min(maxMilliseconds, left + addMilliseconds);
                _deadlineMilliseconds = now + newLeft;
                _finishEventPending = false;
                return;
            }

            _remainingMilliseconds = Math.Min(maxMilliseconds, _remainingMilliseconds + addMilliseconds);
            if (Phase == TimerPhase.Finished)
            {
                Phase = TimerPhase.Idle;
                _finishedAtMilliseconds = 0;
            }
            _finishEventPending = false;
        }

        private void Finish()
        {
            _remainingMilliseconds = 0;
            _deadlineMilliseconds = 0;
            Phase = TimerPhase.Finished;
            _finishedAtMilliseconds = NowMilliseconds();
            _finishEventPending = true;
        }

        private static long SecondsToMilliseconds(int seconds)
        {
            return (long)seconds * 1000L;
        }

        private static long NowMilliseconds()
        {
            return (long)GetTickCount64();
        }

        private static int ClampDuration(int seconds)
        {
            return Math.Max(1, Math.Min(TimeFormat.MaxDurationSeconds, seconds));
        }

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();
    }
}
