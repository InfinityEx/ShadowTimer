using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using ShadowTimer.Core;
using ShadowTimer.Services;

namespace ShadowTimer.UI
{
    /// <summary>
    /// Owns the countdown, tray icon, anchor window and mirrored windows. All members run on
    /// the WinForms UI thread; display topology is sampled from a UI timer and reconciled
    /// against the actual active screens, so no screen index or resolution is hard-coded.
    /// </summary>
    public sealed class AppController : IDisposable
    {
        private readonly SettingsStore _store;
        private readonly Func<DisplayTopologySnapshot> _topologyProbe;
        private readonly Func<IReadOnlyList<DisplayInfo>> _screensProvider;
        private readonly Func<FullscreenPresentationSnapshot> _presentationProbe;
        private readonly AppSettings _settings;
        private readonly TimerEngine _engine;
        private readonly TimerForm _anchor;
        private readonly Dictionary<string, TimerForm> _clones = new Dictionary<string, TimerForm>(StringComparer.OrdinalIgnoreCase);
        private readonly NotifyIcon _notifyIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly HotkeyManager _hotkeys;
        private readonly Timer _uiTimer;
        private readonly Timer _startupTimer;
        private readonly Icon _trayIcon;
        private readonly bool _isFirstRun;

        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _toggleItem;
        private readonly ToolStripMenuItem _resetItem;
        private readonly ToolStripMenuItem _addMinuteItem;
        private readonly ToolStripMenuItem _preset5Item;
        private readonly ToolStripMenuItem _preset10Item;
        private readonly ToolStripMenuItem _visibleItem;
        private readonly ToolStripMenuItem _settingsItem;
        private readonly ToolStripMenuItem _exitItem;
        private readonly Font _menuRegularFont;
        private readonly Font _menuBoldFont;

        private DisplayTopologySnapshot _topology = new DisplayTopologySnapshot { Mode = ProjectionMode.Unknown };
        private long _lastTopologyPollTimestamp;
        private string _lastText = "";
        private TimerPhase _lastPhase = (TimerPhase)(-1);
        private bool _lastFinishMessageVisible;
        private bool _presentationFullscreen;
        private long _lastPresentationPollTimestamp;
        private FullscreenPresentationSnapshot _lastPresentationSnapshot = FullscreenPresentationSnapshot.Inactive();
        private bool _timerVisible = true;
        private bool _started;
        private bool _disposed;
        private bool _exiting;
        private SettingsForm _settingsForm;

        public AppController(string dataDirectory)
            : this(dataDirectory, false)
        {
        }

        public AppController(string dataDirectory, bool openSettingsOnStart)
            : this(dataDirectory, openSettingsOnStart, DisplayTopologyService.Query, DisplayInfo.FromActualScreens, FullscreenPresentationDetector.Detect)
        {
        }

        internal AppController(
            string dataDirectory,
            Func<DisplayTopologySnapshot> topologyProbe,
            Func<IReadOnlyList<DisplayInfo>> screensProvider,
            Func<FullscreenPresentationSnapshot> presentationProbe = null)
            : this(dataDirectory, false, topologyProbe, screensProvider, presentationProbe)
        {
        }

