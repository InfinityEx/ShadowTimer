using System;
using System.Drawing;
using System.Web.Script.Serialization;

namespace ShadowTimer.Core
{
    public sealed class HotkeySetting
    {
        public bool Ctrl { get; set; }
        public bool Alt { get; set; }
        public bool Shift { get; set; }
        public bool Win { get; set; }
        public string Key { get; set; }

        public HotkeySetting Clone()
        {
            return new HotkeySetting { Ctrl = Ctrl, Alt = Alt, Shift = Shift, Win = Win, Key = Key };
        }

        [ScriptIgnore]
        public bool HasModifier
        {
            get { return Ctrl || Alt || Shift || Win; }
        }
    }

    public sealed class AppSettings
    {
        public int DurationSeconds { get; set; } = 300;
        public string BackgroundColor { get; set; } = "#14213D";
        public string TextColor { get; set; } = "#FFFFFF";
        public string OutlineColor { get; set; } = "#07111F";
        public double OutlineThickness { get; set; } = 2.0;
        public int FontSize { get; set; } = 120;
        public int OpacityPercent { get; set; } = 100;
        public int BackgroundOpacityPercent { get; set; } = 100;
        public bool FinishMessageEnabled { get; set; } = true;
        public string FinishMessageText { get; set; } = "时间到";
        public int FinishMessageDurationSeconds { get; set; } = 10;
        public bool FinishMessagePersistent { get; set; }
        public string FinishMessageTextColor { get; set; } = "#FDE68A";
        public string FinishMessageOutlineColor { get; set; } = "#07111F";
        public double FinishMessageOutlineThickness { get; set; } = 2.0;
        public int FinishMessageFontSize { get; set; } = 84;
        public bool TopMost { get; set; } = true;
        public bool AutoMirrorInExtended { get; set; } = true;
        public bool AutoStartInPresentationFullscreen { get; set; } = true;
        public bool StartWithWindows { get; set; }
        public string AnchorDeviceName { get; set; } = "";
        public int AnchorOffsetX { get; set; } = -1;
        public int AnchorOffsetY { get; set; } = -1;

        public HotkeySetting HotkeyTogglePause { get; set; } = new HotkeySetting { Ctrl = true, Key = "F1" };
        public HotkeySetting HotkeyReset { get; set; } = new HotkeySetting { Ctrl = true, Key = "F2" };
        public HotkeySetting HotkeyToggleVisible { get; set; } = new HotkeySetting { Ctrl = true, Key = "F3" };
        public HotkeySetting HotkeyAddMinute { get; set; } = new HotkeySetting { Ctrl = true, Key = "F4" };

        public AppSettings Normalize()
        {
            DurationSeconds = Math.Max(1, Math.Min(TimeFormat.MaxDurationSeconds, DurationSeconds));
            BackgroundColor = NormalizeHex(BackgroundColor, "#14213D");
            TextColor = NormalizeHex(TextColor, "#FFFFFF");
            OutlineColor = NormalizeHex(OutlineColor, "#07111F");
            if (double.IsNaN(OutlineThickness) || double.IsInfinity(OutlineThickness)) OutlineThickness = 2.0;
            OutlineThickness = Math.Max(0, Math.Min(8, OutlineThickness));
            FontSize = Math.Max(36, Math.Min(220, FontSize));
            OpacityPercent = Math.Max(30, Math.Min(100, OpacityPercent));
            BackgroundOpacityPercent = Math.Max(0, Math.Min(100, BackgroundOpacityPercent));
            FinishMessageText = LimitFinishMessageText(FinishMessageText);
            FinishMessageDurationSeconds = Math.Max(1, Math.Min(TimeFormat.MaxDurationSeconds, FinishMessageDurationSeconds));
            FinishMessageTextColor = NormalizeHex(FinishMessageTextColor, "#FDE68A");
            FinishMessageOutlineColor = NormalizeHex(FinishMessageOutlineColor, "#07111F");
            if (double.IsNaN(FinishMessageOutlineThickness) || double.IsInfinity(FinishMessageOutlineThickness)) FinishMessageOutlineThickness = 2.0;
            FinishMessageOutlineThickness = Math.Max(0, Math.Min(8, FinishMessageOutlineThickness));
            FinishMessageFontSize = Math.Max(24, Math.Min(220, FinishMessageFontSize));
            AnchorDeviceName = AnchorDeviceName ?? "";
            AnchorOffsetX = Math.Max(-1, Math.Min(100000, AnchorOffsetX));
            AnchorOffsetY = Math.Max(-1, Math.Min(100000, AnchorOffsetY));

            HotkeyTogglePause = HotkeyCatalog.Normalize(HotkeyTogglePause, HotkeyAction.TogglePause);
            HotkeyReset = HotkeyCatalog.Normalize(HotkeyReset, HotkeyAction.Reset);
            HotkeyToggleVisible = HotkeyCatalog.Normalize(HotkeyToggleVisible, HotkeyAction.ToggleVisible);
            HotkeyAddMinute = HotkeyCatalog.Normalize(HotkeyAddMinute, HotkeyAction.AddMinute);
            return this;
        }

