using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace TalkTo
{
    // All entry points, including Dispose, are called on the window's UI thread.
    internal sealed class WindowBridge : IDisposable
    {
        private readonly Window window;
        private readonly Action<bool> onHotkey;
        private readonly Action onClipboardHotkey;
        private readonly IntPtr handle;
        private readonly HwndSource source;
        private Target target;
        private bool disposed, pasting;

        private const int HotkeyId = 0x4171, ClipboardHotkeyId = 0x4172, WmHotkey = 0x0312;
        private const uint Alt = 1, Control = 2, NoRepeat = 0x4000;
        private static string ManualPaste
        {
            get
            {
                return Ui.Text("Текст скопирован. Поставь курсор в нужное поле и нажми Ctrl + V.",
                    "Text copied. Click the field where you want to paste it and press Ctrl + V.");
            }
        }

        internal string Shortcut { get; private set; }
        internal bool ClipboardHotkeyRegistered { get; private set; }
        internal bool HasCapturedTarget { get { return !disposed && target != null; } }
        internal bool HasTarget { get { return HasCapturedTarget && target.IsValid(); } }

        internal WindowBridge(Window window, Action<bool> onHotkey, Action onClipboardHotkey)
        {
            if (window == null) throw new ArgumentNullException("window");
            if (onHotkey == null) throw new ArgumentNullException("onHotkey");
            if (onClipboardHotkey == null) throw new ArgumentNullException("onClipboardHotkey");
            this.window = window;
            this.onHotkey = onHotkey;
            this.onClipboardHotkey = onClipboardHotkey;
            handle = new WindowInteropHelper(window).EnsureHandle();
            source = HwndSource.FromHwnd(handle);
            source.AddHook(Receive);
            window.Closed += WindowClosed;
            if (RegisterHotKey(handle, HotkeyId, NoRepeat | Alt, 0x31))
                Shortcut = "Alt + 1";
            else if (RegisterHotKey(handle, HotkeyId, NoRepeat | Control | Alt, 0x31))
                Shortcut = "Ctrl + Alt + 1";
            else if (RegisterHotKey(handle, HotkeyId, NoRepeat | Control | Alt, 0x20))
                Shortcut = "Ctrl + Alt + Space";
            else
                Shortcut = "";
            ClipboardHotkeyRegistered = RegisterHotKey(handle, ClipboardHotkeyId, NoRepeat | Alt, 0x32);
        }

        private IntPtr Receive(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (disposed || message != WmHotkey || hwnd != handle) return IntPtr.Zero;
            if (wParam == new IntPtr(ClipboardHotkeyId) && ClipboardHotkeyRegistered)
            {
                handled = true;
                if (!pasting && window.IsEnabled) onClipboardHotkey();
            }
            else if (wParam == new IntPtr(HotkeyId) && Shortcut.Length != 0)
            {
                handled = true;
                if (!pasting && window.IsEnabled)
                {
                    // This is the only point where the target can be acquired.
                    // On the second press the host can simply hide its own window.
                    IntPtr previous = GetForegroundWindow();
                    if (previous != handle)
                        target = Target.Capture(previous);
                    onHotkey(previous == handle);
                }
            }
            return IntPtr.Zero;
        }

        internal void ClearTarget() { target = null; }

        internal static async Task<bool> CopyAsync(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('\0') >= 0) return false;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    Clipboard.SetText(text, TextDataFormat.UnicodeText);
                    return true;
                }
                catch (ExternalException) { } // Another app can briefly own the clipboard.
                catch (InvalidOperationException) { return false; }
                if (attempt < 2) await Task.Delay(45);
            }
            return false;
        }

        // null means Windows accepted the four Ctrl+V events. It does not imply
        // that an arbitrary application actually accepted or processed the text.
        internal async Task<string> PasteAsync(string text)
        {
            if (pasting || disposed) return Ui.Text("Вставка сейчас недоступна.", "Can't paste right now.");
            pasting = true;
            Target original = target;
            try
            {
                if (!await CopyAsync(text))
                    return Ui.Text("Не удалось скопировать текст. Повтори попытку.", "Couldn't copy the text. Try again.");
                uint version = GetClipboardSequenceNumber();
                if (original == null || !original.IsValid()) return ManualPaste;

                // Wait for the initiating keys while focus is still on our own
                // window. In particular a held Enter must never reach the chat.
                for (int i = 0; KeysHeld(); i++)
                {
                    if (i >= 80 || disposed || GetForegroundWindow() != handle) return ManualPaste;
                    await Task.Delay(16);
                }
                if (disposed || target != original || !original.IsValid() ||
                    GetForegroundWindow() != handle) return ManualPaste;

                // Only request activation while we are ourselves the foreground
                // application. Never force it back once the user switches away.
                ClearTarget();
                SetForegroundWindow(original.Window);
                if (!disposed && window.IsVisible) window.Hide();
                int stable = 0;
                for (int i = 0; i < 30; i++)
                {
                    await Task.Delay(16);
                    if (disposed || !original.IsValid()) return ManualPaste;
                    IntPtr active = GetForegroundWindow();
                    if (active != IntPtr.Zero && active != original.Window && active != handle)
                        return ManualPaste;
                    stable = original.HasFocus() ? stable + 1 : 0;
                    if (stable >= 3) break;
                }
                if (version == 0 || version != GetClipboardSequenceNumber())
                    return Ui.Text("Буфер обмена изменился. Выбери шаблон ещё раз.",
                        "The clipboard changed. Select the reply again.");
                if (stable < 3 || KeysHeld() || !original.HasFocus()) return ManualPaste;
                return SendPaste() ? null : ManualPaste;
            }
            finally { pasting = false; }
        }

        private static bool KeysHeld()
        {
            // Only poll shortcut modifiers, activation keys and the mouse button
            // while handling an explicit paste. No keyboard listener is installed.
            return Down(0x10) || Down(0x11) || Down(0x12) || Down(0x5B) || Down(0x5C)
                || Down(0x31) || Down(0x20) || Down(0x0D) || Down(0x01);
        }

        private static bool Down(int key) { return GetAsyncKeyState(key) < 0; }

        private sealed class Target
        {
            internal IntPtr Window;
            private IntPtr focus;
            private uint process, thread;

            internal static Target Capture(IntPtr previous)
            {
                if (previous == IntPtr.Zero) return null;
                Target result = new Target { Window = previous };
                result.thread = GetWindowThreadProcessId(previous, out result.process);
                if (result.process == GetCurrentProcessId() || !result.IsValid()) return null;
                result.focus = result.FocusedControl();
                if (result.focus == IntPtr.Zero || GetForegroundWindow() != previous) return null;
                return result;
            }

            internal bool IsValid()
            {
                uint owner;
                return thread != 0 && process != 0 &&
                    GetWindowThreadProcessId(Window, out owner) == thread && owner == process
                    && IsWindowVisible(Window) && !IsIconic(Window);
            }

            private IntPtr FocusedControl()
            {
                GuiInfo info = new GuiInfo { size = Marshal.SizeOf(typeof(GuiInfo)) };
                if (!GetGUIThreadInfo(thread, ref info) || info.active != Window)
                    return IntPtr.Zero;
                if (info.focus == Window || IsChild(Window, info.focus)) return info.focus;
                return IntPtr.Zero;
            }

            internal bool HasFocus()
            {
                return IsValid() && focus != IntPtr.Zero && FocusedControl() == focus &&
                    GetForegroundWindow() == Window;
            }
        }

        private static Input Key(ushort vk, bool release)
        {
            Input input = new Input();
            input.type = 1; // INPUT_KEYBOARD
            input.data.key.vk = vk;
            input.data.key.flags = release ? 2u : 0u; // KEYEVENTF_KEYUP
            return input;
        }

        private static bool SendPaste()
        {
            Input[] paste = { Key(0x11, false), Key(0x56, false), Key(0x56, true), Key(0x11, true) };
            int size = Marshal.SizeOf(typeof(Input));
            uint written = SendInput(4, paste, size);
            if (written == 4) return true;
            // Partial insertion must not leave the simulated modifiers down.
            if (written == 2) SendInput(2, new[] { paste[2], paste[3] }, size);
            else if (written == 1 || written == 3) SendInput(1, new[] { paste[3] }, size);
            return false;
        }

        private void WindowClosed(object sender, EventArgs e) { Dispose(); }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearTarget();
            window.Closed -= WindowClosed;
            if (Shortcut.Length != 0) UnregisterHotKey(handle, HotkeyId);
            if (ClipboardHotkeyRegistered) UnregisterHotKey(handle, ClipboardHotkeyId);
            if (!source.IsDisposed) source.RemoveHook(Receive);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiInfo
        {
            internal int size, flags;
            internal IntPtr active, focus, capture, menu, move, caret;
            internal int left, top, right, bottom;
        }

        // The size of INPUT includes the largest member of the native union
        // (MOUSEINPUT), even though this application sends keyboard input only.
        [StructLayout(LayoutKind.Sequential)]
        private struct Input { internal uint type; internal InputData data; }
        [StructLayout(LayoutKind.Explicit)]
        private struct InputData
        {
            [FieldOffset(0)] internal KeyInput key;
            [FieldOffset(0)] internal MouseInput padding;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct KeyInput
        {
            internal ushort vk, scan;
            internal uint flags, time;
            internal UIntPtr extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            internal int x, y;
            internal uint data, flags, time;
            internal UIntPtr extra;
        }

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
        [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr child);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] input, int size);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
    }
}
