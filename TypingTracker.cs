namespace QLingo;

/// <summary>
/// Remembers the text the user has just typed, to convert it to another keyboard layout or translate it
/// (the idea of Punto Switcher / dotSwitcher). Keys are watched with low-level hooks; the text lives only in
/// memory and is forgotten as soon as the caret may have moved: a mouse click, an arrow key, Enter, a shortcut,
/// another window.
/// </summary>
sealed class TypingTracker : IDisposable
{
    /// <summary>A typed key: enough to tell which character it gives in any layout.</summary>
    readonly record struct TypedKey(uint Vk, uint Scan, bool Shift, bool Caps, IntPtr Layout, char Char);

    const int MaxKeys = 1000;

    readonly List<TypedKey> _keys = new();
    readonly Native.HookProc _keyboardProc, _mouseProc; // fields: the hooks must not outlive their delegates
    readonly IntPtr _keyboardHook, _mouseHook;
    IntPtr _window;

    /// <summary>Whether a pressed key (RegisterHotKey modifiers, virtual key) is one of the app's hotkeys.</summary>
    public Func<uint, uint, bool>? IsHotkey { get; set; }

    public bool Enabled { get; set { field = value; Clear(); } } = true;

    /// <summary>Changes whenever the remembered text does: tells whether the user typed during a slow operation.</summary>
    public int Version { get; private set; }

    /// <summary>The window the remembered text was typed in.</summary>
    public IntPtr Window => _window;

    public string Text => string.Concat(_keys.Select(k => k.Char));

    public TypingTracker()
    {
        _keyboardProc = KeyboardProc;
        _mouseProc = MouseProc;
        var module = Native.GetModuleHandle(null);
        _keyboardHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyboardProc, module, 0);
        _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, module, 0);
    }

    public void Clear()
    {
        if (_keys.Count == 0) return;
        _keys.Clear();
        Version++;
    }

    IntPtr MouseProc(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && (int)wParam is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN or Native.WM_MBUTTONDOWN or Native.WM_XBUTTONDOWN)
            Clear(); // the caret may be somewhere else now
        return Native.CallNextHookEx(_mouseHook, code, wParam, lParam);
    }

    IntPtr KeyboardProc(int code, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (code >= 0 && Enabled && (int)wParam is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN)
            {
                var key = System.Runtime.InteropServices.Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
                // Injected keys are our own replacement text (the buffer is updated by hand) or another tool's.
                if ((key.flags & Native.LLKHF_INJECTED) == 0) OnKeyDown(key);
            }
        }
        catch
        {
            // An exception must never escape into the system's input pipeline. The version changes even if the
            // buffer was already empty, so a translation on its way doesn't replace text it no longer knows.
            _keys.Clear();
            Version++;
        }
        return Native.CallNextHookEx(_keyboardHook, code, wParam, lParam);
    }

    void OnKeyDown(Native.KBDLLHOOKSTRUCT key)
    {
        uint vk = key.vkCode;
        // Modifiers and lock keys on their own neither type nor move the caret.
        if (vk is 0x10 or 0x11 or 0x12 or 0x14 or 0x2C or 0x5B or 0x5C or 0x90 or 0x91 or (>= 0xA0 and <= 0xA5)) return;

        bool shift = Native.IsKeyDown(Native.VK_SHIFT);
        bool ctrl = Native.IsKeyDown(Native.VK_CONTROL), alt = Native.IsKeyDown(Native.VK_MENU);
        bool win = Native.IsKeyDown(Native.VK_LWIN) || Native.IsKeyDown(Native.VK_RWIN);
        uint mods = (ctrl ? Native.MOD_CONTROL : 0) | (alt ? Native.MOD_ALT : 0) | (shift ? Native.MOD_SHIFT : 0) | (win ? Native.MOD_WIN : 0);
        if (IsHotkey?.Invoke(mods, vk) == true) return; // the hotkey works on the text typed so far

        var window = Native.GetForegroundWindow();
        if (window != _window)
        {
            Clear();
            _window = window;
        }

        if (ctrl || alt || win)
        {
            Clear(); // a shortcut: anything could have happened to the text
            return;
        }
        if (vk == Native.VK_BACK)
        {
            if (_keys.Count > 0)
            {
                _keys.RemoveAt(_keys.Count - 1);
                Version++;
            }
            return;
        }

        var layout = Native.FocusedLayout();
        bool caps = Native.IsCapsLockOn;
        char ch = Native.KeyToChar(vk, key.scanCode, shift, caps, layout);
        if (ch == '\0' || char.IsControl(ch))
        {
            Clear(); // arrows, Enter, Tab, Esc, Delete, F-keys, dead keys…
            return;
        }

        if (_keys.Count >= MaxKeys) _keys.RemoveAt(0);
        _keys.Add(new TypedKey(vk, key.scanCode, shift, caps, layout, ch));
        Version++;
    }

    /// <summary>
    /// Where the last word starts: the spaces typed after it belong to it, so it can be fixed after the space too.
    /// Only whitespace separates words: a punctuation key may be a letter in another layout ("," is "б").
    /// </summary>
    int LastWordStart()
    {
        int i = _keys.Count;
        while (i > 0 && char.IsWhiteSpace(_keys[i - 1].Char)) i--;
        while (i > 0 && !char.IsWhiteSpace(_keys[i - 1].Char)) i--;
        return i;
    }

    /// <summary>
    /// Retypes the last remembered word (or, with <paramref name="wholeText"/>, everything remembered) as if it
    /// had been typed in the next keyboard layout, and switches the window to that layout. Pressing again goes on
    /// to the following layout, and finally back. With nothing typed it just switches the layout.
    /// </summary>
    public void ConvertTyped(bool wholeText)
    {
        var layouts = Native.KeyboardLayouts();
        if (layouts.Length < 2) return;

        if (_keys.Count == 0 || Native.GetForegroundWindow() != _window)
        {
            Clear();
            Native.SwitchLayout(KeyboardLayout.Next(layouts, Native.FocusedLayout()));
            return;
        }

        // The layout of the last key: where the user is now, even if they switched layouts halfway.
        var target = KeyboardLayout.Next(layouts, _keys[^1].Layout);
        int start = wholeText ? 0 : LastWordStart();
        var text = new char[_keys.Count - start];
        for (int i = start; i < _keys.Count; i++)
        {
            var k = _keys[i];
            char ch = Native.KeyToChar(k.Vk, k.Scan, k.Shift, k.Caps, target);
            // Whitespace stays as it is, so the word's bounds are the same on the next press.
            bool keep = ch == '\0' || char.IsControl(ch) || char.IsWhiteSpace(k.Char) || char.IsWhiteSpace(ch);
            _keys[i] = k with { Layout = target, Char = keep ? k.Char : ch };
            text[i - start] = _keys[i].Char;
        }
        Version++;

        Native.ReplaceTyped(text.Length, new string(text));
        Native.SwitchLayout(target);
    }

    /// <summary>Replaces everything remembered (already translated by the caller) with <paramref name="text"/>.</summary>
    public void ReplaceAll(string text)
    {
        int count = _keys.Count;
        Clear(); // the new text wasn't typed with keys, so it can't be converted between layouts
        Native.ReplaceTyped(count, text);
    }

    public void Dispose()
    {
        if (_keyboardHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_keyboardHook);
        if (_mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_mouseHook);
    }
}

