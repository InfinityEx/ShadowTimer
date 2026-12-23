using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using ShadowTimer.Core;
using ShadowTimer.Services;
using ShadowTimer.UI;

namespace ShadowTimer.Tests
{
    internal static class Program
    {
        private static int _passed;
        private static int _failed;

        [STAThread]
        private static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            if (args != null && args.Length > 0 && args[0] == "--detect-presentation")
            {
                var snapshot = FullscreenPresentationDetector.Detect();
                Console.WriteLine((snapshot.IsKnown ? "known" : "unknown") + "|" + (snapshot.IsActive ? "active" : "inactive") + "|" + snapshot.ProcessName + "|" + snapshot.ApplicationName + "|" + snapshot.WindowTitle);
                return 0;
            }

            Test("Time formatting supports minutes and hours", delegate
            {
                Equal("00:00", TimeFormat.Clock(0));
                Equal("00:01", TimeFormat.Clock(1));
                Equal("05:00", TimeFormat.Clock(300));
                Equal("59:59", TimeFormat.Clock(3599));
                Equal("1:00:00", TimeFormat.Clock(3600));
                Equal("23:59:59", TimeFormat.Clock(86399));
                Equal("00:00", TimeFormat.Clock(-10));
                Equal("88:88", TimeFormat.WidestSample(300));
                Equal("88:88:88", TimeFormat.WidestSample(3600));
            });

            Test("Countdown starts idle and pauses/resumes without drift", delegate
            {
                var engine = new TimerEngine(300);
                Equal(300, engine.RemainingSeconds);
                Equal(TimerPhase.Idle, engine.Phase);
                engine.ToggleStartPause();
                Equal(TimerPhase.Running, engine.Phase);
                Thread.Sleep(1120);
                Equal(299, engine.RemainingSeconds);
                engine.ToggleStartPause();
                Equal(TimerPhase.Paused, engine.Phase);
                var paused = engine.RemainingSeconds;
                Thread.Sleep(250);
                Equal(paused, engine.RemainingSeconds);
                engine.ToggleStartPause();
                Thread.Sleep(160);
                Equal(299, engine.RemainingSeconds);
                engine.Reset();
                Equal(300, engine.RemainingSeconds);
                Equal(TimerPhase.Idle, engine.Phase);
            });

            Test("Countdown reaches zero, flags finish once, and restarts", delegate
            {
                var engine = new TimerEngine(1);
                engine.ToggleStartPause();
                Thread.Sleep(1120);
                True(engine.Poll(), "Poll should observe the transition to finished.");
                Equal(0, engine.RemainingSeconds);
                Equal(TimerPhase.Finished, engine.Phase);
                True(engine.ConsumeFinishedEvent(), "Finished event should be pending once.");
                False(engine.ConsumeFinishedEvent(), "Finished event should only be delivered once.");
                False(engine.Poll(), "Subsequent polls stay finished without a new event.");
                engine.ToggleStartPause();
                Equal(TimerPhase.Running, engine.Phase);
                True(engine.RemainingSeconds >= 1, "Restart from finished should use the configured duration.");
                engine.Reset();
            });

            Test("Configure resets duration; AddSeconds extends without changing reset duration", delegate
            {
                var engine = new TimerEngine(300);
                engine.Configure(600);
                Equal(600, engine.DurationSeconds);
                Equal(600, engine.RemainingSeconds);
                Equal(TimerPhase.Idle, engine.Phase);
                engine.AddSeconds(60);
                Equal(660, engine.RemainingSeconds);
                engine.ToggleStartPause();
                engine.AddSeconds(60);
                Thread.Sleep(1100);
                Equal(719, engine.RemainingSeconds);
                engine.ToggleStartPause();
                Equal(TimerPhase.Paused, engine.Phase);
                engine.Reset();
                Equal(600, engine.RemainingSeconds);
            });

            Test("Add one minute after finishing gives a fresh one-minute countdown", delegate
            {
                var engine = new TimerEngine(1);
                engine.ToggleStartPause();
                Thread.Sleep(1120);
                engine.Poll();
                Equal(TimerPhase.Finished, engine.Phase);
                engine.ConsumeFinishedEvent();
                engine.AddSeconds(60);
                Equal(TimerPhase.Idle, engine.Phase);
                Equal(60, engine.RemainingSeconds);
                Equal(1, engine.DurationSeconds);
                engine.Reset();
                Equal(1, engine.RemainingSeconds);
            });

