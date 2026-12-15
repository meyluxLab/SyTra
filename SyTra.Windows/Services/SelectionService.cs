using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;

namespace SyTra.Windows.Services
{
    public sealed class SelectionService
    {
        private const ushort VK_CONTROL = 0x11;
        private const ushort VK_C = 0x43;
        private const int VK_MENU = 0x12;

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        [DllImport("user32.dll")]
        private static extern uint GetClipboardSequenceNumber();

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        public static Point GetCursorScreenPoint()
        {
            return GetCursorPos(out var pt)
                ? new Point(pt.X, pt.Y)
                : new Point(200, 200);
        }

        public async Task<string> GetSelectedTextAsync()
        {
            // صبر کوتاه تا کلید Alt رها شود و با Ctrl+C تداخل نکند
            for (int i = 0; i < 12; i++)
            {
                if ((GetAsyncKeyState(VK_MENU) & 0x8000) == 0)
                    break;
                await Task.Delay(25);
            }

            string? previousClipboardText = TryGetClipboardText();
            uint seqBefore = GetClipboardSequenceNumber();

            SendCtrlC();

            // انتظار هوشمند برای آپدیت کلیپ‌بورد توسط برنامه فعال
            bool updated = false;
            for (int i = 0; i < 12; i++)
            {
                await Task.Delay(25);
                if (GetClipboardSequenceNumber() != seqBefore)
                {
                    updated = true;
                    break;
                }
            }

            if (!updated)
                return string.Empty;

            await Task.Delay(25);
            string? selectedText = TryGetClipboardText();

            // بازگرداندن متن قبلی کلیپ‌بورد تا محتوای کاربر خراب نشود
            if (!string.IsNullOrEmpty(previousClipboardText) && !string.IsNullOrEmpty(selectedText))
            {
                _ = RestoreClipboardLaterAsync(previousClipboardText);
            }

            return selectedText?.Trim() ?? string.Empty;
        }

        private static async Task RestoreClipboardLaterAsync(string oldText)
        {
            await Task.Delay(120);
            TrySetClipboardText(oldText);
        }

        private static void SendCtrlC()
        {
            var inputs = new INPUT[]
            {
                CreateKeyInput(VK_CONTROL, false),
                CreateKeyInput(VK_C, false),
                CreateKeyInput(VK_C, true),
                CreateKeyInput(VK_CONTROL, true)
            };

            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        }

        private static INPUT CreateKeyInput(ushort vk, bool keyUp)
        {
            return new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = 0,
                        dwFlags = keyUp ? KEYEVENTF_KEYUP : 0,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
        }

        private static string? TryGetClipboardText()
        {
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    if (Clipboard.ContainsText())
                        return Clipboard.GetText();
                    return null;
                }
                catch
                {
                    System.Threading.Thread.Sleep(20);
                }
            }
            return null;
        }

        private static void TrySetClipboardText(string text)
        {
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    Clipboard.SetText(text);
                    return;
                }
                catch
                {
                    System.Threading.Thread.Sleep(20);
                }
            }
        }
    }
}