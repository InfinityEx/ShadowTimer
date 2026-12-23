using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace ShadowTimer.Core
{
    public enum HotkeyAction
    {
        TogglePause = 1,
        Reset = 2,
        ToggleVisible = 3,
        AddMinute = 4
    }

    public sealed class HotkeyKeyOption
    {
        public string Id { get; set; }
        public Keys Key { get; set; }
        public string Label { get; set; }
        public bool CanStandAlone { get; set; }
    }

    public static class HotkeyCatalog
    {
        public const int ModAlt = 0x0001;
        public const int ModControl = 0x0002;
        public const int ModShift = 0x0004;
        public const int ModWin = 0x0008;
        public const int ModNoRepeat = 0x4000;

        public static readonly HotkeyAction[] Actions =
        {
            HotkeyAction.TogglePause,
            HotkeyAction.Reset,
            HotkeyAction.ToggleVisible,
            HotkeyAction.AddMinute
        };

        public static readonly IReadOnlyList<HotkeyKeyOption> All = BuildOptions();

        public static HotkeyKeyOption FindKey(string id)
        {
            return All.FirstOrDefault(k => string.Equals(k.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        public static string ActionLabel(HotkeyAction action)
        {
            switch (action)
            {
                case HotkeyAction.TogglePause: return "开始 / 暂停";
                case HotkeyAction.Reset: return "重置为设定时长";
                case HotkeyAction.ToggleVisible: return "显示 / 隐藏计时器";
                case HotkeyAction.AddMinute: return "延长 1 分钟";
                default: return action.ToString();
            }
        }

        public static HotkeySetting Default(HotkeyAction action)
        {
            switch (action)
            {
                case HotkeyAction.TogglePause: return new HotkeySetting { Ctrl = true, Key = "F1" };
                case HotkeyAction.Reset: return new HotkeySetting { Ctrl = true, Key = "F2" };
                case HotkeyAction.ToggleVisible: return new HotkeySetting { Ctrl = true, Key = "F3" };
                case HotkeyAction.AddMinute: return new HotkeySetting { Ctrl = true, Key = "F4" };
                default: throw new ArgumentOutOfRangeException("action");
            }
        }

        /// <summary>
        /// Old releases used bare F1–F4 as their defaults. When loading such a saved
        /// configuration, add Ctrl to exactly those legacy defaults so the new safe
        /// defaults take effect after an upgrade. Custom combinations are not touched.
        /// </summary>
        public static void UpgradeLegacyBareDefaults(AppSettings settings)
        {
            if (settings == null) return;
            UpgradeLegacyBareDefault(settings.HotkeyTogglePause, "F1");
            UpgradeLegacyBareDefault(settings.HotkeyReset, "F2");
            UpgradeLegacyBareDefault(settings.HotkeyToggleVisible, "F3");
            UpgradeLegacyBareDefault(settings.HotkeyAddMinute, "F4");
        }

        private static void UpgradeLegacyBareDefault(HotkeySetting hotkey, string legacyKey)
        {
            if (hotkey == null || hotkey.Ctrl || hotkey.Alt || hotkey.Shift || hotkey.Win) return;
            if (string.Equals(hotkey.Key, legacyKey, StringComparison.OrdinalIgnoreCase)) hotkey.Ctrl = true;
        }

        public static HotkeySetting Get(AppSettings settings, HotkeyAction action)
        {
            switch (action)
            {
                case HotkeyAction.TogglePause: return settings.HotkeyTogglePause;
                case HotkeyAction.Reset: return settings.HotkeyReset;
                case HotkeyAction.ToggleVisible: return settings.HotkeyToggleVisible;
                case HotkeyAction.AddMinute: return settings.HotkeyAddMinute;
                default: return new HotkeySetting();
            }
        }

        public static void Set(AppSettings settings, HotkeyAction action, HotkeySetting hotkey)
        {
            switch (action)
            {
                case HotkeyAction.TogglePause: settings.HotkeyTogglePause = hotkey; break;
                case HotkeyAction.Reset: settings.HotkeyReset = hotkey; break;
                case HotkeyAction.ToggleVisible: settings.HotkeyToggleVisible = hotkey; break;
                case HotkeyAction.AddMinute: settings.HotkeyAddMinute = hotkey; break;
            }
        }

        public static HotkeySetting Normalize(HotkeySetting hotkey, HotkeyAction action)
        {
            var fallback = Default(action);
            if (hotkey == null) return fallback;
            var option = FindKey(hotkey.Key);
            if (option == null) return fallback;
            var normalized = hotkey.Clone();
            normalized.Key = option.Id;
            if (!option.CanStandAlone && !normalized.HasModifier) normalized.Ctrl = true;
            if (IsReserved(normalized)) return fallback;
            return normalized;
        }

        public static string Format(HotkeySetting hotkey)
        {
            if (hotkey == null) return "";
            var option = FindKey(hotkey.Key);
            var parts = new List<string>();
            if (hotkey.Ctrl) parts.Add("Ctrl");
            if (hotkey.Alt) parts.Add("Alt");
            if (hotkey.Shift) parts.Add("Shift");
            if (hotkey.Win) parts.Add("Win");
            parts.Add(option != null ? option.Label : "?");
            return string.Join(" + ", parts);
        }

        public static int RegisterModifiers(HotkeySetting hotkey)
        {
            var mods = 0;
            if (hotkey.Alt) mods |= ModAlt;
            if (hotkey.Ctrl) mods |= ModControl;
            if (hotkey.Shift) mods |= ModShift;
            if (hotkey.Win) mods |= ModWin;
            return mods;
        }

        public static uint VirtualKey(HotkeySetting hotkey)
        {
            var option = FindKey(hotkey.Key);
            return option == null ? 0u : (uint)option.Key;
        }

        public static bool IsReserved(HotkeySetting hotkey)
        {
            if (hotkey == null) return true;
            var key = FindKey(hotkey.Key);
            if (key == null) return true;
            var k = key.Key;
            if (k == Keys.F4 && hotkey.Alt && !hotkey.Ctrl && !hotkey.Shift && !hotkey.Win) return true;
            if (k == Keys.Tab && hotkey.Alt) return true;
            if (k == Keys.Escape && hotkey.Ctrl) return true;
            if (k == Keys.Escape && hotkey.Ctrl && hotkey.Shift) return true;
            if (k == Keys.Escape && hotkey.Alt) return true;
            if (k == Keys.Delete && hotkey.Ctrl && hotkey.Alt) return true;
            if (k == Keys.L && hotkey.Win && !hotkey.Ctrl && !hotkey.Alt && !hotkey.Shift) return true;
            return false;
        }

        public static List<string> Validate(AppSettings settings)
        {
            var errors = new List<string>();
            var seen = new Dictionary<string, HotkeyAction>(StringComparer.OrdinalIgnoreCase);
            foreach (var action in Actions)
            {
                var hotkey = Get(settings, action);
                var option = hotkey == null ? null : FindKey(hotkey.Key);
                var label = ActionLabel(action);
                if (hotkey == null || option == null)
                {
                    errors.Add("“" + label + "”的按键无效，请重新选择。");
                    continue;
                }

                if (!option.CanStandAlone && !hotkey.HasModifier)
                {
                    errors.Add("“" + label + "”使用 " + option.Label + " 时，需要搭配 Ctrl、Alt、Shift 或 Win。");
                }

                if (IsReserved(hotkey))
                {
                    errors.Add("“" + Format(hotkey) + "”是系统保留组合，请更换。");
                }

                var text = Format(hotkey);
                if (seen.ContainsKey(text))
                {
                    errors.Add("“" + label + "”与“" + ActionLabel(seen[text]) + "”不能使用相同的快捷键 " + text + "。");
                }
                else
                {
                    seen[text] = action;
                }
            }

            return errors.Distinct().ToList();
        }

        private static IReadOnlyList<HotkeyKeyOption> BuildOptions()
        {
            var list = new List<HotkeyKeyOption>();
            for (var i = 1; i <= 12; i++)
            {
                var key = (Keys)((int)Keys.F1 + i - 1);
                list.Add(new HotkeyKeyOption { Id = "F" + i, Key = key, Label = "F" + i, CanStandAlone = true });
            }

            for (var c = 'A'; c <= 'Z'; c++)
            {
                list.Add(new HotkeyKeyOption { Id = c.ToString(), Key = (Keys)c, Label = c.ToString() });
            }

            for (var d = 0; d <= 9; d++)
            {
                var key = (Keys)((int)Keys.D0 + d);
                list.Add(new HotkeyKeyOption { Id = "D" + d, Key = key, Label = d.ToString() });
            }

            list.Add(new HotkeyKeyOption { Id = "Space", Key = Keys.Space, Label = "空格" });
            list.Add(new HotkeyKeyOption { Id = "Enter", Key = Keys.Enter, Label = "回车" });
            list.Add(new HotkeyKeyOption { Id = "Tab", Key = Keys.Tab, Label = "Tab" });
            list.Add(new HotkeyKeyOption { Id = "Escape", Key = Keys.Escape, Label = "Esc" });
            list.Add(new HotkeyKeyOption { Id = "Backspace", Key = Keys.Back, Label = "退格" });
            list.Add(new HotkeyKeyOption { Id = "Insert", Key = Keys.Insert, Label = "Insert" });
            list.Add(new HotkeyKeyOption { Id = "Delete", Key = Keys.Delete, Label = "Delete" });
            list.Add(new HotkeyKeyOption { Id = "Home", Key = Keys.Home, Label = "Home" });
            list.Add(new HotkeyKeyOption { Id = "End", Key = Keys.End, Label = "End" });
            list.Add(new HotkeyKeyOption { Id = "PageUp", Key = Keys.PageUp, Label = "PageUp" });
            list.Add(new HotkeyKeyOption { Id = "PageDown", Key = Keys.PageDown, Label = "PageDown" });
            list.Add(new HotkeyKeyOption { Id = "Up", Key = Keys.Up, Label = "↑" });
            list.Add(new HotkeyKeyOption { Id = "Down", Key = Keys.Down, Label = "↓" });
            list.Add(new HotkeyKeyOption { Id = "Left", Key = Keys.Left, Label = "←" });
            list.Add(new HotkeyKeyOption { Id = "Right", Key = Keys.Right, Label = "→" });
            return list;
        }
    }
}
