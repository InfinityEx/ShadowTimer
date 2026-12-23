using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using ShadowTimer.Core;
using ShadowTimer.Services;
using ShadowTimer.UI;

namespace ShadowTimer.UiSmoke
{
    /// <summary>
    /// In-process UI smoke test. It exercises the real forms, controller, tray menu handlers,
    /// hotkey message path, settings persistence and renders layout snapshots to PNG for
    /// visual review without depending on desktop automation or an interactive approval.
    /// </summary>
    internal static class Program
    {
        private const int WmHotkey = 0x0312;
        private const int GwlExStyle = -20;
        private const int WsExTransparent = 0x20;
        private const int WsExLayered = 0x80000;
        private const int WsExNoActivate = 0x08000000;
        private const int ModNoRepeat = 0x4000;
        private const int ModControl = 0x2;
        private const int ModShift = 0x4;

        private static int _passed;
        private static int _failed;
        private static string _outputDirectory;

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            _outputDirectory = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0])
                ? Path.GetFullPath(args[0])
                : Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "ui-smoke");
            Directory.CreateDirectory(_outputDirectory);

            try
            {
                RenderConfigLocationSnapshots();
                RenderSettingsSnapshots();
                RunSettingsInteractionSmoke();
                RenderTimerSnapshots();
                RunControllerSmoke();
                RunSimulatedProjectionSmoke();
                RunFirstRunChoiceControllerSmoke();
                RunPresentationAutoSmoke();
            }
            catch (Exception exception)
            {
                _failed++;
                Console.WriteLine("FATAL " + exception);
            }

            Console.WriteLine();
            Console.WriteLine("UI SMOKE passed=" + _passed + " failed=" + _failed);
            Console.WriteLine("running finalizers before exit...");
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Console.WriteLine("finalizers complete.");
            return _failed == 0 ? 0 : 1;
        }

        private static void RenderConfigLocationSnapshots()
        {
            var appDataDirectory = @"C:\Users\Demonstrator\AppData\Roaming\ShadowTimer";
            var programDirectory = @"D:\Tools\ShadowTimer";

            var dialog = new ConfigLocationDialog(appDataDirectory, programDirectory);
            try
            {
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(120, 70);
                dialog.TopMost = false;
                dialog.Show();
                Pump(220);
                Check("first-run location dialog is visible with two options", dialog.Visible && dialog.Width > 600 && dialog.Height > 450);
                Capture(dialog, Path.Combine(_outputDirectory, "config-location.png"));
                ((Button)Field(dialog, "_appDataButton")).PerformClick();
                Pump(120);
                Check("AppData button selects the AppData config location", dialog.Choice == ConfigLocationChoice.AppData);
            }
            finally
            {
                if (!dialog.IsDisposed) dialog.Dispose();
            }

            var programDialog = new ConfigLocationDialog(appDataDirectory, programDirectory);
            try
            {
                programDialog.TopMost = false;
                programDialog.Show();
                Pump(100);
                ((Button)Field(programDialog, "_programButton")).PerformClick();
                Pump(120);
                Check("program-directory button selects the portable config location", programDialog.Choice == ConfigLocationChoice.ProgramDirectory);
            }
            finally
            {
                if (!programDialog.IsDisposed) programDialog.Dispose();
            }

            var exitDialog = new ConfigLocationDialog(appDataDirectory, programDirectory);
            try
            {
                exitDialog.TopMost = false;
                exitDialog.Show();
                Pump(100);
                ((Button)Field(exitDialog, "_exitButton")).PerformClick();
                Pump(120);
                Check("Exit button cancels first-run setup", exitDialog.Choice == ConfigLocationChoice.Exit);
            }
            finally
            {
                if (!exitDialog.IsDisposed) exitDialog.Dispose();
            }
        }

        private static void RenderSettingsSnapshots()
        {
            var form = new SettingsForm(
                new AppSettings().Normalize(),
                delegate { return new List<string>(); },
                delegate { return "当前投影模式：单屏 · 无需创建副屏计时器"; },
                delegate { return "当前状态：未检测到演示全屏"; });
            try
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(34, 30);
                form.TopMost = false;
                form.Show();
                Pump(280);
                Check("settings form has a visible handle", form.Visible && form.Width > 600 && form.Height > 500);
                Capture(form, Path.Combine(_outputDirectory, "settings-appearance.png"));
                CaptureNative(form, Path.Combine(_outputDirectory, "settings-appearance-native.png"));

                var tabs = (TabControl)Field(form, "_tabs");
                tabs.SelectedIndex = 1;
                Pump(180);
                Capture(form, Path.Combine(_outputDirectory, "settings-finish.png"));
                tabs.SelectedIndex = 2;
                Pump(180);
                Capture(form, Path.Combine(_outputDirectory, "settings-hotkeys.png"));
                tabs.SelectedIndex = 3;
                Pump(180);
                Capture(form, Path.Combine(_outputDirectory, "settings-projection.png"));
                tabs.SelectedIndex = 4;
                Pump(180);
                Capture(form, Path.Combine(_outputDirectory, "settings-about.png"));
                Check("settings tabs render without error", tabs.TabPages.Count == 5);
                var aboutTexts = AllControlTexts(tabs.TabPages[4]).ToList();
                Check("About page contains the requested title, developer, model and both links",
                    aboutTexts.Contains("影子计时器  ShadowTimer")
                    && aboutTexts.Contains("InfinityEx @ DeepSeekHarness")
                    && aboutTexts.Contains("DeepSeek V4.1 Flash-1214")
                    && aboutTexts.Contains("https://github.com/InfinityEx")
                    && aboutTexts.Contains("https://gitee.com/InfinityEx"));
                Check("About page no longer shows the removed footer sentence", !aboutTexts.Any(text => text.Contains("Windows 原生桌面计时器")));
                var projectionTexts = AllControlTexts(tabs.TabPages[3]).ToList();
                Check("projection and presentation auto-timing are marked as experimental",
                    projectionTexts.Contains("扩展屏幕自动同步（实验性功能）")
                    && projectionTexts.Contains("演示全屏自动计时（实验性功能）")
                    && !projectionTexts.Any(text => text.Contains("我还没测试")));

                var layout = form.Controls.OfType<TableLayoutPanel>().First();
                var beforeRows = layout.GetRowHeights();
                form.Scale(new SizeF(1.5f, 1.5f));
                form.PerformLayout();
                Pump(80);
                var afterRows = layout.GetRowHeights();
                Console.WriteLine("      row heights @100%: " + string.Join("/", beforeRows) + "  @150%: " + string.Join("/", afterRows));
                Check("settings chrome scales with DPI", afterRows[0] >= beforeRows[0] * 1.4 && afterRows[2] >= beforeRows[2] * 1.4);
            }
            finally
            {
                form.SuppressClosePromptAndClose();
                form.Dispose();
                Pump(80);
            }
        }

        private static void RunSettingsInteractionSmoke()
        {
            var applied = new List<AppSettings>();
            var form = new SettingsForm(
                new AppSettings().Normalize(),
                delegate(AppSettings draft)
                {
                    applied.Add(draft.Clone());
                    return new List<string>();
                },
                delegate { return "当前投影模式：单屏 · 无需创建副屏计时器"; },
                delegate { return "当前状态：未检测到演示全屏"; });
            try
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(42, 36);
                form.TopMost = false;
                form.Show();
                Pump(160);

                var saveButton = (Button)Field(form, "_saveButton");
                var cancelButton = (Button)Field(form, "_cancelButton");
                var applyButton = (Button)Field(form, "_applyButton");
                Check("footer buttons are labeled 确定, 取消, 应用设置",
                    saveButton.Text == "确定" && cancelButton.Text == "取消" && applyButton.Text == "应用设置");
                Check("footer buttons follow Windows order 确定 / 取消 / 应用设置",
                    saveButton.Left < cancelButton.Left && cancelButton.Left < applyButton.Left
                    && saveButton.Visible && cancelButton.Visible && applyButton.Visible);

                var minutes = (NumericUpDown)Field(form, "_minutes");
                var seconds = (NumericUpDown)Field(form, "_seconds");
                var fontSize = (NumericUpDown)Field(form, "_fontSize");
                var outline = (NumericUpDown)Field(form, "_outlineThickness");
                var finishMinutes = (NumericUpDown)Field(form, "_finishMinutes");
                var finishSeconds = (NumericUpDown)Field(form, "_finishSeconds");
                var finishFontSize = (NumericUpDown)Field(form, "_finishFontSize");
                var finishOutline = (NumericUpDown)Field(form, "_finishOutlineThickness");
                var finishMessage = (TextBox)Field(form, "_finishMessageTextBox");

                ClearNumericInput(minutes, seconds);
                Check("clearing timer minutes and leaving the field resolves to 0", minutes.Value == 0m && minutes.Text == "0");
                seconds.Value = 30;
                ClearNumericInput(seconds, minutes);
                Check("clearing timer seconds and leaving the field resolves to 0", seconds.Value == 0m && seconds.Text == "0");
                finishSeconds.Value = 10;
                ClearNumericInput(finishSeconds, finishMinutes);
                Check("clearing finish-message seconds and leaving the field resolves to 0", finishSeconds.Value == 0m && finishSeconds.Text == "0");

                fontSize.Value = 140;
                ClearNumericInput(fontSize, outline);
                Check("clearing timer font size restores the last applied value on blur", fontSize.Value == 120m && fontSize.Text == "120");
                outline.Value = 3.0m;
                ClearNumericInput(outline, fontSize);
                Check("clearing timer outline restores the last applied value on blur", outline.Value == 2.0m && outline.Text == "2.0");
                finishFontSize.Value = 100;
                ClearNumericInput(finishFontSize, finishOutline);
                Check("clearing finish-message font size restores the last applied value on blur", finishFontSize.Value == 84m && finishFontSize.Text == "84");
                finishOutline.Value = 3.0m;
                ClearNumericInput(finishOutline, finishMessage);
                Check("clearing finish-message outline restores the last applied value on blur", finishOutline.Value == 2.0m && finishOutline.Text == "2.0");

                minutes.Value = 2;
                seconds.Value = 30;
                finishSeconds.Value = 10;
                fontSize.Value = 96;
                finishMessage.Text = "时间到";
                applyButton.PerformClick();
                Pump(180);
                Check("应用设置 applies current settings and keeps the dialog open",
                    applied.Count == 1 && form.Visible && !form.IsDisposed && applied[0].DurationSeconds == 150 && applied[0].FontSize == 96);
                Check("应用设置 clears the dirty state after a successful apply", !(bool)Field(form, "_dirty"));

                ClearNumericInput(seconds, applyButton);
                applyButton.PerformClick();
                Pump(180);
                Check("clearing seconds then clicking 应用设置 saves 0 seconds instead of the old value",
                    applied.Count == 2 && applied[1].DurationSeconds == 120 && seconds.Value == 0m && seconds.Text == "0" && form.Visible);

                ClearNumericInput(fontSize, outline);
                Check("style fallback uses the most recently applied value", fontSize.Value == 96m && fontSize.Text == "96");

                minutes.Value = 3;
                seconds.Value = 15;
                saveButton.PerformClick();
                Pump(220);
                Check("确定 applies current settings and closes the dialog",
                    applied.Count == 3 && applied[2].DurationSeconds == 195 && form.IsDisposed);
            }
            finally
            {
                try { if (!form.IsDisposed) form.SuppressClosePromptAndClose(); } catch { }
                try { form.Dispose(); } catch { }
                try { Pump(80); } catch { }
            }

            var cancelApplied = new List<AppSettings>();
            var cancelForm = new SettingsForm(
                new AppSettings().Normalize(),
                delegate(AppSettings draft)
                {
                    cancelApplied.Add(draft.Clone());
                    return new List<string>();
                },
                delegate { return "当前投影模式：单屏 · 无需创建副屏计时器"; },
                delegate { return "当前状态：未检测到演示全屏"; });
            try
            {
                cancelForm.StartPosition = FormStartPosition.Manual;
                cancelForm.Location = new Point(42, 36);
                cancelForm.TopMost = false;
                cancelForm.Show();
                Pump(140);
                ((Button)Field(cancelForm, "_cancelButton")).PerformClick();
                Pump(160);
                Check("取消 closes the dialog without applying", cancelApplied.Count == 0 && cancelForm.IsDisposed);
            }
            finally
            {
                try { if (!cancelForm.IsDisposed) cancelForm.SuppressClosePromptAndClose(); } catch { }
                try { cancelForm.Dispose(); } catch { }
                try { Pump(80); } catch { }
            }
        }

        private static void RenderTimerSnapshots()
        {
            var settings = new AppSettings().Normalize();
            var anchor = new TimerForm(settings, false);
            var clone = new TimerForm(settings, true);
            try
            {
                anchor.StartPosition = FormStartPosition.Manual;
                anchor.Location = new Point(180, 140);
                anchor.TopMost = false;
                anchor.SetDisplay("05:00", TimerPhase.Idle, false);
                anchor.Show();
                clone.StartPosition = FormStartPosition.Manual;
                clone.Location = new Point(640, 140);
                clone.TopMost = false;
                clone.SetDisplay("05:00", TimerPhase.Idle, false);
                clone.Show();
                Pump(200);

                var anchorStyle = GetWindowLong(anchor.Handle, GwlExStyle);
                var cloneStyle = GetWindowLong(clone.Handle, GwlExStyle);
                Check("anchor timer is layered and non-activating", (anchorStyle & WsExLayered) != 0 && (anchorStyle & WsExNoActivate) != 0);
                Check("anchor timer does not swallow clicks", (anchorStyle & WsExTransparent) == 0);
                Check("clone timer is click-through", (cloneStyle & WsExTransparent) != 0 && (cloneStyle & WsExLayered) != 0 && (cloneStyle & WsExNoActivate) != 0);
                Check("clone keeps the same style and dimensions", anchor.Size == clone.Size && clone.DisplayText == anchor.DisplayText);

                Capture(anchor, Path.Combine(_outputDirectory, "timer-default.png"));
                Capture(clone, Path.Combine(_outputDirectory, "timer-clone.png"));
                CaptureNative(anchor, Path.Combine(_outputDirectory, "timer-default-native.png"));

                var pretty = new AppSettings
                {
                    BackgroundColor = "#F8E7B3",
                    TextColor = "#17324D",
                    OutlineColor = "#FFFFFF",
                    OutlineThickness = 2.5,
                    FontSize = 108,
                    OpacityPercent = 94,
                    DurationSeconds = 600
                }.Normalize();
                anchor.ApplySettings(pretty);
                anchor.SetDisplay("10:00", TimerPhase.Idle, false);
                Pump(150);
                Check("applying appearance resizes the timer", anchor.Width > 200 && anchor.Height > 70);
                Capture(anchor, Path.Combine(_outputDirectory, "timer-custom.png"));
                CaptureOnCompositeBackdrop(anchor.Width, anchor.Height, pretty, "10:00", false, Path.Combine(_outputDirectory, "timer-custom-composite.png"));

                // Background opacity 0: only the outlined digits should be visible and only
                // their pixels should receive mouse input.
                var transparent = new AppSettings
                {
                    BackgroundOpacityPercent = 0,
                    OpacityPercent = 100,
                    TextColor = "#FFFFFF",
                    OutlineColor = "#07111F",
                    OutlineThickness = 4,
                    FontSize = 108,
                    DurationSeconds = 300
                }.Normalize();
                anchor.ApplySettings(transparent);
                anchor.SetDisplay("05:00", TimerPhase.Idle, false);
                anchor.TopMost = true;
                Pump(180);
                Check("transparent timer keeps layered and non-activating styles", (GetWindowLong(anchor.Handle, GwlExStyle) & WsExLayered) != 0 && (GetWindowLong(anchor.Handle, GwlExStyle) & WsExNoActivate) != 0);
                CaptureOnCompositeBackdrop(anchor.Width, anchor.Height, transparent, "05:00", false, Path.Combine(_outputDirectory, "timer-no-background.png"));
                CaptureNative(anchor, Path.Combine(_outputDirectory, "timer-no-background-native.png"));

                int glyphX = -1, glyphY = -1;
                using (var probe = RenderToBitmap(anchor.Size, "05:00", transparent, false))
                {
                    for (var y = 0; y < probe.Height && glyphY < 0; y++)
                    {
                        for (var x = 0; x < probe.Width; x++)
                        {
                            if (probe.GetPixel(x, y).A >= 245)
                            {
                                glyphX = x;
                                glyphY = y;
                                break;
                            }
                        }
                    }
                    Check("transparent rendering keeps fully opaque glyph pixels", glyphX >= 0 && glyphY >= 0 && probe.GetPixel(probe.Width / 2, 3).A == 0);
                }
                var transparentPoint = WindowFromPoint(new NativePoint { X = anchor.Left + 2, Y = anchor.Top + 2 });
                var glyphPoint = WindowFromPoint(new NativePoint { X = anchor.Left + glyphX, Y = anchor.Top + glyphY });
                Check("transparent pixels pass mouse hit-testing through", transparentPoint != anchor.Handle);
                Check("text pixels remain draggable and clickable", glyphPoint == anchor.Handle);
            }
            finally
            {
                anchor.Hide();
                clone.Hide();
                anchor.Dispose();
                clone.Dispose();
                Pump(80);
            }
        }

        private static void RunControllerSmoke()
        {
            // This data directory is inside the build output and is removed after the smoke run.
            var dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "controller-data-" + Guid.NewGuid().ToString("N"));
            AppController controller = null;
            AppController reopened = null;
            try
            {
                controller = new AppController(dataDir);
                var exitRequested = false;
                controller.ExitRequested += delegate { exitRequested = true; };
                controller.Start();
                Pump(700);

                var engine = (TimerEngine)Field(controller, "_engine");
                var anchor = (TimerForm)Field(controller, "_anchor");
                var hotkeys = Field(controller, "_hotkeys");
                var settingsForm = Application.OpenForms.OfType<SettingsForm>().FirstOrDefault();

                Check("controller starts with the anchor timer visible", anchor.Visible);
                Check("first run opens settings automatically", settingsForm != null && settingsForm.Visible);
                var initialErrors = (List<string>)Field(controller, "_lastHotkeyErrors");
                Check("default hotkeys register without conflicts", initialErrors.Count == 0);
                var defaultSettings = (AppSettings)Field(controller, "_settings");
                Check("default hotkeys are Ctrl+F1 through Ctrl+F4",
                    HotkeyCatalog.Format(defaultSettings.HotkeyTogglePause) == "Ctrl + F1"
                    && HotkeyCatalog.Format(defaultSettings.HotkeyReset) == "Ctrl + F2"
                    && HotkeyCatalog.Format(defaultSettings.HotkeyToggleVisible) == "Ctrl + F3"
                    && HotkeyCatalog.Format(defaultSettings.HotkeyAddMinute) == "Ctrl + F4");

                var originalWidth = anchor.Width;
                var originalHeight = anchor.Height;

                if (initialErrors.Count == 0)
                {
                    var competingF1 = TryRegister(0x70, ModControl | ModNoRepeat);
                    Check("F1 is actually held by the global hotkey manager", !competingF1);
                    if (competingF1) Unregister(0x70);
                }

                SendHotkey(hotkeys, HotkeyAction.TogglePause);
                Pump(1180);
                Check("F1 message path starts the countdown", engine.Phase == TimerPhase.Running);
                Check("countdown is accurate to the second", engine.RemainingSeconds == 299 && anchor.DisplayText == "04:59");
                Capture(anchor, Path.Combine(_outputDirectory, "timer-running.png"));

                SendHotkey(hotkeys, HotkeyAction.TogglePause);
                Pump(80);
                Check("F1 again pauses", engine.Phase == TimerPhase.Paused);
                var pausedSeconds = engine.RemainingSeconds;
                Pump(360);
                Check("paused countdown does not lose time", engine.RemainingSeconds == pausedSeconds);

                SendHotkey(hotkeys, HotkeyAction.Reset);
                Pump(100);
                Check("F2 resets to the configured duration", engine.Phase == TimerPhase.Idle && engine.RemainingSeconds == 300 && anchor.DisplayText == "05:00");

                SendHotkey(hotkeys, HotkeyAction.AddMinute);
                Pump(100);
                Check("F4 extends the current countdown by one minute", engine.RemainingSeconds == 360 && engine.DurationSeconds == 300);
                SendHotkey(hotkeys, HotkeyAction.Reset);
                Pump(100);

                SendHotkey(hotkeys, HotkeyAction.ToggleVisible);
                Pump(100);
                Check("F3 hides the anchor timer", !anchor.Visible);
                SendHotkey(hotkeys, HotkeyAction.ToggleVisible);
                Pump(120);
                Check("F3 shows the anchor timer again", anchor.Visible);
                Check("single-screen mode creates no secondary timers", ((IDictionary)Field(controller, "_clones")).Count == 0);

                Check("settings dialog is still available", settingsForm != null && !settingsForm.IsDisposed);
                var minutes = (NumericUpDown)Field(settingsForm, "_minutes");
                var seconds = (NumericUpDown)Field(settingsForm, "_seconds");
                var fontSize = (NumericUpDown)Field(settingsForm, "_fontSize");
                var outline = (NumericUpDown)Field(settingsForm, "_outlineThickness");
                var opacity = (TrackBar)Field(settingsForm, "_opacity");
                var backgroundOpacity = (TrackBar)Field(settingsForm, "_backgroundOpacity");
                var finishEnabled = (CheckBox)Field(settingsForm, "_finishEnabledCheck");
                var finishMessage = (TextBox)Field(settingsForm, "_finishMessageTextBox");
                var finishSeconds = (NumericUpDown)Field(settingsForm, "_finishSeconds");
                var finishFontSize = (NumericUpDown)Field(settingsForm, "_finishFontSize");
                var finishOutline = (NumericUpDown)Field(settingsForm, "_finishOutlineThickness");
                minutes.Value = 1;
                seconds.Value = 30;
                fontSize.Value = 96;
                outline.Value = 1.5m;
                opacity.Value = 90;
                backgroundOpacity.Value = 72;
                finishEnabled.Checked = true;
                finishMessage.Text = "时间到\r\n请结束发言";
                finishSeconds.Value = 4;
                finishFontSize.Value = 72;
                finishOutline.Value = 1.0m;
                SetField(settingsForm, "_backgroundColor", Color.FromArgb(28, 52, 84));
                SetField(settingsForm, "_textColor", Color.FromArgb(250, 245, 214));
                SetField(settingsForm, "_outlineColor", Color.FromArgb(6, 14, 26));
                SetField(settingsForm, "_finishTextColor", Color.FromArgb(255, 221, 153));
                SetField(settingsForm, "_finishOutlineColor", Color.FromArgb(120, 30, 40));
                InvokePrivate(settingsForm, "UpdateColorButtons");
                InvokePrivate(settingsForm, "UpdateSummaryAndPreview");
                Check("background opacity label tracks the new slider", ((Label)Field(settingsForm, "_backgroundOpacityLabel")).Text == "72%");

                foreach (var row in (IEnumerable)Field(settingsForm, "_hotkeyRows"))
                {
                    var action = (HotkeyAction)row.GetType().GetProperty("Action").GetValue(row, null);
                    if (action == HotkeyAction.Reset)
                    {
                        row.GetType().GetMethod("SetHotkey").Invoke(row, new object[]
                        {
                            new HotkeySetting { Ctrl = true, Shift = true, Key = "R" }
                        });
                    }
                }
                Pump(50);
                var saveButton = (Button)Field(settingsForm, "_saveButton");
                saveButton.PerformClick();
                Pump(450);

                Check("save closes the settings dialog without warnings", settingsForm.IsDisposed);
                Check("saved duration resets countdown to the new custom time", engine.DurationSeconds == 90 && engine.RemainingSeconds == 90 && engine.Phase == TimerPhase.Idle);
                Check("anchor text and size update after save", anchor.DisplayText == "01:30" && (anchor.Width != originalWidth || anchor.Height != originalHeight));
                Check("appearance saved to the timer window", anchor.BackColor == Color.FromArgb(28, 52, 84));
                Check("settings.json is written", File.Exists(Path.Combine(dataDir, "settings.json")));
                var savedJson = File.ReadAllText(Path.Combine(dataDir, "settings.json"));
                Check("settings.json contains the custom duration and appearance", savedJson.Contains("\"DurationSeconds\":90") && savedJson.Contains("\"FontSize\":96") && savedJson.Contains("\"OpacityPercent\":90"));
                Check("settings.json stores background opacity and finish-message settings", savedJson.Contains("\"BackgroundOpacityPercent\":72") && savedJson.Contains("\"FinishMessageDurationSeconds\":4") && savedJson.Contains("\"FinishMessageFontSize\":72") && savedJson.Contains("\"FinishMessageTextColor\":\"#FFDD99\"") && savedJson.Contains("\"FinishMessageOutlineThickness\":1") && savedJson.Contains("请结束发言"));

                var f2Released = TryRegister(0x71, ModControl | ModNoRepeat);
                Check("F2 is released after rebinding", f2Released);
                if (f2Released) Unregister(0x71);
                var competingCustom = TryRegister(0x52, ModControl | ModShift | ModNoRepeat);
                Check("Ctrl+Shift+R is now the registered reset shortcut", !competingCustom);
                if (competingCustom) Unregister(0x52);

                Capture(anchor, Path.Combine(_outputDirectory, "timer-configured.png"));
                anchor.SetDisplay("01:30", TimerPhase.Idle, false);
                Pump(80);
                Capture(anchor, Path.Combine(_outputDirectory, "timer-configured-idle.png"));

                var preset10 = (ToolStripMenuItem)Field(controller, "_preset10Item");
                preset10.PerformClick();
                Pump(180);
                Check("tray preset resets to 10 minutes", engine.DurationSeconds == 600 && engine.RemainingSeconds == 600 && anchor.DisplayText == "10:00");
                SendHotkey(hotkeys, HotkeyAction.TogglePause);
                Pump(1140);
                Check("tray preset can start a 10-minute countdown", engine.Phase == TimerPhase.Running && engine.RemainingSeconds == 599);
                preset10.PerformClick();
                Pump(150);
                Check("clicking the already-selected tray preset resets the running timer", engine.DurationSeconds == 600 && engine.Phase == TimerPhase.Idle && engine.RemainingSeconds == 600 && anchor.DisplayText == "10:00");

                var exitItem = (ToolStripMenuItem)Field(controller, "_exitItem");
                exitItem.PerformClick();
                Pump(100);
                Check("tray Exit raises the application exit request", exitRequested);
                controller.Dispose();
                controller = null;
                Pump(120);

                if (initialErrors.Count == 0)
                {
                    var released = TryRegister(0x70, ModControl | ModNoRepeat);
                    Check("disposing the controller releases global hotkeys", released);
                    if (released) Unregister(0x70);
                }

                reopened = new AppController(dataDir);
                var reopenedExit = false;
                reopened.ExitRequested += delegate { reopenedExit = true; };
                reopened.Start();
                Pump(650);
                var reopenedEngine = (TimerEngine)Field(reopened, "_engine");
                var reopenedAnchor = (TimerForm)Field(reopened, "_anchor");
                var reopenedErrors = (List<string>)Field(reopened, "_lastHotkeyErrors");
                var reopenedSettings = (AppSettings)Field(reopened, "_settings");
                Check("second run does not reopen first-run settings", Application.OpenForms.OfType<SettingsForm>().All(f => f.IsDisposed));
                Check("duration and appearance persist across restart", reopenedEngine.DurationSeconds == 600 && reopenedEngine.RemainingSeconds == 600 && reopenedAnchor.DisplayText == "10:00" && reopenedAnchor.BackColor == Color.FromArgb(28, 52, 84));
                Check("background opacity and finish-message settings persist", reopenedSettings.BackgroundOpacityPercent == 72 && reopenedSettings.FinishMessageEnabled && reopenedSettings.FinishMessageDurationSeconds == 4 && reopenedSettings.FinishMessagePersistent == false && reopenedSettings.FinishMessageFontSize == 72 && Math.Abs(reopenedSettings.FinishMessageOutlineThickness - 1.0) < 0.001 && reopenedSettings.FinishMessageTextColor == "#FFDD99" && reopenedSettings.FinishMessageOutlineColor == "#781E28" && reopenedSettings.FinishMessageText == "时间到\n请结束发言");
                var customResetWasFree = TryRegister(0x52, ModControl | ModShift | ModNoRepeat);
                Check("rebound hotkeys persist and register on restart", reopenedErrors.Count == 0 && !customResetWasFree);
                if (customResetWasFree) Unregister(0x52);

                // Exercise the last-second path through the real UI timer, controller, tray and anchor.
                var oneSecond = reopenedSettings.Clone();
                oneSecond.DurationSeconds = 1;
                oneSecond.FinishMessageEnabled = true;
                oneSecond.FinishMessagePersistent = false;
                oneSecond.FinishMessageDurationSeconds = 2;
                var warnings = reopened.ApplySettings(oneSecond);
                if (warnings.Count > 0) Console.WriteLine("      warnings: " + string.Join(" | ", warnings));
                Check("one-second test settings apply cleanly", warnings.Count == 0);
                SendHotkey(Field(reopened, "_hotkeys"), HotkeyAction.TogglePause);
                Pump(1300);
                Check("countdown finishes and replaces digits with the finish message", reopenedEngine.Phase == TimerPhase.Finished && reopenedEngine.RemainingSeconds == 0 && reopenedAnchor.IsShowingFinishMessage && reopenedAnchor.DisplayText == "时间到\n请结束发言");
                Check("finish message title reports the finish-message state", reopenedAnchor.Text.Contains("结束提示") && reopenedAnchor.Text.Contains("时间到"));
                Capture(reopenedAnchor, Path.Combine(_outputDirectory, "timer-finish-message.png"));
                CaptureOnCompositeBackdrop(reopenedAnchor.Width, reopenedAnchor.Height, reopenedSettings, "时间到\n请结束发言", true, Path.Combine(_outputDirectory, "timer-finish-message-composite.png"));

                Pump(2200);
                Check("timed finish message gives way to 00:00 after its own duration", reopenedEngine.Phase == TimerPhase.Finished && !reopenedAnchor.IsShowingFinishMessage && reopenedAnchor.DisplayText == "00:00");

                var persistent = ((AppSettings)Field(reopened, "_settings")).Clone();
                persistent.FinishMessagePersistent = true;
                persistent.FinishMessageDurationSeconds = 1;
                warnings = reopened.ApplySettings(persistent);
                Pump(160);
                Check("switching to persistent finish message shows it on the already-finished timer", warnings.Count == 0 && reopenedAnchor.IsShowingFinishMessage && reopenedAnchor.DisplayText == "时间到\n请结束发言");
                Pump(1400);
                Check("persistent finish message remains after its duration would have elapsed", reopenedEngine.Phase == TimerPhase.Finished && reopenedAnchor.IsShowingFinishMessage && reopenedAnchor.DisplayText == "时间到\n请结束发言");
                SendHotkey(Field(reopened, "_hotkeys"), HotkeyAction.TogglePause);
                Pump(120);
                Check("restarting replaces the persistent message with the countdown again", reopenedEngine.Phase == TimerPhase.Running && !reopenedAnchor.IsShowingFinishMessage && reopenedAnchor.DisplayText == "00:01");
                Pump(1200);
                Check("persistent message returns when the restarted countdown ends", reopenedEngine.Phase == TimerPhase.Finished && reopenedAnchor.IsShowingFinishMessage);
                SendHotkey(Field(reopened, "_hotkeys"), HotkeyAction.Reset);
                Pump(150);
                Check("reset dismisses the finish message", reopenedEngine.Phase == TimerPhase.Idle && !reopenedAnchor.IsShowingFinishMessage && reopenedAnchor.DisplayText == "00:01");

                var noMessage = ((AppSettings)Field(reopened, "_settings")).Clone();
                noMessage.FinishMessageEnabled = false;
                noMessage.FinishMessagePersistent = false;
                noMessage.FinishMessageDurationSeconds = 2;
                reopened.ApplySettings(noMessage);
                Pump(120);
                SendHotkey(Field(reopened, "_hotkeys"), HotkeyAction.TogglePause);
                Pump(1300);
                Check("disabling the finish message returns to plain 00:00 at the end", reopenedEngine.Phase == TimerPhase.Finished && !reopenedAnchor.IsShowingFinishMessage && reopenedAnchor.DisplayText == "00:00");

                // A sub-hour preset can be extended past the one-hour boundary with F4.
                // Its hour field must fit, stay on screen, and collapse again after reset.
                var longSettings = ((AppSettings)Field(reopened, "_settings")).Clone();
                longSettings.DurationSeconds = 3599;
                reopened.ApplySettings(longSettings);
                Pump(100);
                var narrowSize = reopenedAnchor.Size;
                SendHotkey(Field(reopened, "_hotkeys"), HotkeyAction.AddMinute);
                Pump(150);
                var workingAreaAfterExtend = Screen.FromControl(reopenedAnchor).WorkingArea;
                Check("adding a minute across one hour formats h:mm:ss", reopenedAnchor.DisplayText == "1:00:59");
                Check("hour format grows the timer window", reopenedAnchor.Width > narrowSize.Width);
                Check("hour format stays inside the working area", reopenedAnchor.Left >= workingAreaAfterExtend.Left && reopenedAnchor.Right <= workingAreaAfterExtend.Right);
                Capture(reopenedAnchor, Path.Combine(_outputDirectory, "timer-hours.png"));
                SendHotkey(Field(reopened, "_hotkeys"), HotkeyAction.Reset);
                Pump(150);
                Check("reset returns to mm:ss and restores the compact window", reopenedAnchor.DisplayText == "59:59" && reopenedAnchor.Width == narrowSize.Width);

                var reopenedExitItem = (ToolStripMenuItem)Field(reopened, "_exitItem");
                reopenedExitItem.PerformClick();
                Pump(100);
                Check("second controller also exits cleanly", reopenedExit);
                reopened.Dispose();
                reopened = null;
            }
            finally
            {
                try { if (controller != null) controller.Dispose(); } catch { }
                try { if (reopened != null) reopened.Dispose(); } catch { }
                try { Pump(100); } catch { }
                foreach (var form in Application.OpenForms.Cast<Form>().ToList())
                {
                    if (form is SettingsForm) ((SettingsForm)form).SuppressClosePromptAndClose();
                }
                try
                {
                    if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true);
                }
                catch
                {
                }
            }
        }

        private static void RunFirstRunChoiceControllerSmoke()
        {
            var dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "first-choice-" + Guid.NewGuid().ToString("N"));
            AppController controller = null;
            try
            {
                string error;
                var created = ConfigLocationResolver.TryCreateInitialSettings(dataDir, out error);
                Check("Choosing a first-run location can pre-create default settings", created && File.Exists(Path.Combine(dataDir, "settings.json")) && string.IsNullOrEmpty(error));

                controller = new AppController(dataDir, true);
                var exitRequested = false;
                controller.ExitRequested += delegate { exitRequested = true; };
                controller.Start();
                Pump(750);
                var openedSettings = Application.OpenForms.OfType<SettingsForm>().FirstOrDefault();
                Check("First-run settings dialog still opens after default config is pre-created", openedSettings != null && openedSettings.Visible);

                ((ToolStripMenuItem)Field(controller, "_exitItem")).PerformClick();
                Pump(100);
                Check("First-run-choice controller exits cleanly", exitRequested);
                controller.Dispose();
                controller = null;
                Pump(120);

                var later = new AppController(dataDir);
                try
                {
                    later.Start();
                    Pump(650);
                    Check("A later run reuses the pre-created config and does not re-prompt", !Application.OpenForms.OfType<SettingsForm>().Any());
                }
                finally
                {
                    later.Dispose();
                    Pump(100);
                }
            }
            finally
            {
                try { if (controller != null) controller.Dispose(); } catch { }
                try { Pump(80); } catch { }
                foreach (var form in Application.OpenForms.Cast<Form>().ToList())
                {
                    if (form is SettingsForm) ((SettingsForm)form).SuppressClosePromptAndClose();
                }
                try { if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true); } catch { }
            }
        }

        private static void RunPresentationAutoSmoke()
        {
            var dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "presentation-auto-" + Guid.NewGuid().ToString("N"));
            AppController controller = null;
            try
            {
                new SettingsStore(dataDir).Save(new AppSettings().Normalize());
                var screens = DisplayInfo.FromActualScreens();
                var snapshot = FullscreenPresentationSnapshot.Inactive();
                Func<FullscreenPresentationSnapshot> presentationProbe = delegate { return snapshot; };
                Func<DisplayTopologySnapshot> topologyProbe = delegate
                {
                    return new DisplayTopologySnapshot { Mode = ProjectionMode.Single, ActiveTargets = screens.Count, ActiveSources = screens.Count };
                };
                controller = new AppController(dataDir, topologyProbe, delegate { return screens; }, presentationProbe);
                var exitRequested = false;
                controller.ExitRequested += delegate { exitRequested = true; };
                controller.Start();
                Pump(650);

                var engine = (TimerEngine)Field(controller, "_engine");
                var hotkeys = Field(controller, "_hotkeys");
                var settings = (AppSettings)Field(controller, "_settings");
                Check("auto presentation timing is enabled by default", settings.AutoStartInPresentationFullscreen);
                Check("idle timer stays idle without a fullscreen presentation", engine.Phase == TimerPhase.Idle);

                snapshot = FullscreenPresentationSnapshot.Active("powerpnt", "Microsoft PowerPoint", "Slide Show");
                Pump(650);
                Check("entering PowerPoint fullscreen starts the countdown automatically", engine.Phase == TimerPhase.Running && engine.RemainingMilliseconds > 0 && engine.RemainingMilliseconds < 300000);
                Check("presentation status reports the active PowerPoint slideshow", ((string)InvokePrivate(controller, "GetPresentationStatusText")).Contains("Microsoft PowerPoint"));

                snapshot = FullscreenPresentationSnapshot.Inactive();
                Pump(650);
                Check("leaving fullscreen pauses the running countdown", engine.Phase == TimerPhase.Paused);
                var paused = engine.RemainingSeconds;
                Pump(300);
                Check("auto-paused timer holds its remaining time", engine.RemainingSeconds == paused);

                snapshot = FullscreenPresentationSnapshot.Active("wpp", "WPS 演示", "WPS 幻灯片放映");
                Pump(650);
                Check("re-entering fullscreen resumes the paused countdown", engine.Phase == TimerPhase.Running);

                SendHotkey(hotkeys, HotkeyAction.Reset);
                Pump(100);
                Check("manual reset during fullscreen stays idle", engine.Phase == TimerPhase.Idle);
                Pump(600);
                Check("staying in fullscreen does not auto-start again after a manual reset", engine.Phase == TimerPhase.Idle);

                SendHotkey(hotkeys, HotkeyAction.TogglePause);
                Pump(100);
                Check("manual start during fullscreen runs", engine.Phase == TimerPhase.Running);
                snapshot = FullscreenPresentationSnapshot.Inactive();
                Pump(650);
                Check("exiting fullscreen pauses a manually started running timer", engine.Phase == TimerPhase.Paused);

                snapshot = FullscreenPresentationSnapshot.Active("soffice.bin", "LibreOffice Impress", "Slideshow");
                Pump(650);
                Check("LibreOffice fullscreen also resumes the countdown", engine.Phase == TimerPhase.Running);
                var disabled = settings.Clone();
                disabled.AutoStartInPresentationFullscreen = false;
                var warnings = controller.ApplySettings(disabled);
                Pump(100);
                snapshot = FullscreenPresentationSnapshot.Inactive();
                Pump(650);
                Check("disabling presentation auto-timing leaves a running timer alone when fullscreen exits", warnings.Count == 0 && !settings.AutoStartInPresentationFullscreen && engine.Phase == TimerPhase.Running);
                snapshot = FullscreenPresentationSnapshot.Active("powerpnt", "Microsoft PowerPoint", "Slide Show");
                Pump(650);
                Check("disabled auto-timing ignores fullscreen transitions", engine.Phase == TimerPhase.Running);

                SendHotkey(hotkeys, HotkeyAction.Reset);
                Pump(100);
                var enabled = settings.Clone();
                enabled.AutoStartInPresentationFullscreen = true;
                controller.ApplySettings(enabled);
                Pump(650);
                Check("enabling auto-timing while already fullscreen does not trigger without a new transition", engine.Phase == TimerPhase.Idle);
                snapshot = FullscreenPresentationSnapshot.Inactive();
                Pump(650);
                snapshot = FullscreenPresentationSnapshot.Active("powerpnt", "Microsoft PowerPoint", "Slide Show");
                Pump(650);
                Check("a fresh fullscreen entry triggers auto-start after re-enabling", engine.Phase == TimerPhase.Running);

                snapshot = FullscreenPresentationSnapshot.Unknown();
                Pump(650);
                Check("unknown detection snapshots are ignored and do not pause the timer", engine.Phase == TimerPhase.Running);
                snapshot = FullscreenPresentationSnapshot.Inactive();
                Pump(650);
                Check("the next reliable inactive snapshot pauses after an unknown sample", engine.Phase == TimerPhase.Paused);
                Check("presentation status reports no fullscreen after exit", ((string)InvokePrivate(controller, "GetPresentationStatusText")).Contains("未检测到"));

                ((ToolStripMenuItem)Field(controller, "_exitItem")).PerformClick();
                Pump(120);
                Check("presentation-auto controller exits cleanly", exitRequested);
                controller.Dispose();
                controller = null;
            }
            finally
            {
                try { if (controller != null) controller.Dispose(); } catch { }
                try { Pump(100); } catch { }
                try { if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true); } catch { }
            }
        }

        private static void SendHotkey(object hotkeyManager, HotkeyAction action)
        {
            var sink = (NativeWindow)Field(hotkeyManager, "_sink");
            if (!PostMessage(sink.Handle, WmHotkey, new IntPtr((int)action), IntPtr.Zero))
            {
                throw new InvalidOperationException("Could not post WM_HOTKEY to the hotkey sink.");
            }
            Pump(40);
        }

        /// <summary>
        /// Exercises the real controller and TimerForm objects against a simulated two-display
        /// desktop and a controllable topology probe. This covers Extend -> Duplicate -> Single
        /// transitions, clamping, dragging the anchor across screens, hide/show and the
        /// auto-mirror switch without needing a physical second monitor or projector.
        /// </summary>
        private static void RunSimulatedProjectionSmoke()
        {
            const string primaryName = @"\\.\DISPLAY1";
            const string secondaryName = @"\\.\DISPLAY2";
            var primary = new DisplayInfo
            {
                DeviceName = primaryName,
                Primary = true,
                Bounds = new Rectangle(0, 0, 1920, 1080),
                WorkingArea = new Rectangle(0, 0, 1920, 1040)
            };
            var secondary = new DisplayInfo
            {
                DeviceName = secondaryName,
                Bounds = new Rectangle(1920, 0, 1280, 720),
                WorkingArea = new Rectangle(1920, 0, 1280, 680)
            };
            var screens = new List<DisplayInfo> { primary, secondary };
            var mode = ProjectionMode.Single;
            Func<DisplayTopologySnapshot> probe = delegate
            {
                switch (mode)
                {
                    case ProjectionMode.Extended:
                        return new DisplayTopologySnapshot { Mode = ProjectionMode.Extended, ActiveTargets = 2, ActiveSources = 2 };
                    case ProjectionMode.Duplicate:
                        return new DisplayTopologySnapshot { Mode = ProjectionMode.Duplicate, ActiveTargets = 2, ActiveSources = 1 };
                    default:
                        return new DisplayTopologySnapshot { Mode = ProjectionMode.Single, ActiveTargets = screens.Count, ActiveSources = screens.Count };
                }
            };

            var dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sim-data-" + Guid.NewGuid().ToString("N"));
            AppController controller = null;
            try
            {
                Directory.CreateDirectory(dataDir);
                new SettingsStore(dataDir).Save(new AppSettings().Normalize());
                controller = new AppController(dataDir, probe, delegate { return screens; });
                controller.ExitRequested += delegate { };
                controller.Start();
                Pump(700);

                var anchor = (TimerForm)Field(controller, "_anchor");
                var hotkeys = Field(controller, "_hotkeys");
                var settings = (AppSettings)Field(controller, "_settings");
                var clones = (IDictionary)Field(controller, "_clones");
                Check("sim: single-screen start has no clones", clones.Count == 0 && anchor.Visible);
                Check("sim: no first-run settings dialog when a config exists", !Application.OpenForms.OfType<SettingsForm>().Any());

                mode = ProjectionMode.Extended;
                Pump(950);
                var expectedClamped = WindowPlacement.PlaceInWorkingArea(
                    settings.AnchorOffsetX,
                    settings.AnchorOffsetY,
                    anchor.Size,
                    secondary.WorkingArea);
                Check("sim: Extend creates one clone on the other active display", clones.Count == 1 && clones.Contains(secondaryName));
                var clone = clones[secondaryName] as TimerForm;
                Check("sim: mirrored timer keeps identical text, size and colors", clone != null && clone.Visible && clone.DisplayText == anchor.DisplayText && clone.Size == anchor.Size && clone.BackColor == anchor.BackColor);
                Check("sim: smaller secondary display clamps the mirrored timer on screen", clone != null && clone.Location == expectedClamped && clone.Bounds.Right <= secondary.WorkingArea.Right && clone.Bounds.Bottom <= secondary.WorkingArea.Bottom);

                // Drag the anchor across the seam into the secondary display.
                anchor.Location = new Point(2020, 150);
                InvokePrivate(controller, "OnAnchorDragCompleted");
                Pump(180);
                var afterDragClone = clones.Contains(primaryName) ? clones[primaryName] as TimerForm : null;
                Check("sim: moving the anchor to another screen moves the mirror to the old screen", clones.Count == 1 && afterDragClone != null && !clones.Contains(secondaryName));
                Check("sim: anchor remembers the new screen and relative offset", settings.AnchorDeviceName == secondaryName && settings.AnchorOffsetX == 100 && settings.AnchorOffsetY == 150 && anchor.Location == new Point(2020, 150));
                Check("sim: mirror and anchor share the same relative desktop position", afterDragClone != null && WindowPlacement.RelativeOffset(afterDragClone.Bounds, primary.WorkingArea) == new Point(100, 150));

                // Duplicate mode: both displays stay active, the extra timer must vanish,
                // while the anchor stays exactly where it was on the secondary display.
                mode = ProjectionMode.Duplicate;
                Pump(950);
                Check("sim: switching to Duplicate destroys the clone", clones.Count == 0);
                Check("sim: Duplicate leaves the anchor at its current screen position", anchor.Visible && anchor.Location == new Point(2020, 150) && settings.AnchorDeviceName == secondaryName);

                // PC-screen-only: the secondary display disappears from the desktop. The
                // anchor must be rescued onto the remaining primary screen, not stranded.
                screens.Remove(secondary);
                mode = ProjectionMode.Single;
                Pump(950);
                var rescued = WindowPlacement.ClampIntoWorkingArea(anchor.Bounds, primary.WorkingArea);
                Check("sim: turning projection off keeps exactly one visible anchor timer", clones.Count == 0 && anchor.Visible);
                Check("sim: disconnected anchor is rescued inside the primary working area", anchor.Bounds.Left >= 0 && anchor.Bounds.Top >= 0 && anchor.Bounds.Right <= primary.WorkingArea.Right && anchor.Bounds.Bottom <= primary.WorkingArea.Bottom && settings.AnchorDeviceName == primaryName);
                Check("sim: rescued anchor keeps its old offset when it fits", anchor.Location == new Point(100, 150) && rescued.Location == anchor.Location);

                // Reconnect and Extend again: mirror appears at the same relative offset.
                screens.Add(secondary);
                mode = ProjectionMode.Extended;
                Pump(950);
                var reExtendedClone = clones.Contains(secondaryName) ? clones[secondaryName] as TimerForm : null;
                Check("sim: Extend after reconnect rebuilds the mirror", clones.Count == 1 && reExtendedClone != null && reExtendedClone.Visible);
                Check("sim: rebuilt mirror uses the same canvas position and style", reExtendedClone != null && reExtendedClone.Location == new Point(1920 + 100, 150) && reExtendedClone.Size == anchor.Size && reExtendedClone.BackColor == anchor.BackColor);

                SendHotkey(hotkeys, HotkeyAction.ToggleVisible);
                Pump(120);
                Check("sim: hiding the timer removes the mirror too", !anchor.Visible && clones.Count == 0);
                SendHotkey(hotkeys, HotkeyAction.ToggleVisible);
                Pump(160);
                Check("sim: showing the timer rebuilds the mirror while still in Extend", anchor.Visible && clones.Count == 1 && clones.Contains(secondaryName));

                var mirrorOff = settings.Clone();
                mirrorOff.AutoMirrorInExtended = false;
                var offWarnings = controller.ApplySettings(mirrorOff);
                Pump(150);
                Check("sim: disabling auto-mirror destroys the clone but keeps the anchor", offWarnings.Count == 0 && clones.Count == 0 && anchor.Visible);
                var mirrorOn = ((AppSettings)Field(controller, "_settings")).Clone();
                mirrorOn.AutoMirrorInExtended = true;
                controller.ApplySettings(mirrorOn);
                Pump(160);
                Check("sim: enabling auto-mirror restores the clone in Extend", clones.Count == 1 && clones.Contains(secondaryName));

                var exitItem = (ToolStripMenuItem)Field(controller, "_exitItem");
                exitItem.PerformClick();
                Pump(120);
                controller.Dispose();
                controller = null;
            }
            finally
            {
                try { if (controller != null) controller.Dispose(); } catch { }
                try { Pump(80); } catch { }
                try { if (Directory.Exists(dataDir)) Directory.Delete(dataDir, true); } catch { }
            }
        }

        private static bool TryRegister(int virtualKey, int modifiers)
        {
            var ok = RegisterHotKey(IntPtr.Zero, 0x4E21, modifiers, (uint)virtualKey);
            if (ok) return true;
            return false;
        }

        private static void Unregister(int virtualKey)
        {
            UnregisterHotKey(IntPtr.Zero, 0x4E21);
        }

        private static void Pump(int milliseconds)
        {
            var stopwatch = Stopwatch.StartNew();
            do
            {
                Application.DoEvents();
                Thread.Sleep(12);
            }
            while (stopwatch.ElapsedMilliseconds < milliseconds);
        }

        private static void Capture(Control control, string path)
        {
            control.Refresh();
            Pump(60);
            using (var bitmap = new Bitmap(Math.Max(1, control.Width), Math.Max(1, control.Height), PixelFormat.Format32bppArgb))
            {
                control.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                bitmap.Save(path, ImageFormat.Png);
            }
            Console.WriteLine("      screenshot: " + path);
        }

        private static IEnumerable<string> AllControlTexts(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child.Text;
                foreach (var nested in AllControlTexts(child)) yield return nested;
            }
        }

        private static void CaptureNative(Control control, string path)
        {
            Pump(40);
            using (var bitmap = new Bitmap(Math.Max(1, control.Width), Math.Max(1, control.Height), PixelFormat.Format32bppArgb))
            {
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    var hdc = graphics.GetHdc();
                    bool rendered;
                    try
                    {
                        rendered = PrintWindow(control.Handle, hdc, 2);
                    }
                    finally
                    {
                        graphics.ReleaseHdc(hdc);
                    }
                    if (!rendered) return;
                }
                bitmap.Save(path, ImageFormat.Png);
            }
            Console.WriteLine("      native screenshot: " + path);
        }

        private static Bitmap RenderToBitmap(Size size, string text, AppSettings settings, bool isFinishMessage)
        {
            var bitmap = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), PixelFormat.Format32bppPArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                TimerRenderer.Render(graphics, new RectangleF(0, 0, bitmap.Width, bitmap.Height), text, settings, UiTheme.SystemScale, isFinishMessage);
            }
            return bitmap;
        }

        private static void CaptureOnCompositeBackdrop(int width, int height, AppSettings settings, string text, bool isFinishMessage, string path)
        {
            using (var bitmap = new Bitmap(Math.Max(1, width), Math.Max(1, height), PixelFormat.Format32bppPArgb))
            using (var graphics = Graphics.FromImage(bitmap))
            using (var gradient = new LinearGradientBrush(new Rectangle(0, 0, bitmap.Width, bitmap.Height), Color.FromArgb(31, 82, 120), Color.FromArgb(231, 166, 117), 18f))
            using (var glow = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.FillRectangle(gradient, 0, 0, bitmap.Width, bitmap.Height);
                graphics.FillEllipse(glow, bitmap.Width * 0.62f, -bitmap.Height * 0.35f, bitmap.Width * 0.55f, bitmap.Width * 0.55f);
                graphics.FillEllipse(glow, -bitmap.Width * 0.12f, bitmap.Height * 0.55f, bitmap.Width * 0.42f, bitmap.Width * 0.42f);
                TimerRenderer.Render(graphics, new RectangleF(0, 0, bitmap.Width, bitmap.Height), text, settings, UiTheme.SystemScale, isFinishMessage);
                bitmap.Save(path, ImageFormat.Png);
            }
            Console.WriteLine("      composite screenshot: " + path);
        }

        private static void Check(string description, bool condition)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("PASS  " + description);
            }
            else
            {
                _failed++;
                Console.WriteLine("FAIL  " + description);
            }
        }

        private static void ClearNumericInput(NumericUpDown input, Control focusTarget)
        {
            input.Focus();
            Pump(40);
            input.Text = "";
            focusTarget.Focus();
            Pump(80);
        }

        private static object Field(object target, string name)
        {
            var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null) throw new MissingFieldException(target.GetType().FullName, name);
            return field.GetValue(target);
        }

        private static void SetField(object target, string name, object value)
        {
            var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null) throw new MissingFieldException(target.GetType().FullName, name);
            field.SetValue(target, value);
        }

        private static object InvokePrivate(object target, string name)
        {
            var method = target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
            if (method == null) throw new MissingMethodException(target.GetType().FullName, name);
            return method.Invoke(target, null);
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hWnd, int index);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(NativePoint point);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }
    }
}
