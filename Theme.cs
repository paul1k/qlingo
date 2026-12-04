using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace QLingo;

enum ThemeMode { System, Light, Dark }

/// <summary>
/// Colors of one theme, taken from the design artboards: the light ones ("Settings", "Translation popup",
/// "Tray menu", "About") and their "— dark" versions.
/// </summary>
sealed record Palette(
    bool IsDark,
    Color Window,          // settings body, dialog footers
    Color Surface,         // cards, popup, menu
    Color Border,          // card / popup borders
    Color InputBorder,     // inputs, secondary buttons
    Color Separator,
    Color Text,
    Color TextSecondary,   // body copy (original text, descriptions)
    Color TextMuted,       // labels, hints, icons
    Color Accent,          // primary buttons, selected segment
    Color Focus,           // focused input border
    Color Link,
    Color AccentSoft,      // menu hover, pinned button
    Color AccentSoftText,
    Color TranslationBack,
    Color TranslationLabel,
    Color Warning,
    Color WarningBorder,
    Color Success,
    Color SuccessDot,
    Color KbdBack,
    Color KbdBorder,
    Color InputBack,
    Color SecondaryButton,
    Color MenuBorder)
{
    public static readonly Palette Light = new(
        IsDark: false,
        Window: Hex(0xF7F7FC), Surface: Hex(0xFFFFFF), Border: Hex(0xE4E4EE), InputBorder: Hex(0xD5D4E0),
        Separator: Hex(0xEEEEF5), Text: Hex(0x1E1B3A), TextSecondary: Hex(0x4B4A5C), TextMuted: Hex(0x5F5E70),
        Accent: Hex(0x6955ED), Focus: Hex(0x6955ED), Link: Hex(0x4A38C9), AccentSoft: Hex(0xF0EEFD),
        AccentSoftText: Hex(0x4A38C9), TranslationBack: Hex(0xF4F2FE), TranslationLabel: Hex(0x4A38C9),
        Warning: Hex(0x8A4B00), WarningBorder: Hex(0xC27000), Success: Hex(0x1F7A3D), SuccessDot: Hex(0x1F9D4D),
        KbdBack: Hex(0xF7F7FC), KbdBorder: Hex(0xD5D4E0), InputBack: Hex(0xFFFFFF), SecondaryButton: Hex(0xFFFFFF),
        MenuBorder: Hex(0xE4E4EE));

    public static readonly Palette Dark = new(
        IsDark: true,
        Window: Hex(0x1C1B22), Surface: Hex(0x26252E), Border: Hex(0x34333F), InputBorder: Hex(0x4A4958),
        Separator: Hex(0x34333F), Text: Hex(0xEDECF5), TextSecondary: Hex(0xC9C8D6), TextMuted: Hex(0xA3A2B5),
        Accent: Hex(0x6955ED), Focus: Hex(0x8B7BF2), Link: Hex(0xC4BBFA), AccentSoft: Hex(0x332E52),
        AccentSoftText: Hex(0xC4BBFA), TranslationBack: Hex(0x2F2B47), TranslationLabel: Hex(0xC4BBFA),
        Warning: Hex(0xF0B35A), WarningBorder: Hex(0xE09A2E), Success: Hex(0x6FD596), SuccessDot: Hex(0x3FBF6F),
        KbdBack: Hex(0x2E2D38), KbdBorder: Hex(0x4A4958), InputBack: Hex(0x1C1B22), SecondaryButton: Hex(0x2E2D38),
        MenuBorder: Hex(0x3A3946));

    static Color Hex(int rgb) => Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
}

/// <summary>The app's light/dark theme: "system" follows the Windows app mode.</summary>
static class Theme
{
    public static ThemeMode Mode { get; private set; } = ThemeMode.System;

    public static Palette Current => IsDark ? Palette.Dark : Palette.Light;

    public static bool IsDark => Mode switch
    {
        ThemeMode.Dark => true,
        ThemeMode.Light => false,
        _ => _systemDark ??= SystemUsesDarkMode(),
    };

    /// <summary>
    /// The Windows app mode, read from the registry once and refreshed when Windows reports a change:
    /// <see cref="Current"/> is asked for on every paint, and one frame must not mix two palettes.
    /// </summary>
    static bool? _systemDark;

    /// <summary>Raised when the effective theme may have changed (setting or Windows mode).</summary>
    public static event Action? Changed;

    static Theme()
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category != UserPreferenceCategory.General) return;
            bool dark = SystemUsesDarkMode();
            if (dark == _systemDark) return; // "General" is also raised for changes that have nothing to do with the mode
            _systemDark = dark;
            if (Mode == ThemeMode.System) Apply();
        };
    }

    public static ThemeMode Parse(string? value) => value?.ToLowerInvariant() switch
    {
        "light" => ThemeMode.Light,
        "dark" => ThemeMode.Dark,
        _ => ThemeMode.System,
    };

    public static string ToSetting(ThemeMode mode) => mode switch
    {
        ThemeMode.Light => "light",
        ThemeMode.Dark => "dark",
        _ => "system",
    };

    public static void SetMode(ThemeMode mode)
    {
        Mode = mode;
        Apply();
    }

    static void Apply()
    {
        // Standard controls (combo boxes, check boxes, scroll bars) follow this for windows created afterwards.
#pragma warning disable WFO5001 // experimental dark mode API
        Application.SetColorMode(IsDark ? SystemColorMode.Dark : SystemColorMode.Classic);
#pragma warning restore WFO5001
        Changed?.Invoke();
    }

    static bool SystemUsesDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Dark title bar, theme-colored border and rounded corners (Windows 11; ignored elsewhere).</summary>
    public static void StyleWindow(IntPtr hwnd, bool rounded = false)
    {
        int dark = IsDark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        if (rounded)
        {
            int round = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            var c = Current.MenuBorder;
            int colorRef = c.R | (c.G << 8) | (c.B << 16);
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref colorRef, sizeof(int));
        }
    }

    const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    const int DWMWA_BORDER_COLOR = 34;
    const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