static class KeyboardLayout
{
    /// <summary>The layout after <paramref name="current"/> in the system's order.</summary>
    public static IntPtr Next(IntPtr[] layouts, IntPtr current)
    {
        int i = Array.IndexOf(layouts, current);
        return layouts[(i + 1) % layouts.Length];
    }

    /// <summary>
    /// Converts text typed in the wrong layout: each character becomes what the same key gives in the next layout.
    /// The source layout is the installed one that can type the most letters of the text (the current one on a tie).
    /// </summary>
    /// <returns>False when there's nothing to convert (a single layout, or no character changes).</returns>
    public static bool Convert(string text, IntPtr current, out string converted, out IntPtr target)
    {
        converted = text;
        target = current;
        var layouts = Native.KeyboardLayouts();
        if (layouts.Length < 2) return false;

        int Score(IntPtr layout) =>
            text.Count(ch => char.IsLetter(ch) && Native.CharToKey(ch, layout, out _, out _, out _)) * 2 + (layout == current ? 1 : 0);
        var source = layouts.MaxBy(Score);
        target = Next(layouts, source);

        var result = new char[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            result[i] = ch;
            if (char.IsWhiteSpace(ch) || !Native.CharToKey(ch, source, out uint vk, out uint scan, out bool shift)) continue;
            char mapped = Native.KeyToChar(vk, scan, shift, false, target);
            if (mapped != '\0' && !char.IsControl(mapped)) result[i] = mapped;
        }
        converted = new string(result);
        return converted != text;
    }
}