        public AppSettings Clone()
        {
            return new AppSettings
            {
                DurationSeconds = DurationSeconds,
                BackgroundColor = BackgroundColor,
                TextColor = TextColor,
                OutlineColor = OutlineColor,
                OutlineThickness = OutlineThickness,
                FontSize = FontSize,
                OpacityPercent = OpacityPercent,
                BackgroundOpacityPercent = BackgroundOpacityPercent,
                FinishMessageEnabled = FinishMessageEnabled,
                FinishMessageText = FinishMessageText,
                FinishMessageDurationSeconds = FinishMessageDurationSeconds,
                FinishMessagePersistent = FinishMessagePersistent,
                FinishMessageTextColor = FinishMessageTextColor,
                FinishMessageOutlineColor = FinishMessageOutlineColor,
                FinishMessageOutlineThickness = FinishMessageOutlineThickness,
                FinishMessageFontSize = FinishMessageFontSize,
                TopMost = TopMost,
                AutoMirrorInExtended = AutoMirrorInExtended,
                AutoStartInPresentationFullscreen = AutoStartInPresentationFullscreen,
                StartWithWindows = StartWithWindows,
                AnchorDeviceName = AnchorDeviceName,
                AnchorOffsetX = AnchorOffsetX,
                AnchorOffsetY = AnchorOffsetY,
                HotkeyTogglePause = HotkeyTogglePause != null ? HotkeyTogglePause.Clone() : new HotkeySetting(),
                HotkeyReset = HotkeyReset != null ? HotkeyReset.Clone() : new HotkeySetting(),
                HotkeyToggleVisible = HotkeyToggleVisible != null ? HotkeyToggleVisible.Clone() : new HotkeySetting(),
                HotkeyAddMinute = HotkeyAddMinute != null ? HotkeyAddMinute.Clone() : new HotkeySetting()
            };
        }

        public static string LimitFinishMessageText(string text)
        {
            text = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
            if (text.Length <= 120) return text;
            return text.Substring(0, 120);
        }

        public static string NormalizeHex(string value, string fallback)
        {
            Color parsed;
            if (string.IsNullOrWhiteSpace(value) || !TryParseColor(value, out parsed))
            {
                parsed = ColorTranslator.FromHtml(fallback);
            }

            return string.Format("#{0:X2}{1:X2}{2:X2}", parsed.R, parsed.G, parsed.B);
        }

        public static Color ParseColor(string value, string fallback)
        {
            Color parsed;
            if (!string.IsNullOrWhiteSpace(value) && TryParseColor(value, out parsed)) return parsed;
            return ColorTranslator.FromHtml(fallback);
        }

        public static string ToHex(Color color)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
        }

        private static bool TryParseColor(string value, out Color color)
        {
            try
            {
                color = ColorTranslator.FromHtml(value.Trim());
                return !color.IsEmpty;
            }
            catch
            {
                color = Color.Empty;
                return false;
            }
        }
    }
}