            Test("Display topology classification covers single, clone and extend", delegate
            {
                Equal(ProjectionMode.Unknown, DisplayTopologyRules.Classify(0, 0));
                Equal(ProjectionMode.Single, DisplayTopologyRules.Classify(1, 1));
                Equal(ProjectionMode.Duplicate, DisplayTopologyRules.Classify(2, 1));
                Equal(ProjectionMode.Duplicate, DisplayTopologyRules.Classify(3, 1));
                Equal(ProjectionMode.Extended, DisplayTopologyRules.Classify(2, 2));
                Equal(ProjectionMode.Extended, DisplayTopologyRules.Classify(3, 3));
            });

            Test("Mirrored placement reproduces the offset and clamps to each screen", delegate
            {
                var primary = new Rectangle(0, 0, 1920, 1040);
                var secondary = new Rectangle(1920, 0, 1280, 720);
                var size = new Size(420, 160);
                var anchor = WindowPlacement.PlaceInWorkingArea(1450, 30, size, primary);
                Equal(new Point(1450, 30), anchor);
                Equal(new Point(1450, 30), WindowPlacement.PlaceInWorkingArea(1450, 30, size, primary));
                // The smaller secondary has only 860 usable horizontal pixels for this 420px window.
                Equal(new Point(1920 + 860, 30), WindowPlacement.PlaceInWorkingArea(1450, 30, size, secondary));
                Equal(new Point(0, 0), WindowPlacement.PlaceInWorkingArea(-50, -50, size, primary));
                var clamped = WindowPlacement.ClampIntoWorkingArea(new Rectangle(1800, 900, 420, 160), primary);
                Equal(new Point(1500, 880), clamped.Location);
                Equal(new Point(1500, 880), WindowPlacement.RelativeOffset(clamped, primary));
            });

            Test("Hotkey settings normalize defaults, combinations and reserved keys", delegate
            {
                var settings = new AppSettings().Normalize();
                Equal("F1", settings.HotkeyTogglePause.Key);
                Equal("Ctrl + F1", HotkeyCatalog.Format(settings.HotkeyTogglePause));
                Equal("Ctrl + F2", HotkeyCatalog.Format(settings.HotkeyReset));
                Equal("Ctrl + F3", HotkeyCatalog.Format(settings.HotkeyToggleVisible));
                Equal("Ctrl + F4", HotkeyCatalog.Format(settings.HotkeyAddMinute));
                Equal("Ctrl + F1", HotkeyCatalog.Format(HotkeyCatalog.Default(HotkeyAction.TogglePause)));

                var plainLetter = new HotkeySetting { Key = "K" };
                Equal("Ctrl + K", HotkeyCatalog.Format(HotkeyCatalog.Normalize(plainLetter, HotkeyAction.Reset)));
                var combo = new HotkeySetting { Ctrl = true, Shift = true, Key = "D1" };
                Equal("Ctrl + Shift + 1", HotkeyCatalog.Format(HotkeyCatalog.Normalize(combo, HotkeyAction.Reset)));
                Equal(HotkeyCatalog.ModControl | HotkeyCatalog.ModShift, HotkeyCatalog.RegisterModifiers(combo));
                Equal(0x31u, HotkeyCatalog.VirtualKey(combo));

                var reserved = new HotkeySetting { Alt = true, Key = "F4" };
                True(HotkeyCatalog.IsReserved(reserved), "Alt+F4 must be rejected.");
                Equal("F2", HotkeyCatalog.Normalize(reserved, HotkeyAction.Reset).Key);
                True(HotkeyCatalog.Normalize(reserved, HotkeyAction.Reset).Ctrl, "Reserved fallback should be Ctrl+F2.");
                Equal(12, HotkeyCatalog.All.Count(k => k.CanStandAlone));
                Equal(12, HotkeyCatalog.All.Count(k => k.Id.StartsWith("F", StringComparison.Ordinal) && k.CanStandAlone));
            });

            Test("Hotkey validation rejects duplicates and modifier-less letters", delegate
            {
                var settings = new AppSettings().Normalize();
                settings.HotkeyReset = settings.HotkeyTogglePause.Clone();
                var errors = HotkeyCatalog.Validate(settings);
                True(errors.Any(e => e.Contains("不能使用相同")), "Duplicate shortcuts must be reported.");

                settings = new AppSettings().Normalize();
                settings.HotkeyReset = new HotkeySetting { Key = "K" };
                errors = HotkeyCatalog.Validate(settings);
                True(errors.Any(e => e.Contains("需要搭配")), "A letter without a modifier must be reported.");
            });