        private AppController(
            string dataDirectory,
            bool openSettingsOnStart,
            Func<DisplayTopologySnapshot> topologyProbe,
            Func<IReadOnlyList<DisplayInfo>> screensProvider,
            Func<FullscreenPresentationSnapshot> presentationProbe)
        {
            _topologyProbe = topologyProbe ?? throw new ArgumentNullException("topologyProbe");
            _screensProvider = screensProvider ?? throw new ArgumentNullException("screensProvider");
            _presentationProbe = presentationProbe ?? FullscreenPresentationDetector.Detect;
            _store = new SettingsStore(dataDirectory);
            bool firstRun;
            _settings = _store.Load(out firstRun).Normalize();
            _isFirstRun = firstRun || openSettingsOnStart;
            _engine = new TimerEngine(_settings.DurationSeconds);

            _anchor = new TimerForm(_settings, false);
            _anchor.SettingsRequested += delegate { OpenSettings(); };
            _anchor.ContextRequested += delegate { ShowTimerContextMenu(); };
            _anchor.DragCompleted += delegate { OnAnchorDragCompleted(); };

            _trayIcon = AppIcon.CreateIcon(32);
            _menuRegularFont = UiTheme.Font(9.5f);
            _menuBoldFont = UiTheme.Font(9.5f, FontStyle.Bold);
            _trayMenu = new ContextMenuStrip
            {
                Font = UiTheme.Font(9.5f),
                ShowImageMargin = false,
                ShowCheckMargin = true
            };
            _statusItem = new ToolStripMenuItem("剩余 05:00 · 待开始") { Enabled = false, Font = UiTheme.Font(9.5f, FontStyle.Bold) };
            _toggleItem = new ToolStripMenuItem("开始 / 继续");
            _resetItem = new ToolStripMenuItem("重置为设定时长");
            _addMinuteItem = new ToolStripMenuItem("延长 1 分钟");
            _preset5Item = new ToolStripMenuItem("重置为 5 分钟");
            _preset10Item = new ToolStripMenuItem("重置为 10 分钟");
            _visibleItem = new ToolStripMenuItem("隐藏计时器");
            _settingsItem = new ToolStripMenuItem("设置...");
            _exitItem = new ToolStripMenuItem("退出");

            _toggleItem.Click += delegate { HandleHotkeyAction(HotkeyAction.TogglePause); };
            _resetItem.Click += delegate { HandleHotkeyAction(HotkeyAction.Reset); };
            _addMinuteItem.Click += delegate { HandleHotkeyAction(HotkeyAction.AddMinute); };
            _preset5Item.Click += delegate { ApplyDurationPreset(5 * 60); };
            _preset10Item.Click += delegate { ApplyDurationPreset(10 * 60); };
            _visibleItem.Click += delegate { HandleHotkeyAction(HotkeyAction.ToggleVisible); };
            _settingsItem.Click += delegate { OpenSettings(); };
            _exitItem.Click += delegate { ExitApplication(); };

            _trayMenu.Items.AddRange(new ToolStripItem[]
            {
                _statusItem,
                new ToolStripSeparator(),
                _toggleItem,
                _resetItem,
                _addMinuteItem,
                new ToolStripSeparator(),
                _preset5Item,
                _preset10Item,
                new ToolStripSeparator(),
                _visibleItem,
                _settingsItem,
                new ToolStripSeparator(),
                _exitItem
            });
            _trayMenu.Opening += delegate { UpdateTrayMenu(); };

            _notifyIcon = new NotifyIcon
            {
                Icon = _trayIcon,
                Text = "ShadowTimer",
                ContextMenuStrip = _trayMenu,
                Visible = true
            };
            _notifyIcon.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) OpenSettings();
            };

            _hotkeys = new HotkeyManager(HandleHotkeyAction);
            _uiTimer = new Timer { Interval = 50 };
            _uiTimer.Tick += delegate { OnUiTick(); };
            _startupTimer = new Timer { Interval = 280 };
            _startupTimer.Tick += OnStartupTimerTick;

