using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace SyTra.Windows.Services
{
    public sealed class HotkeyService : IDisposable
    {
        private const int WM_HOTKEY = 0x0312;

        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_SHIFT = 0x0004;
        private const uint MOD_WIN = 0x0008;
        private const uint MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly HwndSource _hwndSource;
        private readonly Dictionary<int, Action> _callbacks = new Dictionary<int, Action>();
        private int _nextId = 9000;
        private bool _disposed;

        public HotkeyService()
        {
            var parameters = new HwndSourceParameters("SyTraHotkeySink")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0
            };

            _hwndSource = new HwndSource(parameters);
            _hwndSource.AddHook(WndProc);
        }

        public bool Register(string hotkeyText, Action callback)
        {
            if (_disposed || callback == null) return false;
            if (!TryParseHotkey(hotkeyText, out uint modifiers, out uint vk))
                return false;

            int id = _nextId++;
            if (RegisterHotKey(_hwndSource.Handle, id, modifiers | MOD_NOREPEAT, vk))
            {
                _callbacks[id] = callback;
                return true;
            }
            return false;
        }

        public void UnregisterAll()
        {
            foreach (int id in _callbacks.Keys)
            {
                UnregisterHotKey(_hwndSource.Handle, id);
            }
            _callbacks.Clear();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (_callbacks.TryGetValue(id, out var action))
                {
                    handled = true;
                    action.Invoke();
                }
            }
            return IntPtr.Zero;
        }

        public static bool TryParseHotkey(string hotkeyText, out uint modifiers, out uint vk)
        {
            modifiers = 0;
            vk = 0;

            if (string.IsNullOrWhiteSpace(hotkeyText))
                return false;

            string[] parts = hotkeyText.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0)
                return false;

            Key mainKey = Key.None;
            foreach (string part in parts)
            {
                switch (part.ToLowerInvariant())
                {
                    case "alt":
                        modifiers |= MOD_ALT;
                        break;
                    case "ctrl":
                    case "control":
                        modifiers |= MOD_CONTROL;
                        break;
                    case "shift":
                        modifiers |= MOD_SHIFT;
                        break;
                    case "win":
                        modifiers |= MOD_WIN;
                        break;
                    default:
                        if (Enum.TryParse<Key>(part, ignoreCase: true, out var parsedKey))
                        {
                            mainKey = parsedKey;
                        }
                        break;
                }
            }

            if (mainKey == Key.None)
                return false;

            vk = (uint)KeyInterop.VirtualKeyFromKey(mainKey);
            return vk != 0;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            UnregisterAll();
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
        }
    }
}