            Test("Settings round-trip persists appearance, duration and hotkeys", delegate
            {
                var temp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-data-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var store = new SettingsStore(temp);
                    bool firstRun;
                    var defaults = store.Load(out firstRun);
                    True(firstRun, "A missing file should be a first run.");
                    Equal(300, defaults.DurationSeconds);

                    var changed = new AppSettings
                    {
                        DurationSeconds = 5400,
                        BackgroundColor = "#112233",
                        TextColor = "#ABCDEF",
                        OutlineColor = "#000000",
                        OutlineThickness = 3.5,
                        FontSize = 150,
                        OpacityPercent = 85,
                        BackgroundOpacityPercent = 35,
                        FinishMessageEnabled = true,
                        FinishMessageText = "时间到\r\n请结束发言",
                        FinishMessageDurationSeconds = 125,
                        FinishMessagePersistent = true,
                        FinishMessageTextColor = "#FDE68A",
                        FinishMessageOutlineColor = "#112233",
                        FinishMessageOutlineThickness = 1.5,
                        FinishMessageFontSize = 76,
                        TopMost = false,
                        AutoMirrorInExtended = false,
                        AutoStartInPresentationFullscreen = false,
                        StartWithWindows = false,
                        AnchorDeviceName = @"\\.\DISPLAY1",
                        AnchorOffsetX = 777,
                        AnchorOffsetY = 88,
                        HotkeyTogglePause = new HotkeySetting { Ctrl = true, Alt = true, Key = "Space" },
                        HotkeyReset = new HotkeySetting { Ctrl = true, Shift = true, Key = "R" }
                    }.Normalize();
                    store.Save(changed);

                    var loaded = store.Load(out firstRun);
                    False(firstRun, "Saved file should not be treated as a first run.");
                    Equal(5400, loaded.DurationSeconds);
                    Equal("#112233", loaded.BackgroundColor);
                    Equal(3.5, loaded.OutlineThickness);
                    Equal(150, loaded.FontSize);
                    Equal(85, loaded.OpacityPercent);
                    Equal(35, loaded.BackgroundOpacityPercent);
                    True(loaded.FinishMessageEnabled, "Finish message enabled should round-trip.");
                    Equal("时间到\n请结束发言", loaded.FinishMessageText);
                    Equal(125, loaded.FinishMessageDurationSeconds);
                    True(loaded.FinishMessagePersistent, "Finish message persistence should round-trip.");
                    Equal("#FDE68A", loaded.FinishMessageTextColor);
                    Equal("#112233", loaded.FinishMessageOutlineColor);
                    Equal(1.5, loaded.FinishMessageOutlineThickness);
                    Equal(76, loaded.FinishMessageFontSize);
                    False(loaded.TopMost, "TopMost should round-trip.");
                    False(loaded.AutoMirrorInExtended, "Auto mirror should round-trip.");
                    False(loaded.AutoStartInPresentationFullscreen, "Presentation fullscreen auto-timing should round-trip.");
                    Equal("Ctrl + Alt + 空格", HotkeyCatalog.Format(loaded.HotkeyTogglePause));
                    Equal("Ctrl + Shift + R", HotkeyCatalog.Format(loaded.HotkeyReset));
                    Equal("Ctrl + F3", HotkeyCatalog.Format(loaded.HotkeyToggleVisible));
                    Equal(777, loaded.AnchorOffsetX);
                }
                finally
                {
                    try { Directory.Delete(temp, true); } catch { }
                }
            });

