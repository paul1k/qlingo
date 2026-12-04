namespace QLingo;

/// <summary>Invisible message-only window that receives global hotkeys.</summary>
sealed class HotkeyWindow : NativeWindow, IDisposable
{
    readonly HashSet<int> _ids = new();

    public event Action<int>? HotkeyPressed;

    public HotkeyWindow()
    {
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); // HWND_MESSAGE
    }

    public bool Register(int id, Hotkey hotkey)
    {
        Unregister(id);
        if (!Native.RegisterHotKey(Handle, id, hotkey.Modifiers | Native.MOD_NOREPEAT, hotkey.VirtualKey))
            return false;
        _ids.Add(id);
        return true;
    }

    /// <summary>Whether <paramref name="hotkey"/> is free: registers it under a scratch id and releases it.</summary>
    public bool IsAvailable(Hotkey hotkey)
    {
        const int probeId = 0xBFFF;
        if (!Native.RegisterHotKey(Handle, probeId, hotkey.Modifiers | Native.MOD_NOREPEAT, hotkey.VirtualKey))
            return false;
        Native.UnregisterHotKey(Handle, probeId);
        return true;
    }

    public void Unregister(int id)
    {
        if (_ids.Remove(id))
            Native.UnregisterHotKey(Handle, id);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY)
            HotkeyPressed?.Invoke(m.WParam.ToInt32());
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        foreach (var id in _ids.ToArray())
            Unregister(id);
        DestroyHandle();
    }
}

readonly record struct Hotkey(uint Modifiers, uint VirtualKey)
{
    /// <summary>Parses a string like "Ctrl+Alt+B".</summary>
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        uint mods = 0, vk = 0;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl" or "control": mods |= Native.MOD_CONTROL; break;
                case "alt": mods |= Native.MOD_ALT; break;
                case "shift": mods |= Native.MOD_SHIFT; break;
                case "win" or "windows": mods |= Native.MOD_WIN; break;
                default:
                    var name = raw.Length == 1 && char.IsDigit(raw[0]) ? "D" + raw : raw;
                    if (!Enum.TryParse<Keys>(name, true, out var key)) return false;
                    vk = (uint)key;
                    break;
            }
        }

        if (vk == 0 || (mods == 0 && !WorksAlone((Keys)vk))) return false;
        // With Ctrl held the Pause key is reported as Break (VK_CANCEL).
        if (vk == Native.VK_PAUSE && (mods & Native.MOD_CONTROL) != 0) vk = Native.VK_CANCEL;
        hotkey = new Hotkey(mods, vk);
        return true;
    }

    /// <summary>Keys that don't type anything, so they can be a global hotkey without Ctrl/Alt/Shift/Win.</summary>
    public static bool WorksAlone(Keys key) => key is Keys.Pause or Keys.Scroll or (>= Keys.F1 and <= Keys.F24);

    /// <summary>Whether a pressed key with these modifiers is this hotkey (Pause and Break are one key).</summary>
    public bool Matches(uint modifiers, uint vk) => modifiers == Modifiers && Normalize(vk) == Normalize(VirtualKey);

    static uint Normalize(uint vk) => vk == Native.VK_CANCEL ? Native.VK_PAUSE : vk;
}
