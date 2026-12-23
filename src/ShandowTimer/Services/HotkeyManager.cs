using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ShandowTimer.Core;

namespace ShandowTimer.Services
{
    /// <summary>Owns a hidden native message window and all currently registered global hotkeys.</summary>
    public sealed class HotkeyManager : IDisposable
    {
        private readonly Action<HotkeyAction> _onPressed;
        private readonly HotkeySink _sink;
        private readonly List<int> _registeredIds = new List<int>();
        private bool _disposed;

        public HotkeyManager(Action<HotkeyAction> onPressed)
        {
            _onPressed = onPressed;
            _sink = new HotkeySink();
            _sink.CreateHandle(new CreateParams
            {
                Caption = "ShandowTimer.HotkeySink",
                X = 0,
                Y = 0,
                Width = 0,
                Height = 0
            });
            _sink.HotkeyPressed += OnHotkeyPressed;
        }

        public List<string> RegisterAll(AppSettings settings)
        {
            var errors = new List<string>();
            UnregisterAll();
            foreach (var action in HotkeyCatalog.Actions)
            {
                var hotkey = HotkeyCatalog.Get(settings, action);
                var id = (int)action;
                var modifiers = HotkeyCatalog.RegisterModifiers(hotkey) | HotkeyCatalog.ModNoRepeat;
                var virtualKey = HotkeyCatalog.VirtualKey(hotkey);
                if (virtualKey == 0)
                {
                    errors.Add(HotkeyCatalog.ActionLabel(action) + "：按键无效");
                    continue;
                }

                if (NativeMethods.RegisterHotKey(_sink.Handle, id, modifiers, virtualKey))
                {
                    _registeredIds.Add(id);
                    continue;
                }

                var error = Marshal.GetLastWin32Error();
                errors.Add(HotkeyCatalog.ActionLabel(action) + "（" + HotkeyCatalog.Format(hotkey) + "）：" + DescribeError(error));
            }

            return errors;
        }

        public void UnregisterAll()
        {
            if (_sink.Handle == IntPtr.Zero) return;
            foreach (var id in _registeredIds)
            {
                NativeMethods.UnregisterHotKey(_sink.Handle, id);
            }
            _registeredIds.Clear();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UnregisterAll();
            _sink.HotkeyPressed -= OnHotkeyPressed;
            _sink.DestroyHandle();
        }

        private void OnHotkeyPressed(int id)
        {
            var action = (HotkeyAction)id;
            if (Enum.IsDefined(typeof(HotkeyAction), action) && _onPressed != null)
            {
                _onPressed(action);
            }
        }

        private static string DescribeError(int error)
        {
            if (error == 1409) return "已被其他程序占用";
            if (error == 1400) return "按键组合无效";
            try
            {
                return new Win32Exception(error).Message;
            }
            catch
            {
                return "注册失败（错误 " + error + "）";
            }
        }

        private sealed class HotkeySink : NativeWindow
        {
            public event Action<int> HotkeyPressed;

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == NativeMethods.WmHotkey)
                {
                    var handler = HotkeyPressed;
                    if (handler != null) handler(m.WParam.ToInt32());
                    return;
                }

                base.WndProc(ref m);
            }
        }
    }
}