            UpdateTrayMenu();
        }

        public event EventHandler ExitRequested;

        public void Start()
        {
            if (_started) return;
            _started = true;

            // Restore the last visible anchor position. With no saved position, start at
            // the top-right of the primary desktop with a comfortable edge margin.
            EnsureAnchorOnScreen();
            RefreshTopology(true, false);
            UpdateTimerUi(true);
            ReconcileTopology();

            _anchor.Show();
            _anchor.RefreshLayeredSurface();

            var hotkeyErrors = _hotkeys.RegisterAll(_settings);
            _lastHotkeyErrors = hotkeyErrors;
            if (_settings.StartWithWindows)
            {
                try
                {
                    StartupManager.SetEnabled(true);
                }
                catch (Exception exception)
                {
                    Log("启动项更新失败：" + exception.Message);
                    _startupWarnings.Add("启动项更新失败：" + exception.Message);
                }
            }

            _uiTimer.Start();
            PollPresentationFullscreen(true);
            _startupTimer.Start();
        }

        private List<string> _lastHotkeyErrors = new List<string>();
        private readonly List<string> _startupWarnings = new List<string>();

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _uiTimer.Stop();
            _startupTimer.Stop();
            _uiTimer.Dispose();
            _startupTimer.Dispose();

            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.SuppressClosePromptAndClose();
                _settingsForm = null;
            }

            DestroyAllClones();
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Icon = null;
                _notifyIcon.Dispose();
            }

            _hotkeys.Dispose();
            _trayMenu.Dispose();
            if (_trayIcon != null) _trayIcon.Dispose();
            if (_anchor != null && !_anchor.IsDisposed) _anchor.Dispose();
        }

        private void ExitApplication()
        {
            if (_exiting) return;
            _exiting = true;
            _uiTimer.Stop();
            _startupTimer.Stop();
            var handler = ExitRequested;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void OnStartupTimerTick(object sender, EventArgs e)
        {
            _startupTimer.Stop();
            if (_exiting) return;

            if (_lastHotkeyErrors.Count > 0)
            {
                ShowTrayWarning("部分快捷键未生效", string.Join("；", _lastHotkeyErrors));
            }
            else if (_startupWarnings.Count > 0)
            {
                ShowTrayWarning("启动项未更新", string.Join("；", _startupWarnings));
            }

            if (_isFirstRun)
            {
                OpenSettings();
            }
        }

        private void OnUiTick()
        {
            if (_exiting || _disposed) return;
            _engine.Poll();
            UpdateTimerUi(false);
            RefreshTopology(false, true);
            PollPresentationFullscreen(false);
        }

        private void UpdateTimerUi(bool force)
        {
            if (_exiting || _disposed) return;
            _engine.Poll();
            var phase = _engine.Phase;
            var showFinishMessage = ShouldShowFinishMessage();
            var text = showFinishMessage ? _settings.FinishMessageText : TimeFormat.Clock(_engine.RemainingSeconds);
            var changed = force
                          || text != _lastText
                          || phase != _lastPhase
                          || showFinishMessage != _lastFinishMessageVisible;

            if (changed)
            {
                _lastText = text;
                _lastPhase = phase;
                _lastFinishMessageVisible = showFinishMessage;
                var metricsChanged = _anchor.SetDisplay(text, phase, showFinishMessage);
                foreach (var clone in _clones.Values) metricsChanged |= clone.SetDisplay(text, phase, showFinishMessage);
                if (metricsChanged)
                {
                    // Hour fields, wrapped finish messages or a restored compact card all
                    // change window metrics; keep every timer inside its working area.
                    EnsureAnchorOnScreen();
                    RepositionClones();
                }
                UpdateTrayStatus(text, phase);
                UpdateTrayMenu();
            }

            // Completion is deliberately silent. Do not call SystemSounds or show a
            // notification balloon here: either can produce an audible chime. The visual
            // finish message (or 00:00) is the completion signal; sound is deferred.
            _engine.ConsumeFinishedEvent();
        }

        private bool ShouldShowFinishMessage()
        {
            if (_engine.Phase != TimerPhase.Finished) return false;
            if (!_settings.FinishMessageEnabled || string.IsNullOrWhiteSpace(_settings.FinishMessageText)) return false;
            if (_settings.FinishMessagePersistent) return true;
            var durationMilliseconds = (long)Math.Max(1, _settings.FinishMessageDurationSeconds) * 1000L;
            return _engine.FinishedElapsedMilliseconds < durationMilliseconds;
        }

        private void HandleHotkeyAction(HotkeyAction action)
        {
            if (_exiting || _disposed) return;
            try
            {
                switch (action)
                {
                    case HotkeyAction.TogglePause:
                        _engine.ToggleStartPause();
                        break;
                    case HotkeyAction.Reset:
                        _engine.Reset();
                        break;
                    case HotkeyAction.ToggleVisible:
                        ToggleTimerVisibility();
                        break;
                    case HotkeyAction.AddMinute:
                        _engine.AddSeconds(60);
                        break;
                }
                UpdateTimerUi(true);
            }
            catch (Exception exception)
            {
                Log("快捷键处理失败：" + exception);
            }
        }

        private void ToggleTimerVisibility()
        {
            _timerVisible = !_timerVisible;
            if (_timerVisible)
            {
                _anchor.Show();
                _anchor.RefreshLayeredSurface();
                RefreshTopology(true, false);
                ReconcileTopology();
            }
            else
            {
                _anchor.Hide();
                DestroyAllClones();
                UpdateTrayMenu();
            }
        }

        private void ApplyDurationPreset(int seconds)
        {
            if (_exiting || _disposed) return;
            seconds = Math.Max(1, Math.Min(TimeFormat.MaxDurationSeconds, seconds));
            if (_settings.DurationSeconds != seconds)
            {
                _settings.DurationSeconds = seconds;
                _engine.Configure(seconds);
                ApplySettingsToForms();
                EnsureAnchorOnScreen();
                RefreshTopology(true, false);
                ReconcileTopology();
                UpdateTimerUi(true);
                if (_settingsForm != null && !_settingsForm.IsDisposed) _settingsForm.SyncDurationFromExternal(seconds);
                SaveQuietly();
            }
            else
            {
                // Clicking the preset that is already configured must still reset a
                // running, paused or finished countdown back to that full duration.
                _engine.Reset();
                UpdateTimerUi(true);
            }
        }

        private void ApplySettingsToForms()
        {
            _anchor.ApplySettings(_settings);
            foreach (var clone in _clones.Values.ToList()) clone.ApplySettings(_settings);
        }

        /// <summary>
        /// Validates were already done by the dialog; this method makes the candidate live,
        /// re-registers hotkeys, reconciles displays, and reports non-fatal warnings.
        /// </summary>
        public List<string> ApplySettings(AppSettings candidate)
        {
            var warnings = new List<string>();
            if (candidate == null) return warnings;

            candidate.AnchorDeviceName = _settings.AnchorDeviceName;
            candidate.AnchorOffsetX = _settings.AnchorOffsetX;
            candidate.AnchorOffsetY = _settings.AnchorOffsetY;
            candidate.Normalize();

            var durationChanged = candidate.DurationSeconds != _settings.DurationSeconds;
            var startupChanged = candidate.StartWithWindows != _settings.StartWithWindows;
            var updated = candidate.Clone();
            CopySettings(updated, _settings);

            if (durationChanged)
            {
                _engine.Configure(_settings.DurationSeconds);
            }

            _lastHotkeyErrors = _hotkeys.RegisterAll(_settings);
            warnings.AddRange(_lastHotkeyErrors);

            if (startupChanged || _settings.StartWithWindows)
            {
                try
                {
                    StartupManager.SetEnabled(_settings.StartWithWindows);
                }
                catch (Exception exception)
                {
                    warnings.Add("开机启动设置未生效：" + exception.Message);
                    Log("开机启动设置失败：" + exception.Message);
                }
            }

            ApplySettingsToForms();
            EnsureAnchorOnScreen();
            RefreshTopology(true, false);
            ReconcileTopology();
            UpdateTimerUi(true);

            try
            {
                _store.Save(_settings);
            }
            catch (Exception exception)
            {
                warnings.Add("设置已在本次运行中生效，但无法保存：" + exception.Message);
                Log("保存设置失败：" + exception.Message);
            }

            return warnings;
        }

        private static void CopySettings(AppSettings source, AppSettings target)
        {
            target.DurationSeconds = source.DurationSeconds;
            target.BackgroundColor = source.BackgroundColor;
            target.TextColor = source.TextColor;
            target.OutlineColor = source.OutlineColor;
            target.OutlineThickness = source.OutlineThickness;
            target.FontSize = source.FontSize;
            target.OpacityPercent = source.OpacityPercent;
            target.BackgroundOpacityPercent = source.BackgroundOpacityPercent;
            target.FinishMessageEnabled = source.FinishMessageEnabled;
            target.FinishMessageText = source.FinishMessageText;
            target.FinishMessageDurationSeconds = source.FinishMessageDurationSeconds;
            target.FinishMessagePersistent = source.FinishMessagePersistent;
            target.FinishMessageTextColor = source.FinishMessageTextColor;
            target.FinishMessageOutlineColor = source.FinishMessageOutlineColor;
            target.FinishMessageOutlineThickness = source.FinishMessageOutlineThickness;
            target.FinishMessageFontSize = source.FinishMessageFontSize;
            target.TopMost = source.TopMost;
            target.AutoMirrorInExtended = source.AutoMirrorInExtended;
            target.AutoStartInPresentationFullscreen = source.AutoStartInPresentationFullscreen;
            target.StartWithWindows = source.StartWithWindows;
            target.AnchorDeviceName = source.AnchorDeviceName;
            target.AnchorOffsetX = source.AnchorOffsetX;
            target.AnchorOffsetY = source.AnchorOffsetY;
            target.HotkeyTogglePause = source.HotkeyTogglePause != null ? source.HotkeyTogglePause.Clone() : null;
            target.HotkeyReset = source.HotkeyReset != null ? source.HotkeyReset.Clone() : null;
            target.HotkeyToggleVisible = source.HotkeyToggleVisible != null ? source.HotkeyToggleVisible.Clone() : null;
            target.HotkeyAddMinute = source.HotkeyAddMinute != null ? source.HotkeyAddMinute.Clone() : null;
        }

        private void SaveQuietly()
        {
            try
            {
                _store.Save(_settings);
            }
            catch (Exception exception)
            {
                Log("保存设置失败：" + exception.Message);
            }
        }

        private void OpenSettings()
        {
            if (_exiting || _disposed) return;
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                _settingsForm.Show();
                _settingsForm.Activate();
                _settingsForm.BringToFront();
                return;
            }

            _settingsForm = new SettingsForm(_settings.Clone(), ApplySettings, GetDisplayStatusText, GetPresentationStatusText);
            _settingsForm.FormClosed += delegate
            {
                _settingsForm = null;
            };
            _settingsForm.Show();
            _settingsForm.Activate();
        }

        private void ShowTimerContextMenu()
        {
            UpdateTrayMenu();
            _trayMenu.Show(Cursor.Position);
        }

        private string GetDisplayStatusText()
        {
            string modeText;
            switch (_topology.Mode)
            {
                case ProjectionMode.Extended:
                    if (!_settings.AutoMirrorInExtended)
                        modeText = "当前投影模式：扩展 · 自动同步已关闭";
                    else if (!_timerVisible)
                        modeText = "当前投影模式：扩展 · 主计时器已隐藏";
                    else
                        modeText = "当前投影模式：扩展 · 已在 " + _clones.Count + " 个其他屏幕同步";
                    break;
                case ProjectionMode.Duplicate:
                    modeText = "当前投影模式：复制 · 不创建副屏计时器";
                    break;
                case ProjectionMode.Single:
                    modeText = "当前投影模式：单屏 · 无需创建副屏计时器";
                    break;
                default:
                    modeText = "当前投影模式：未识别 · 不创建副屏计时器";
                    break;
            }

            return modeText;
        }

        private void RefreshTopology(bool force, bool reconcile)
        {
            if (_exiting || _disposed) return;
            var now = Stopwatch.GetTimestamp();
            var interval = (long)(Stopwatch.Frequency * 0.75);
            if (!force && _lastTopologyPollTimestamp != 0 && now - _lastTopologyPollTimestamp < interval) return;
            _lastTopologyPollTimestamp = now;

            var next = _topologyProbe() ?? new DisplayTopologySnapshot { Mode = ProjectionMode.Unknown };
            var changed = !_topology.SameAs(next);
            if (changed)
            {
                _topology = next;
                if (reconcile) ReconcileTopology();
            }
        }

        /// <summary>
        /// Samples whether a supported presentation app currently has a fullscreen
        /// slideshow window. The feature acts only on transitions: entering fullscreen
        /// starts/resumes a non-running timer, and leaving fullscreen pauses a running
        /// timer. A manual reset/pause while still fullscreen is never undone until the
        /// next fullscreen entry, so the user remains in control.
        /// </summary>
        private void PollPresentationFullscreen(bool force)
        {
            if (_exiting || _disposed) return;
            var now = Stopwatch.GetTimestamp();
            var interval = (long)(Stopwatch.Frequency * 0.35);
            if (!force && _lastPresentationPollTimestamp != 0 && now - _lastPresentationPollTimestamp < interval) return;
            _lastPresentationPollTimestamp = now;

            FullscreenPresentationSnapshot snapshot;
            try
            {
                snapshot = _presentationProbe();
            }
            catch
            {
                snapshot = null;
            }
            if (snapshot == null || !snapshot.IsKnown) return;

            var changed = snapshot.IsActive != _presentationFullscreen;
            _presentationFullscreen = snapshot.IsActive;
            _lastPresentationSnapshot = snapshot;
            if (!_settings.AutoStartInPresentationFullscreen || !changed) return;

            if (snapshot.IsActive)
            {
                if (_engine.Phase != TimerPhase.Running)
                {
                    _engine.ToggleStartPause();
                    UpdateTimerUi(true);
                }
            }
            else if (_engine.Phase == TimerPhase.Running)
            {
                _engine.Pause();
                UpdateTimerUi(true);
            }
        }

        private string GetPresentationStatusText()
        {
            var activeApp = _lastPresentationSnapshot != null && _lastPresentationSnapshot.IsActive
                ? _lastPresentationSnapshot.ApplicationName
                : "";
            if (!_settings.AutoStartInPresentationFullscreen)
            {
                return string.IsNullOrEmpty(activeApp)
                    ? "演示全屏自动计时：已关闭"
                    : "演示全屏自动计时：已关闭（当前检测到 " + activeApp + " 全屏）";
            }
            return string.IsNullOrEmpty(activeApp)
                ? "当前状态：未检测到演示全屏"
                : "当前状态：检测到 " + activeApp + " 全屏";
        }

        private IReadOnlyList<DisplayInfo> Screens()
        {
            return _screensProvider();
        }

        private DisplayInfo GetAnchorScreen()
        {
            var screens = Screens();
            var saved = screens.FirstOrDefault(s => string.Equals(s.DeviceName, _settings.AnchorDeviceName, StringComparison.OrdinalIgnoreCase));
            return saved ?? (screens.FirstOrDefault(s => s.Primary) ?? screens[0]);
        }

        private DisplayInfo FindScreenForPoint(Point point)
        {
            var screens = Screens();
            var direct = screens.FirstOrDefault(s => s.Bounds.Contains(point));
            if (direct != null) return direct;

            DisplayInfo nearest = screens[0];
            double nearestDistance = double.MaxValue;
            foreach (var screen in screens)
            {
                var nearestX = Math.Max(screen.Bounds.Left, Math.Min(point.X, screen.Bounds.Right - 1));
                var nearestY = Math.Max(screen.Bounds.Top, Math.Min(point.Y, screen.Bounds.Bottom - 1));
                var dx = (double)point.X - nearestX;
                var dy = (double)point.Y - nearestY;
                var distance = dx * dx + dy * dy;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = screen;
                }
            }
            return nearest;
        }

        private void EnsureAnchorOnScreen()
        {
            var screen = GetAnchorScreen();
            var workingArea = screen.WorkingArea;
            var offsetX = _settings.AnchorOffsetX;
            var offsetY = _settings.AnchorOffsetY;
            if (offsetX < 0 || offsetY < 0)
            {
                offsetX = Math.Max(24, workingArea.Width - _anchor.Width - 40);
                offsetY = 36;
            }

            var location = WindowPlacement.PlaceInWorkingArea(offsetX, offsetY, _anchor.Size, workingArea);
            _anchor.Location = location;
            var actual = WindowPlacement.RelativeOffset(new Rectangle(location, _anchor.Size), workingArea);
            var dirty = !string.Equals(_settings.AnchorDeviceName, screen.DeviceName, StringComparison.OrdinalIgnoreCase)
                        || _settings.AnchorOffsetX != actual.X
                        || _settings.AnchorOffsetY != actual.Y;
            if (dirty)
            {
                _settings.AnchorDeviceName = screen.DeviceName;
                _settings.AnchorOffsetX = actual.X;
                _settings.AnchorOffsetY = actual.Y;
                SaveQuietly();
            }
        }

        private void OnAnchorDragCompleted()
        {
            var center = new Point(_anchor.Left + _anchor.Width / 2, _anchor.Top + _anchor.Height / 2);
            var screen = FindScreenForPoint(center);
            var workingArea = screen.WorkingArea;
            var clamped = WindowPlacement.ClampIntoWorkingArea(_anchor.Bounds, workingArea);
            _anchor.Location = clamped.Location;
            var offset = WindowPlacement.RelativeOffset(clamped, workingArea);
            _settings.AnchorDeviceName = screen.DeviceName;
            _settings.AnchorOffsetX = offset.X;
            _settings.AnchorOffsetY = offset.Y;
            SaveQuietly();
            RefreshTopology(true, false);
            ReconcileTopology();
            UpdateTrayMenu();
        }

        private void ReconcileTopology()
        {
            if (_exiting || _disposed) return;
            EnsureAnchorOnScreen();

            var screens = Screens();
            var anchorName = _settings.AnchorDeviceName;
            var shouldMirror = _timerVisible
                               && _settings.AutoMirrorInExtended
                               && _topology.Mode == ProjectionMode.Extended;

            if (!shouldMirror)
            {
                DestroyAllClones();
                UpdateTrayMenu();
                return;
            }

            var wanted = screens
                .Where(s => !string.Equals(s.DeviceName, anchorName, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var wantedNames = new HashSet<string>(wanted.Select(s => s.DeviceName), StringComparer.OrdinalIgnoreCase);

            foreach (var name in _clones.Keys.ToList())
            {
                if (!wantedNames.Contains(name)) DestroyClone(name);
            }

            foreach (var screen in wanted)
            {
                TimerForm clone;
                if (!_clones.TryGetValue(screen.DeviceName, out clone))
                {
                    clone = new TimerForm(_settings, true);
                    _clones[screen.DeviceName] = clone;
                }

                clone.ApplySettings(_settings);
                clone.SetDisplay(_lastText, _lastPhase, _lastFinishMessageVisible);
                clone.Location = WindowPlacement.PlaceInWorkingArea(
                    _settings.AnchorOffsetX,
                    _settings.AnchorOffsetY,
                    clone.Size,
                    screen.WorkingArea);
                if (!clone.Visible)
                {
                    clone.Show();
                    clone.RefreshLayeredSurface();
                }
            }

            UpdateTrayMenu();
        }

        private void RepositionClones()
        {
            if (_clones.Count == 0) return;
            foreach (var pair in _clones)
            {
                var screen = Screens().FirstOrDefault(s => string.Equals(s.DeviceName, pair.Key, StringComparison.OrdinalIgnoreCase));
                if (screen == null) continue;
                pair.Value.Location = WindowPlacement.PlaceInWorkingArea(
                    _settings.AnchorOffsetX,
                    _settings.AnchorOffsetY,
                    pair.Value.Size,
                    screen.WorkingArea);
            }
        }

        private void DestroyClone(string deviceName)
        {
            TimerForm clone;
            if (!_clones.TryGetValue(deviceName, out clone)) return;
            _clones.Remove(deviceName);
            if (!clone.IsDisposed)
            {
                clone.Hide();
                clone.Close();
                clone.Dispose();
            }
        }

        private void DestroyAllClones()
        {
            foreach (var name in _clones.Keys.ToList()) DestroyClone(name);
        }

        private void UpdateTrayStatus(string text, TimerPhase phase)
        {
            var status = phase == TimerPhase.Finished
                ? "时间到"
                : "剩余 " + text + " · " + TimeFormat.PhaseLabel(phase);
            _notifyIcon.Text = LimitTooltip("ShadowTimer · " + status);
        }

        private void UpdateTrayMenu()
        {
            if (_trayMenu == null || _trayMenu.IsDisposed) return;
            var text = TimeFormat.Clock(_engine.RemainingSeconds);
            var phase = _engine.Phase;
            _statusItem.Text = phase == TimerPhase.Finished ? "时间到" : "剩余 " + text + " · " + TimeFormat.PhaseLabel(phase);
            _toggleItem.Text = phase == TimerPhase.Running ? "暂停" : (phase == TimerPhase.Finished ? "重新开始" : (phase == TimerPhase.Paused ? "继续" : "开始"));
            SetShortcut(_toggleItem, HotkeyAction.TogglePause);
            SetShortcut(_resetItem, HotkeyAction.Reset);
            SetShortcut(_addMinuteItem, HotkeyAction.AddMinute);
            SetShortcut(_visibleItem, HotkeyAction.ToggleVisible);
            _visibleItem.Checked = _timerVisible;
            _visibleItem.Text = _timerVisible ? "隐藏计时器" : "显示计时器";
            _preset5Item.Font = _engine.DurationSeconds == 300 ? _menuBoldFont : _menuRegularFont;
            _preset10Item.Font = _engine.DurationSeconds == 600 ? _menuBoldFont : _menuRegularFont;
        }

        private void SetShortcut(ToolStripMenuItem item, HotkeyAction action)
        {
            item.ShowShortcutKeys = true;
            item.ShortcutKeyDisplayString = HotkeyCatalog.Format(HotkeyCatalog.Get(_settings, action));
        }

        private void ShowTrayWarning(string title, string message)
        {
            try
            {
                _notifyIcon.ShowBalloonTip(5000, title, message, ToolTipIcon.Warning);
            }
            catch
            {
            }
        }

        private static string LimitTooltip(string text)
        {
            return text.Length <= 127 ? text : text.Substring(0, 124) + "...";
        }

        private void Log(string message)
        {
            try
            {
                Directory.CreateDirectory(_store.DataDirectory);
                File.AppendAllText(
                    Path.Combine(_store.DataDirectory, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
            }
            catch
            {
            }
        }
    }
}