            Test("Legacy bare F1-F4 defaults upgrade to Ctrl defaults, while custom shortcuts stay intact", delegate
            {
                var temp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-data-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var store = new SettingsStore(temp);
                    store.Save(new AppSettings
                    {
                        HotkeyTogglePause = new HotkeySetting { Key = "F1" },
                        HotkeyReset = new HotkeySetting { Key = "F2" },
                        HotkeyToggleVisible = new HotkeySetting { Key = "F3" },
                        HotkeyAddMinute = new HotkeySetting { Key = "F4" }
                    });
                    bool firstRun;
                    var loaded = store.Load(out firstRun);
                    False(firstRun, "An existing legacy config is not a first run.");
                    Equal("Ctrl + F1", HotkeyCatalog.Format(loaded.HotkeyTogglePause));
                    Equal("Ctrl + F2", HotkeyCatalog.Format(loaded.HotkeyReset));
                    Equal("Ctrl + F3", HotkeyCatalog.Format(loaded.HotkeyToggleVisible));
                    Equal("Ctrl + F4", HotkeyCatalog.Format(loaded.HotkeyAddMinute));

                    var custom = new AppSettings
                    {
                        HotkeyTogglePause = new HotkeySetting { Key = "F5" },
                        HotkeyReset = new HotkeySetting { Shift = true, Key = "F2" },
                        HotkeyToggleVisible = new HotkeySetting { Ctrl = true, Alt = true, Key = "F3" }
                    };
                    store.Save(custom);
                    loaded = store.Load(out firstRun);
                    Equal("F5", HotkeyCatalog.Format(loaded.HotkeyTogglePause));
                    Equal("Shift + F2", HotkeyCatalog.Format(loaded.HotkeyReset));
                    Equal("Ctrl + Alt + F3", HotkeyCatalog.Format(loaded.HotkeyToggleVisible));
                    Equal("Ctrl + F4", HotkeyCatalog.Format(loaded.HotkeyAddMinute));
                }
                finally
                {
                    try { Directory.Delete(temp, true); } catch { }
                }
            });

            Test("A corrupt settings file falls back to defaults and is backed up", delegate
            {
                var temp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-data-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(temp);
                    var path = Path.Combine(temp, "settings.json");
                    File.WriteAllText(path, "{ this is not json !!");
                    var store = new SettingsStore(temp);
                    bool firstRun;
                    var loaded = store.Load(out firstRun);
                    False(firstRun, "An existing corrupt file is not a first run.");
                    Equal(300, loaded.DurationSeconds);
                    True(Directory.GetFiles(temp, "settings.json.corrupt-*").Length == 1, "The corrupt file should be backed up.");
                }
                finally
                {
                    try { Directory.Delete(temp, true); } catch { }
                }
            });

            Test("Settings cloning is deep for hotkeys", delegate
            {
                var original = new AppSettings().Normalize();
                var copy = original.Clone();
                var originalCtrl = original.HotkeyReset.Ctrl;
                copy.HotkeyReset.Ctrl = !originalCtrl;
                copy.BackgroundColor = "#000000";
                Equal(originalCtrl, original.HotkeyReset.Ctrl);
                True(copy.HotkeyReset.Ctrl != originalCtrl, "The clone hotkey should have been changed for this test.");
                True(original.BackgroundColor != "#000000", "Changing a clone must not change original appearance.");
            });

            Test("Timer geometry grows with font size and stays stable for a fixed style", delegate
            {
                var small = new AppSettings { FontSize = 80 }.Normalize();
                var large = new AppSettings { FontSize = 160 }.Normalize();
                var smallSize = TimerRenderer.MeasureWindow("88:88", small, 1f);
                var largeSize = TimerRenderer.MeasureWindow("88:88", large, 1f);
                True(smallSize.Width > 100 && smallSize.Height > 50, "Measured timer window is too small.");
                True(largeSize.Width > smallSize.Width && largeSize.Height > smallSize.Height, "Larger fonts must produce a larger timer.");
                var hourSize = TimerRenderer.MeasureWindow("88:88:88", small, 1f);
                True(hourSize.Width > smallSize.Width, "Hour format must reserve extra width.");
            });

            Test("Background opacity and finish-message defaults are clamped and deep-cloned", delegate
            {
                var settings = new AppSettings
                {
                    BackgroundOpacityPercent = -10,
                    FinishMessageText = "  done\r\nnext  ",
                    FinishMessageDurationSeconds = 0,
                    FinishMessageFontSize = 4,
                    FinishMessageOutlineThickness = double.NaN,
                    FinishMessageTextColor = "not-a-color",
                    FinishMessageOutlineColor = null,
                    FinishMessageEnabled = false,
                    FinishMessagePersistent = true
                }.Normalize();
                Equal(0, settings.BackgroundOpacityPercent);
                Equal("  done\nnext  ", settings.FinishMessageText);
                Equal(1, settings.FinishMessageDurationSeconds);
                Equal(24, settings.FinishMessageFontSize);
                Equal(2.0, settings.FinishMessageOutlineThickness);
                Equal("#FDE68A", settings.FinishMessageTextColor);
                Equal("#07111F", settings.FinishMessageOutlineColor);
                False(settings.FinishMessageEnabled, "Finish message enable flag must stay false.");
                True(settings.FinishMessagePersistent, "Finish message persistence must stay true.");

                var copy = settings.Clone();
                copy.BackgroundOpacityPercent = 50;
                copy.FinishMessageText = "changed";
                Equal(0, settings.BackgroundOpacityPercent);
                Equal("  done\nnext  ", settings.FinishMessageText);
                Equal(120, AppSettings.LimitFinishMessageText(new string('x', 200)).Length);
            });

            Test("Finish message wraps long text and keeps the countdown card as its minimum", delegate
            {
                var settings = new AppSettings
                {
                    DurationSeconds = 300,
                    FinishMessageFontSize = 84,
                    FinishMessageOutlineThickness = 2
                }.Normalize();
                var baseSize = TimerRenderer.MeasureWindow("88:88", settings, 1f, false);
                var shortMessage = TimerRenderer.MeasureWindow("时间到", settings, 1f, true);
                var longMessage = TimerRenderer.MeasureWindow("时间到，请结束发言并回到座位，谢谢大家的分享，明天见", settings, 1f, true);
                var twoLines = TimerRenderer.MeasureWindow("第一行\r\n第二行", settings, 1f, true);
                True(shortMessage.Width >= baseSize.Width && shortMessage.Height >= baseSize.Height, "A short message should not shrink below the normal timer card.");
                True(longMessage.Height > shortMessage.Height, "Long finish text should wrap to more lines and grow vertically.");
                True(longMessage.Width <= 670, "Long finish text should wrap near the 560px block width, not become one giant line. Actual width=" + longMessage.Width);
                True(twoLines.Height > shortMessage.Height || twoLines.Width > shortMessage.Width, "Explicit line breaks must be honored.");
            });

            Test("Per-pixel render keeps transparent background while text stays visible", delegate
            {
                var settings = new AppSettings
                {
                    BackgroundOpacityPercent = 0,
                    OpacityPercent = 100,
                    OutlineThickness = 4,
                    TextColor = "#FFFFFF",
                    OutlineColor = "#000000"
                }.Normalize();
                using (var bitmap = new Bitmap(423, 155, PixelFormat.Format32bppPArgb))
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.Clear(Color.Transparent);
                        TimerRenderer.Render(graphics, new RectangleF(0, 0, bitmap.Width, bitmap.Height), "05:00", settings, 1f, false);
                    }
                    Equal(0, (int)bitmap.GetPixel(2, 2).A);
                    Equal(0, (int)bitmap.GetPixel(bitmap.Width / 2, 3).A);
                    var maxAlpha = 0;
                    for (var y = 0; y < bitmap.Height; y += 2)
                    for (var x = 0; x < bitmap.Width; x += 2)
                        if (bitmap.GetPixel(x, y).A > maxAlpha) maxAlpha = bitmap.GetPixel(x, y).A;
                    True(maxAlpha >= 250, "Fully opaque text/outline pixels must remain when the background is transparent. Max alpha=" + maxAlpha);
                }

                settings.BackgroundOpacityPercent = 40;
                settings.OpacityPercent = 50;
                using (var bitmap = new Bitmap(423, 155, PixelFormat.Format32bppPArgb))
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.Clear(Color.Transparent);
                        TimerRenderer.Render(graphics, new RectangleF(0, 0, bitmap.Width, bitmap.Height), "05:00", settings, 1f, false);
                    }
                    var backgroundAlpha = bitmap.GetPixel(bitmap.Width / 2, 5).A;
                    True(backgroundAlpha >= 48 && backgroundAlpha <= 54, "Background alpha should combine background 40% and overall 50% to about 51/255. Actual=" + backgroundAlpha);
                    var maxAlpha = 0;
                    for (var y = 0; y < bitmap.Height; y += 2)
                    for (var x = 0; x < bitmap.Width; x += 2)
                        if (bitmap.GetPixel(x, y).A > maxAlpha) maxAlpha = bitmap.GetPixel(x, y).A;
                    True(maxAlpha >= 120 && maxAlpha <= 134, "Overall opacity must apply once to the whole group, so text over a visible background ends at about 128/255 instead of accumulating to ~192/255. Actual=" + maxAlpha);
                }

                settings.BackgroundOpacityPercent = 0;
                settings.OpacityPercent = 50;
                using (var bitmap = new Bitmap(423, 155, PixelFormat.Format32bppPArgb))
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.Clear(Color.Transparent);
                        TimerRenderer.Render(graphics, new RectangleF(0, 0, bitmap.Width, bitmap.Height), "05:00", settings, 1f, false);
                    }
                    Equal(0, (int)bitmap.GetPixel(bitmap.Width / 2, 5).A);
                    var maxAlpha = 0;
                    for (var y = 0; y < bitmap.Height; y += 2)
                    for (var x = 0; x < bitmap.Width; x += 2)
                        if (bitmap.GetPixel(x, y).A > maxAlpha) maxAlpha = bitmap.GetPixel(x, y).A;
                    True(maxAlpha >= 120 && maxAlpha <= 134, "With a transparent background, text alpha should follow overall opacity independently (about 128/255). Actual=" + maxAlpha);
                }
            });

            Test("Finished elapsed time is tracked monotonically and cleared on restart", delegate
            {
                var engine = new TimerEngine(1);
                engine.ToggleStartPause();
                Thread.Sleep(1120);
                engine.Poll();
                Equal(TimerPhase.Finished, engine.Phase);
                Thread.Sleep(110);
                True(engine.FinishedElapsedMilliseconds >= 80, "Finished elapsed time should advance.");
                engine.ToggleStartPause();
                Equal(0L, engine.FinishedElapsedMilliseconds);
                Equal(TimerPhase.Running, engine.Phase);
                engine.Reset();
                Equal(0L, engine.FinishedElapsedMilliseconds);
            });

            Test("Legacy TimeClock settings migrate once into the renamed data folder", delegate
            {
                var temp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "migration-" + Guid.NewGuid().ToString("N"));
                var legacy = Path.Combine(temp, "TimeClock");
                var current = Path.Combine(temp, "ShadowTimer");
                try
                {
                    Directory.CreateDirectory(legacy);
                    File.WriteAllText(Path.Combine(legacy, "settings.json"), "legacy-v1");
                    File.WriteAllText(Path.Combine(legacy, "settings.json.bak"), "legacy-backup");
                    global::ShadowTimer.Program.TryMigrateLegacySettings(legacy, current);
                    Equal("legacy-v1", File.ReadAllText(Path.Combine(current, "settings.json")));
                    Equal("legacy-backup", File.ReadAllText(Path.Combine(current, "settings.json.bak")));

                    // Once the new folder has settings, a later migration call must not
                    // overwrite them, even if the legacy file changes.
                    File.WriteAllText(Path.Combine(legacy, "settings.json"), "legacy-newer");
                    global::ShadowTimer.Program.TryMigrateLegacySettings(legacy, current);
                    Equal("legacy-v1", File.ReadAllText(Path.Combine(current, "settings.json")));

                    var noLegacyTarget = Path.Combine(temp, "NoLegacyTarget");
                    global::ShadowTimer.Program.TryMigrateLegacySettings(Path.Combine(temp, "MissingLegacy"), noLegacyTarget);
                    False(Directory.Exists(noLegacyTarget), "Migration must not create the renamed folder when no legacy settings exist.");
                }
                finally
                {
                    try { Directory.Delete(temp, true); } catch { }
                }
            });

            Test("Migration prefers ShandowTimer legacy data over TimeClock and never overwrites ShadowTimer", delegate
            {
                var temp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "migration-order-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var appDataRoot = Path.Combine(temp, "Roaming");
                    var legacyMisspelled = Path.Combine(appDataRoot, "ShandowTimer");
                    var legacyOld = Path.Combine(appDataRoot, "TimeClock");
                    var newDirectory = Path.Combine(appDataRoot, "ShadowTimer");
                    Directory.CreateDirectory(legacyMisspelled);
                    Directory.CreateDirectory(legacyOld);
                    File.WriteAllText(Path.Combine(legacyMisspelled, "settings.json"), "misspelled-newer");
                    File.WriteAllText(Path.Combine(legacyOld, "settings.json"), "older");

                    global::ShadowTimer.Program.MigrateLegacySettings(appDataRoot, newDirectory);
                    Equal("misspelled-newer", File.ReadAllText(Path.Combine(newDirectory, "settings.json")));

                    // A fresh legacy chain with only TimeClock still migrates as before.
                    var root2 = Path.Combine(temp, "Roaming2");
                    Directory.CreateDirectory(Path.Combine(root2, "TimeClock"));
                    File.WriteAllText(Path.Combine(root2, "TimeClock", "settings.json"), "older-only");
                    var newDirectory2 = Path.Combine(root2, "ShadowTimer");
                    global::ShadowTimer.Program.MigrateLegacySettings(root2, newDirectory2);
                    Equal("older-only", File.ReadAllText(Path.Combine(newDirectory2, "settings.json")));

                    // Existing ShadowTimer settings always win over any late migration.
                    File.WriteAllText(Path.Combine(newDirectory, "settings.json"), "keep-new");
                    File.WriteAllText(Path.Combine(legacyMisspelled, "settings.json"), "changed-legacy");
                    global::ShadowTimer.Program.MigrateLegacySettings(appDataRoot, newDirectory);
                    Equal("keep-new", File.ReadAllText(Path.Combine(newDirectory, "settings.json")));
                }
                finally
                {
                    try { Directory.Delete(temp, true); } catch { }
                }
            });

            Test("Config location resolver prefers local config, portable data, portable flag, then AppData", delegate
            {
                var temp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "location-" + Guid.NewGuid().ToString("N"));
                var appDataRoot = Path.Combine(temp, "Roaming");
                var programDirectory = Path.Combine(temp, "Program");
                try
                {
                    Directory.CreateDirectory(appDataRoot);
                    Directory.CreateDirectory(programDirectory);
                    var appDataDirectory = ConfigLocationResolver.GetAppDataDirectory(appDataRoot);
                    var portableDataDirectory = ConfigLocationResolver.GetPortableDataDirectory(programDirectory);

                    Equal<string>(null, ConfigLocationResolver.FindExistingDataDirectory(appDataRoot, programDirectory, false));

                    Directory.CreateDirectory(appDataDirectory);
                    File.WriteAllText(Path.Combine(appDataDirectory, "settings.json"), "appdata");
                    Equal(appDataDirectory, ConfigLocationResolver.FindExistingDataDirectory(appDataRoot, programDirectory, false));

                    // An explicit legacy portable.flag still overrides an AppData config,
                    // even before the data\settings.json file has been created.
                    Equal(portableDataDirectory, ConfigLocationResolver.FindExistingDataDirectory(appDataRoot, programDirectory, true));
                    Directory.CreateDirectory(portableDataDirectory);
                    File.WriteAllText(Path.Combine(portableDataDirectory, "settings.json"), "portable-data");
                    Equal(portableDataDirectory, ConfigLocationResolver.FindExistingDataDirectory(appDataRoot, programDirectory, false));

                    // The new first-run choice writes settings.json beside the exe and
                    // takes priority over both legacy portable data and AppData.
                    File.WriteAllText(Path.Combine(programDirectory, "settings.json"), "local");
                    Equal(programDirectory, ConfigLocationResolver.FindExistingDataDirectory(appDataRoot, programDirectory, false));
                    Equal(programDirectory, ConfigLocationResolver.FindExistingDataDirectory(appDataRoot, programDirectory, true));
                }
                finally
                {
                    try { Directory.Delete(temp, true); } catch { }
                }
            });

            Test("Creating initial settings in the chosen directory writes defaults once without overwriting", delegate
            {
                var temp = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "initial-settings-" + Guid.NewGuid().ToString("N"));
                var chosenDirectory = Path.Combine(temp, "ChosenLocation");
                try
                {
                    string error;
                    True(ConfigLocationResolver.TryCreateInitialSettings(chosenDirectory, out error), "Creating defaults should succeed. Error=" + error);
                    Equal<string>(null, error);
                    var settingsPath = Path.Combine(chosenDirectory, "settings.json");
                    True(File.Exists(settingsPath), "The chosen location should immediately contain settings.json.");
                    bool firstRun;
                    var loaded = new SettingsStore(chosenDirectory).Load(out firstRun);
                    False(firstRun, "Pre-created defaults are an existing config, so the next startup must not re-prompt.");
                    Equal(300, loaded.DurationSeconds);

                    File.WriteAllText(settingsPath, "{\"DurationSeconds\":777,\"FinishMessageText\":\"请勿覆盖\"}");
                    True(ConfigLocationResolver.TryCreateInitialSettings(chosenDirectory, out error), "A second initialization call should be non-destructive.");
                    loaded = new SettingsStore(chosenDirectory).Load(out firstRun);
                    Equal(777, loaded.DurationSeconds);
                    Equal("请勿覆盖", loaded.FinishMessageText);
                }
                finally
                {
                    try { Directory.Delete(temp, true); } catch { }
                }
            });

            Test("Presentation app matching covers PowerPoint, WPS Presentation and LibreOffice only", delegate
            {
                True(PresentationApplications.IsSupported("POWERPNT.EXE"));
                True(PresentationApplications.IsSupported("wpp.exe"));
                Equal("WPS 演示", PresentationApplications.GetDisplayName("WPP"));
                Equal("Microsoft PowerPoint", PresentationApplications.GetDisplayName("powerpnt"));
                True(PresentationApplications.IsSupported("soffice.bin"));
                True(PresentationApplications.IsSupported("soffice.exe"));
                Equal("LibreOffice Impress", PresentationApplications.GetDisplayName("soffice.bin"));
                Equal("powerpnt", PresentationApplications.NormalizeProcessName(@"C:\Program Files\Microsoft Office\POWERPNT.EXE"));
                Equal("soffice.bin", PresentationApplications.NormalizeProcessName(@"C:\Program Files\LibreOffice\program\soffice.bin"));
                False(PresentationApplications.IsSupported("wps.exe"), "WPS Writer (wps.exe) must not be mistaken for WPS Presentation (wpp.exe).");
                False(PresentationApplications.IsSupported("chrome.exe"));
                False(PresentationApplications.IsSupported(""));
                False(PresentationApplications.IsSupported(null));
            });

            Test("Fullscreen classifier requires a supported, visible, non-minimized full-monitor window", delegate
            {
                var primary = new Rectangle(0, 0, 1920, 1080);
                var secondary = new Rectangle(1920, 0, 1280, 720);
                Func<PresentationWindowCandidate> valid = delegate
                {
                    return new PresentationWindowCandidate
                    {
                        ProcessName = "POWERPNT.EXE",
                        Bounds = primary,
                        MonitorBounds = primary,
                        IsVisible = true
                    };
                };
                var active = FullscreenPresentationDetector.Classify(new[] { valid() });
                True(active.IsKnown && active.IsActive, "A supported full-monitor window should be active.");
                Equal("Microsoft PowerPoint", active.ApplicationName);
                Equal("powerpnt", active.ProcessName);

                var maximized = valid();
                maximized.Bounds = new Rectangle(0, 0, 1920, 1040);
                False(FullscreenPresentationDetector.Classify(new[] { maximized }).IsActive, "A taskbar-respecting maximized window is not fullscreen.");

                var browser = valid();
                browser.ProcessName = "chrome.exe";
                False(FullscreenPresentationDetector.Classify(new[] { browser }).IsActive, "Other apps' fullscreen windows must be ignored.");

                var own = valid();
                own.IsOwnProcess = true;
                False(FullscreenPresentationDetector.Classify(new[] { own }).IsActive, "Our own timer window must be ignored.");
                own.IsOwnProcess = false;
                own.ProcessId = 42;
                False(FullscreenPresentationDetector.Classify(new[] { own }, 42).IsActive, "Same-process test windows must be ignored.");

                foreach (var variant in new[] { "minimized", "cloaked", "invisible" })
                {
                    var hidden = valid();
                    if (variant == "minimized") hidden.IsMinimized = true;
                    if (variant == "cloaked") hidden.IsCloaked = true;
                    if (variant == "invisible") hidden.IsVisible = false;
                    False(FullscreenPresentationDetector.Classify(new[] { hidden }).IsActive, "Hidden window variant should not trigger: " + variant);
                }

                var wpp = valid();
                wpp.ProcessName = "wpp.exe";
                wpp.WindowTitle = "演示文稿1 - WPS 演示";
                var wpsActive = FullscreenPresentationDetector.Classify(new[]
                {
                    new PresentationWindowCandidate { ProcessName = "notepad.exe", Bounds = primary, MonitorBounds = primary },
                    wpp
                });
                True(wpsActive.IsActive, "Presence of a fullscreen supported presentation window is enough even when other windows exist.");
                Equal("WPS 演示", wpsActive.ApplicationName);

                var onSecondary = valid();
                onSecondary.Bounds = secondary;
                onSecondary.MonitorBounds = secondary;
                True(FullscreenPresentationDetector.Classify(new[] { onSecondary }).IsActive, "A fullscreen slideshow on any monitor should count.");

                var slightlyLarger = valid();
                slightlyLarger.Bounds = new Rectangle(-2, -2, 1924, 1084);
                True(FullscreenPresentationDetector.Classify(new[] { slightlyLarger }).IsActive, "A 2px overscan/border tolerance is allowed.");

                var tooNarrow = valid();
                tooNarrow.Bounds = new Rectangle(3, 0, 1917, 1080);
                False(FullscreenPresentationDetector.Classify(new[] { tooNarrow }).IsActive, "Windows that leave several pixels uncovered are not fullscreen.");

                False(FullscreenPresentationSnapshot.Unknown().IsKnown, "Unknown snapshots must be marked unknown.");
                False(FullscreenPresentationSnapshot.Inactive().IsActive);
            });

            Test("Windows display topology API returns a recognized current mode", delegate
            {
                var snapshot = DisplayTopologyService.Query();
                Console.WriteLine("       detected: " + snapshot.Mode + " (sources=" + snapshot.ActiveSources + ", targets=" + snapshot.ActiveTargets + ")");
                True(snapshot.Mode != ProjectionMode.Unknown, "QueryDisplayConfig should return a recognized mode on this Windows desktop.");
                True(snapshot.ActiveTargets >= 1, "At least one active target is expected.");
            });

            Console.WriteLine();
            Console.WriteLine("TOTAL passed=" + _passed + " failed=" + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void Test(string name, Action body)
        {
            try
            {
                body();
                _passed++;
                Console.WriteLine("PASS  " + name);
            }
            catch (Exception exception)
            {
                _failed++;
                Console.WriteLine("FAIL  " + name);
                Console.WriteLine("      " + exception.Message);
            }
        }

        private static void True(bool value, string message = "Expected true.")
        {
            if (!value) throw new Exception(message);
        }

        private static void False(bool value, string message = "Expected false.")
        {
            if (value) throw new Exception(message);
        }

        private static void Equal<T>(T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new Exception("Expected <" + expected + "> but got <" + actual + ">.");
            }
        }
    }
}
