using System.Runtime.InteropServices;

namespace QLingo;

static class Native
{
    public const int WM_HOTKEY = 0x0312;

    public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;

    const uint INPUT_KEYBOARD = 1;
    const uint KEYEVENTF_KEYUP = 0x2;

    public const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>Moves a window without resizing, activating or changing its z-order.</summary>
    public static void MoveWindow(IntPtr hWnd, int x, int y)
    {
        const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
        SetWindowPos(hWnd, IntPtr.Zero, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    public static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT
    {
        public int dx, dy;
        public uint mouseData, dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT
    {
        public ushort wVk, wScan;
        public uint dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    // ---- Low-level hooks ----

    public const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
    public const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
    public const int WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207, WM_XBUTTONDOWN = 0x20B;
    public const uint LLKHF_INJECTED = 0x10;
    public const int VK_BACK = 0x08, VK_CANCEL = 0x03, VK_PAUSE = 0x13, VK_CAPITAL = 0x14;

    public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct KBDLLHOOKSTRUCT
    {
        public uint vkCode, scanCode, flags, time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, HookProc proc, IntPtr hMod, uint threadId);

    [DllImport("user32.dll")]
    public static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr GetModuleHandle(string? name);

    // ---- Keyboard layouts ----

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    static extern IntPtr GetKeyboardLayout(uint threadId);

    [DllImport("user32.dll")]
    static extern int GetKeyboardLayoutList(int count, [Out] IntPtr[]? list);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int ToUnicodeEx(uint vk, uint scan, byte[] keyState, [Out] char[] buffer, int size, uint flags, IntPtr layout);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern short VkKeyScanEx(char ch, IntPtr layout);

    [DllImport("user32.dll")]
    static extern uint MapVirtualKeyEx(uint code, uint mapType, IntPtr layout);

    [DllImport("user32.dll")]
    static extern short GetKeyState(int vKey);

    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    static extern bool GetGUIThreadInfo(uint threadId, ref GUITHREADINFO info);

    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO
    {
        public int cbSize;
        public uint flags;
        public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret;
        public int left, top, right, bottom;
    }

    public static bool IsCapsLockOn => (GetKeyState(VK_CAPITAL) & 1) != 0;

    /// <summary>The window that has the keyboard focus (in whatever process), or the foreground window.</summary>
    public static IntPtr FocusedWindow()
    {
        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (GetGUIThreadInfo(0, ref info) && info.hwndFocus != IntPtr.Zero) return info.hwndFocus;
        return GetForegroundWindow();
    }

    /// <summary>The keyboard layout of the window the user is typing in.</summary>
    public static IntPtr FocusedLayout()
    {
        var layout = GetKeyboardLayout(GetWindowThreadProcessId(FocusedWindow(), out _));
        return layout != IntPtr.Zero ? layout : GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), out _));
    }

    /// <summary>The layouts installed for the user, in the system's switching order.</summary>
    public static IntPtr[] KeyboardLayouts()
    {
        int count = GetKeyboardLayoutList(0, null);
        var list = new IntPtr[count];
        if (count > 0) GetKeyboardLayoutList(count, list);
        return list;
    }

    /// <summary>Asks the focused window to switch to <paramref name="layout"/>.</summary>
    public static void SwitchLayout(IntPtr layout)
    {
        const uint WM_INPUTLANGCHANGEREQUEST = 0x50;
        PostMessage(FocusedWindow(), WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, layout);
    }

    /// <summary>
    /// The character a key produces in <paramref name="layout"/>, or '\0' (not a character, a dead key, a ligature).
    /// Doesn't touch the keyboard state, so it is safe to call from a hook.
    /// </summary>
    public static char KeyToChar(uint vk, uint scan, bool shift, bool caps, IntPtr layout)
    {
        var state = new byte[256];
        if (shift) state[VK_SHIFT] = 0x80;
        if (caps) state[VK_CAPITAL] = 1;
        var buffer = new char[8];
        const uint DontChangeState = 0x4; // Windows 10 1607+
        return ToUnicodeEx(vk, scan, state, buffer, buffer.Length, DontChangeState, layout) == 1 ? buffer[0] : '\0';
    }

    /// <summary>The key (with or without Shift) that types <paramref name="ch"/> in <paramref name="layout"/>.</summary>
    public static bool CharToKey(char ch, IntPtr layout, out uint vk, out uint scan, out bool shift)
    {
        vk = scan = 0;
        shift = false;
        short key = VkKeyScanEx(ch, layout);
        if (key == -1 || (key & 0x0600) != 0) return false; // not in the layout, or needs Ctrl/Alt (AltGr)
        vk = (uint)(key & 0xFF);
        shift = (key & 0x0100) != 0;
        scan = MapVirtualKeyEx(vk, 0, layout);
        return true;
    }

    /// <summary>Types <paramref name="backspaces"/> Backspaces and then <paramref name="text"/> as one input batch.</summary>
    public static void ReplaceTyped(int backspaces, string text)
    {
        const uint KEYEVENTF_UNICODE = 0x4;
        var inputs = new List<INPUT>(2 * (backspaces + text.Length));
        for (int i = 0; i < backspaces; i++)
        {
            inputs.Add(Key(VK_BACK, false));
            inputs.Add(Key(VK_BACK, true));
        }
        foreach (char ch in text)
        {
            foreach (bool up in new[] { false, true })
                inputs.Add(new INPUT
                {
                    type = INPUT_KEYBOARD,
                    U = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = KEYEVENTF_UNICODE | (up ? KEYEVENTF_KEYUP : 0) } }
                });
        }
        if (inputs.Count > 0)
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    /// <summary>Selects <paramref name="count"/> characters to the left of the caret (Shift+Left).</summary>
    public static void SelectLeft(int count)
    {
        const int VK_LEFT = 0x25;
        const uint KEYEVENTF_EXTENDEDKEY = 0x1; // without it NumLock makes the system drop Shift for the arrow
        INPUT Left(bool up) => new()
        {
            type = INPUT_KEYBOARD,
            U = new InputUnion { ki = new KEYBDINPUT { wVk = VK_LEFT, dwFlags = KEYEVENTF_EXTENDEDKEY | (up ? KEYEVENTF_KEYUP : 0) } }
        };
        var inputs = new List<INPUT>(2 * count + 2) { Key(VK_SHIFT, false) };
        for (int i = 0; i < count; i++)
        {
            inputs.Add(Left(false));
            inputs.Add(Left(true));
        }
        inputs.Add(Key(VK_SHIFT, true));
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }

    public static bool IsKeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    static INPUT Key(int vk, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = (ushort)vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 } }
    };

    public static void SendKeyUps(IEnumerable<int> vks)
    {
        var inputs = vks.Select(vk => Key(vk, true)).ToArray();
        if (inputs.Length > 0)
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    /// <summary>Presses Ctrl+&lt;key&gt; (e.g. Ctrl+C or Ctrl+V).</summary>
    public static void SendCtrlChord(Keys key)
    {
        var inputs = new[]
        {
            Key(VK_CONTROL, false),
            Key((int)key, false),
            Key((int)key, true),
            Key(VK_CONTROL, true),
        };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }
}
