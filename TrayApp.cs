using Microsoft.Win32;
using QLingo.Resources;

namespace QLingo;

sealed class TrayApp : ApplicationContext
{
    // Hotkey ids: indexes into Settings.Hotkeys, plus one.
    const int TranslateTypedHotkeyId = 1;
    const int PopupHotkeyId = 2;
    const int ReplaceHotkeyId = 3;
    const int LayoutWordHotkeyId = 4;
    const int LayoutLineHotkeyId = 5;
    const int LayoutSelectionHotkeyId = 6;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string AppName = "qLingo";

    readonly NotifyIcon _tray;
    readonly HotkeyWindow _hotkeys = new();
    readonly TypingTracker _typing = new();
    Hotkey[] _activeHotkeys = Array.Empty<Hotkey>(); // parsed Settings.Hotkeys, for the typing tracker
    readonly ContextMenuStrip _menu;
    readonly MenuHeaderItem _header;
    readonly ValueMenuItem _translateClipboardItem, _swapItem, _pauseItem, _languageItem, _themeItem,
        _autostartItem, _settingsItem, _aboutItem, _exitItem;
    Settings _settings;
    PopupForm? _popup;
    SettingsForm? _settingsForm;
    AboutForm? _aboutForm;
    bool _busy;
    bool _paused;
    int _menuDpi; // the DPI the menu was last styled for

    public TrayApp(bool openSettings = false)
    {
        _settings = Settings.Load();
        // The language menu marks the item whose code equals this one, so it must be one of the listed codes.
        _settings.UiLanguage = Localization.NormalizeUiLanguage(_settings.UiLanguage);
        Localization.Apply(_settings.UiLanguage);
        Theme.SetMode(Theme.Parse(_settings.Theme));

        _menu = new ContextMenuStrip { Renderer = new TrayMenuRenderer(), ShowCheckMargin = false, ShowImageMargin = true };
        _menu.HandleCreated += (_, _) => Theme.StyleWindow(_menu.Handle, rounded: true);
        ToolStripManager.Renderer = _menu.Renderer; // submenus too

        _header = new MenuHeaderItem();
        _translateClipboardItem = Item(Glyph.Clipboard, TranslateClipboard);
        _swapItem = Item(Glyph.Swap, SwapLanguages);
        _pauseItem = Item(Glyph.Pause, TogglePause);
        _languageItem = Item(Glyph.Globe, null);
        _themeItem = Item(Glyph.ThemeHalf, null);
        _autostartItem = Item(Glyph.Check, ToggleAutostart);
        _settingsItem = Item(Glyph.Gear, OpenSettings);
        _aboutItem = Item(Glyph.Info, OpenAbout);
        _exitItem = Item(Glyph.Exit, ExitThread);

        // App language submenu: "system default" plus each UI language under its own (native) name.
        // Tag holds the language code ("" = system default).
        // A separator sets the system option apart from the explicit choices.
        _languageItem.DropDownItems.Add(new MenuSpacerItem(1));
        _languageItem.DropDownItems.Add(SubItem("", () => SetUiLanguage("")));
        _languageItem.DropDownItems.Add(Separator());
        foreach (var (code, name) in Localization.UiLanguages)
        {
            var item = SubItem(code, () => SetUiLanguage(code));
            item.Text = name;
            _languageItem.DropDownItems.Add(item);
        }
        _languageItem.DropDownItems.Add(new MenuSpacerItem(1));

        _themeItem.DropDownItems.Add(new MenuSpacerItem(1));
        _themeItem.DropDownItems.Add(SubItem(ThemeMode.System, () => SetTheme(ThemeMode.System)));
        _themeItem.DropDownItems.Add(Separator());
        foreach (var mode in new[] { ThemeMode.Light, ThemeMode.Dark })
            _themeItem.DropDownItems.Add(SubItem(mode, () => SetTheme(mode)));
        _themeItem.DropDownItems.Add(new MenuSpacerItem(1));

        foreach (var parent in new[] { _languageItem, _themeItem })
        {
            parent.DropDown.HandleCreated += (_, _) => Theme.StyleWindow(parent.DropDown.Handle, rounded: true);
            parent.DropDown.Opened += (_, _) => PlaceSubmenu(parent);
        }

        _menu.Items.AddRange(new ToolStripItem[]
        {
            new MenuSpacerItem(3), // header has no highlight: 3px here + the menu's own 1px = the design's 4px padding
            _header, Separator(),
            _translateClipboardItem, _swapItem, _pauseItem, Separator(),
            _languageItem, _themeItem, _autostartItem, _settingsItem, _aboutItem, Separator(),
            _exitItem,
            new MenuSpacerItem(1),
        });
        _menu.Opened += (_, _) =>
        {
            // The menu is styled before it has a window; on a monitor with another scaling its DPI differs.
            if (_menuDpi != _menu.DeviceDpi) StyleMenu();
            KeepAboveTaskbar(_menu);
        };

        KeepOpenOnPassiveClick(_menu);
        KeepOpenOnPassiveClick(_languageItem.DropDown);
        KeepOpenOnPassiveClick(_themeItem.DropDown);

        _tray = new NotifyIcon { ContextMenuStrip = _menu, Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) TranslateClipboard(); };
        ApplyTexts();
        Theme.Changed += OnThemeChanged;
        OnThemeChanged();

        _hotkeys.HotkeyPressed += OnHotkey;
        _typing.IsHotkey = (mods, vk) => _activeHotkeys.Any(h => h.Matches(mods, vk));
        UpdateActiveHotkeys();
        if (_settings.CorruptFileCopy is { } copy)
            _tray.ShowBalloonTip(6000, AppName, string.Format(Strings.Balloon_SettingsLoadFailed, copy), ToolTipIcon.Warning);

        if (openSettings)
            OpenSettings();
        else if (RegisterHotkeys() && _settings.CorruptFileCopy is null)
        {
            var text = string.Format(Strings.Balloon_RunningText, _settings.Hotkey);
            if (!string.IsNullOrWhiteSpace(_settings.ReplaceHotkey))
                text += "\n" + string.Format(Strings.Balloon_ReplaceHint, _settings.ReplaceHotkey);
            _tray.ShowBalloonTip(4000, Strings.Balloon_RunningTitle, text, ToolTipIcon.Info);
        }
    }

    // ---- Menu ----

    int S(float px) => Ui.S(_menu.DeviceDpi, px);

    ValueMenuItem Item(Glyph glyph, Action? onClick)
    {
        var item = new ValueMenuItem(glyph) { AutoSize = false };
        if (onClick is not null) item.Click += (_, _) => onClick();
        return item;
    }

    ToolStripMenuItem SubItem(object tag, Action onClick)
    {
        var item = new ToolStripMenuItem { Tag = tag, AutoSize = false };
        item.Click += (_, _) => onClick();
        return item;
    }

    static MenuSeparatorItem Separator() => new();

    /// <summary>Clicking the header or a separator must not close the menu.</summary>
    static void KeepOpenOnPassiveClick(ToolStripDropDown dropDown)
    {
        bool passiveClick = false;
        dropDown.ItemClicked += (_, e) => passiveClick = e.ClickedItem is PaintedMenuItem;
        dropDown.Closing += (_, e) =>
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && passiveClick) e.Cancel = true;
            passiveClick = false;
        };
    }

    /// <summary>
    /// The tray opens the menu at the cursor, clamped to the screen — so near the taskbar it can cover it.
    /// Move it into the working area, 8px from its edges, like the translation popup.
    /// </summary>
    void KeepAboveTaskbar(ToolStripDropDown menu)
    {
        var b = menu.Bounds;
        var area = Rectangle.Inflate(Screen.FromRectangle(b).WorkingArea, -S(8), -S(8)); // the menu's own screen
        int x = Math.Max(area.Left, Math.Min(b.X, area.Right - b.Width));
        int y = Math.Max(area.Top, Math.Min(b.Y, area.Bottom - b.Height));
        if (x != b.X || y != b.Y) menu.Location = new Point(x, y);
    }

    /// <summary>
    /// Design (artboard "Tray menu — submenu"): the submenu starts 4px right of the parent row's highlight, and its
    /// first row lines up with that highlight. Opens to the left when there's no room on the right.
    /// </summary>
    void PlaceSubmenu(ToolStripMenuItem parent)
    {
        var dropDown = parent.DropDown;
        var content = TrayMenuRenderer.Content(parent);
        var itemOnScreen = _menu.PointToScreen(parent.Bounds.Location);
        var highlight = new Rectangle(itemOnScreen.X + content.X, itemOnScreen.Y + content.Y, content.Width, content.Height);

        var first = Choices(parent).First();
        int firstRowTop = first.Bounds.Y + TrayMenuRenderer.Content(first).Y;

        var area = Screen.FromRectangle(highlight).WorkingArea;
        int gap = S(TrayMenuRenderer.SubmenuGapPx);
        int x = highlight.Right + gap;
        if (x + dropDown.Width > area.Right) x = highlight.Left - gap - dropDown.Width;
        int y = Math.Max(area.Top, Math.Min(highlight.Top - firstRowTop, area.Bottom - dropDown.Height));
        // Setting Location here is overridden by WinForms' own submenu placement, so move the window directly.
        Native.MoveWindow(dropDown.Handle, x, y);
    }

    /// <summary>A submenu's selectable items (without separators).</summary>
    static IEnumerable<ToolStripMenuItem> Choices(ToolStripMenuItem parent) =>
        parent.DropDownItems.OfType<ToolStripMenuItem>().Where(i => i is not PaintedMenuItem);

    /// <summary>
    /// Row width that fits the longest row on one line: the design's layout (10px padding, 16px icon, 10px gap,
    /// text, then "value  ›" for submenus, 10px padding) plus the menu's 1px border and 4px padding per side.
    /// </summary>
    int MenuRowWidth()
    {
        using var text = Ui.Font(_menu.DeviceDpi, 14);
        using var small = Ui.Font(_menu.DeviceDpi, 12);
        using var bold = Ui.Font(_menu.DeviceDpi, 14, FontStyle.Bold);
        int Measure(string s, Font f) => Ui.Measure(s, f, flags: TextFormatFlags.SingleLine).Width;

        int content = 0;
        foreach (var v in _menu.Items.OfType<ValueMenuItem>())
        {
            int w = S(10 + 16 + 10) + Measure(v.Text ?? "", text) + S(10);
            if (v.HasDropDownItems)
                w += S(24) + (v.Value is { } value ? Measure(value, small) + S(10) : 0) + S(12); // gap, value, chevron
            content = Math.Max(content, w);
        }
        // Header: icon, then the name or the status line (8px dot + 6px gap), whichever is wider.
        int status = S(8 + 6) + Measure(_header.Status, small);
        content = Math.Max(content, S(10 + 28 + 10) + Math.Max(Measure("qLingo", bold), status) + S(10));

        // Highlight width = row width − (border + padding) on the left − the same on the right less the 4px frame.
        int row = content + 2 * (1 + S(TrayMenuRenderer.PaddingPx)) - 4;
        return Math.Max(row, S(240)); // never narrower than a submenu
    }

    /// <summary>Sizes, fonts and glyph images for the current DPI and theme (40px rows + 4px gaps).</summary>
    void StyleMenu()
    {
        _menuDpi = _menu.DeviceDpi;
        var muted = Theme.Current.TextMuted;
        _menu.Font = Ui.Font(_menu.DeviceDpi, 14);
        _menu.ImageScalingSize = new Size(S(16), S(16));
        _menu.Padding = new Padding(S(6));

        // Width from the content of the current language (rows take the menu's width less ~4px of its own frame).
        // Both limits pin it exactly: on its own ToolStripDropDownMenu adds room for its image and arrow margins,
        // which would leave a wider gap on the right of the highlight than on the left.
        int width = MenuRowWidth();
        _menu.MinimumSize = _menu.MaximumSize = new Size(width + 4, 0);
        _header.AutoSize = false;
        _header.Size = new Size(width, S(56));
        foreach (ToolStripItem item in _menu.Items)
        {
            if (item is MenuSeparatorItem sep) sep.Size = new Size(width, S(5));
            if (item is MenuSpacerItem spacer) spacer.Size = new Size(width, S(spacer.HeightPx));
            if (item is not ValueMenuItem v) continue;
            v.Size = new Size(width, S(40 + TrayMenuRenderer.RowGapPx)); // 40px row + the 4px gap between rows
            v.Image?.Dispose();
            v.Image = v == _autostartItem ? null : Ui.GlyphBitmap(v.Glyph!.Value, S(16), muted);
            if (v.HasDropDownItems)
            {
                v.DropDown.Padding = new Padding(S(6));
                v.DropDown.MinimumSize = new Size(S(240), 0); // design: 240px submenu
                if (v.DropDown is ToolStripDropDownMenu dd) { dd.ShowImageMargin = false; dd.ShowCheckMargin = true; }
                if (v.DropDown.IsHandleCreated) Theme.StyleWindow(v.DropDown.Handle, rounded: true);
                foreach (ToolStripItem sub in v.DropDownItems)
                {
                    sub.Font = _menu.Font;
                    sub.Size = new Size(S(236), sub switch
                    {
                        MenuSeparatorItem => S(5),
                        MenuSpacerItem sp => S(sp.HeightPx),
                        _ => S(40 + TrayMenuRenderer.RowGapPx),
                    });
                }
            }
        }
    }

    /// <summary>(Re)applies texts of the long-lived UI after the UI language or state changes.</summary>
    void ApplyTexts()
    {
        _translateClipboardItem.Text = Strings.Menu_TranslateClipboard;
        // No hotkey hint here (unlike the design): the hotkey translates the selection, not the clipboard.
        _translateClipboardItem.ShowShortcutKeys = false;
        _swapItem.Text = Strings.Menu_Swap;
        _pauseItem.Text = _paused ? Strings.Menu_Resume : Strings.Menu_Pause;
        _pauseItem.Glyph = _paused ? Glyph.Play : Glyph.Pause; // the image is re-rendered by StyleMenu below
        _languageItem.Text = Strings.Menu_AppLanguage;
        _themeItem.Text = Strings.Menu_Theme;
        _autostartItem.Text = Strings.Menu_Autostart;
        _autostartItem.Checked = IsAutostartEnabled();
        _settingsItem.Text = Strings.Menu_Settings;
        _aboutItem.Text = Strings.Menu_About;
        _exitItem.Text = Strings.Menu_Exit;

        Choices(_languageItem).First().Text = Strings.Menu_SystemLanguage; // the others keep their native names
        foreach (var item in Choices(_languageItem))
            item.Checked = (string)item.Tag! == _settings.UiLanguage;
        _languageItem.Value = Choices(_languageItem).First(i => i.Checked).Text;

        var themeNames = new[] { Strings.Theme_System, Strings.Theme_Light, Strings.Theme_Dark };
        foreach (var item in Choices(_themeItem))
        {
            var mode = (ThemeMode)item.Tag!;
            item.Text = themeNames[(int)mode];
            item.Checked = mode == Theme.Mode;
        }
        _themeItem.Value = themeNames[(int)Theme.Mode];

        _header.Paused = _paused;
        _header.Status = _paused
            ? Strings.Menu_StatusPaused
            : string.Format(Strings.Menu_StatusOn, Localization.ShortCode(_settings.FallbackLanguage), Localization.ShortCode(_settings.TargetLanguage));

        _tray.Text = _paused ? Strings.Tray_TooltipPaused : Strings.Tray_Tooltip;
        UpdateTrayIcon();
        StyleMenu();
        _menu.Invalidate();
    }

    void UpdateTrayIcon()
    {
        var size = SystemInformation.SmallIconSize;
        var code = _paused ? null : Localization.ShortCode(_settings.TargetLanguage);
        if (_tray.Icon is not null && (code, size) == _trayIconKey) return; // texts are reapplied far more often than this changes
        _trayIconKey = (code, size);

        var old = _tray.Icon;
        _tray.Icon = code is null ? AppIcon.CreatePausedTrayIcon(size) : AppIcon.CreateTrayIcon(code, size);
        old?.Dispose();
    }

    /// <summary>What the current tray icon shows: the language code (null while paused) and its size.</summary>
    (string? Code, Size Size) _trayIconKey;

    void OnThemeChanged()
    {
        _menu.BackColor = Theme.Current.Surface;
        if (_menu.IsHandleCreated) Theme.StyleWindow(_menu.Handle, rounded: true);
        ApplyTexts();
    }

    void SetUiLanguage(string code)
    {
        if (code == _settings.UiLanguage) return;
        _settings.UiLanguage = code;
        _settings.Save();
        Localization.Apply(code);
        ApplyTexts();
        // Popups and windows build their texts on every open, so they pick the language up themselves;
        // an already open settings window keeps the old one until reopened.
    }

    void SetTheme(ThemeMode mode)
    {
        _settings.Theme = Theme.ToSetting(mode);
        _settings.Save();
        Theme.SetMode(mode); // raises Changed → OnThemeChanged
    }

    void SwapLanguages()
    {
        (_settings.TargetLanguage, _settings.FallbackLanguage) = (_settings.FallbackLanguage, _settings.TargetLanguage);
        _settings.Save();
        ApplyTexts();
    }

    void TogglePause()
    {
        _paused = !_paused;
        _typing.Enabled = !_paused; // nothing is remembered while paused
        if (_paused) UnregisterHotkeys();
        else if (_settingsForm is null) RegisterHotkeys();
        ApplyTexts();
    }

    // ---- Hotkeys ----

    bool RegisterHotkeys()
    {
        if (_paused) return true;
        var problems = TryRegisterHotkeys(_settings);
        if (problems.Count > 0)
        {
            _tray.ShowBalloonTip(6000, AppName,
                string.Format(Strings.Hotkey_RegisterFailed, string.Join(", ", problems)),
                ToolTipIcon.Warning);
            return false;
        }
        return true;
    }

    void UnregisterHotkeys()
    {
        for (int id = 1; id <= _settings.Hotkeys.Length; id++)
            _hotkeys.Unregister(id);
    }

    void UpdateActiveHotkeys() =>
        _activeHotkeys = _settings.Hotkeys.Select(t => Hotkey.TryParse(t, out var hk) ? hk : default)
            .Where(h => h.VirtualKey != 0).ToArray();

    List<string> TryRegisterHotkeys(Settings settings)
    {
        var problems = new List<string>();
        var texts = settings.Hotkeys;
        for (int i = 0; i < texts.Length; i++)
            Register(i + 1, texts[i]);
        return problems;

        void Register(int id, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                _hotkeys.Unregister(id);
                return;
            }
            if (!Hotkey.TryParse(text, out var hk) || !_hotkeys.Register(id, hk))
                problems.Add(text);
        }
    }

    async void OnHotkey(int id)
    {
        // _busy only guards the clipboard round-trip (copy, and paste in replace mode), so a slow
        // translation for the popup never blocks the next hotkey press.
        if (_busy || _paused) return;
        _busy = true;
        bool holdsBusy = true; // false once this call has released _busy, so a later call may own it
        try
        {
            var target = Native.GetForegroundWindow();
            var anchor = Cursor.Position;

            if (id is LayoutWordHotkeyId or LayoutLineHotkeyId)
            {
                // A held modifier would turn the Backspaces into shortcuts (Alt+Backspace is "undo").
                await ClipboardHelper.WaitForModifiersReleasedAsync();
                _typing.ConvertTyped(wholeText: id == LayoutLineHotkeyId);
                return;
            }
            if (id == TranslateTypedHotkeyId)
            {
                await TranslateTyped(target);
                return;
            }

            var text = await ClipboardHelper.CopySelectionAsync();
            if (text is null)
            {
                _tray.ShowBalloonTip(2000, AppName, Strings.NoSelection, ToolTipIcon.None);
                return;
            }

            if (id == LayoutSelectionHotkeyId)
            {
                _typing.Clear(); // the selection is replaced, so what was typed before is no longer at the caret
                if (KeyboardLayout.Convert(text, Native.FocusedLayout(), out var converted, out var layout))
                {
                    await ClipboardHelper.PasteAsync(target, converted);
                    Native.SwitchLayout(layout);
                    // Select the text again, so another press goes on to the next layout (or back). Caret steps:
                    // a line break and a surrogate pair are one step each.
                    int steps = converted.Count(ch => !char.IsLowSurrogate(ch)) - converted.Split("\r\n").Length + 1;
                    if (steps <= MaxReselect && Native.GetForegroundWindow() == target) Native.SelectLeft(steps);
                }
            }
            else if (id == ReplaceHotkeyId)
            {
                using var cts = new CancellationTokenSource(ReplaceTimeout);
                var result = await Translate(text, cts.Token);
                if (Native.GetForegroundWindow() != target)
                {
                    // The user moved on while the translation was coming: don't pull focus back, leave it to them.
                    ClipboardHelper.SetText(result.Text);
                    _tray.ShowBalloonTip(4000, AppName, Strings.Replace_FocusChanged, ToolTipIcon.Info);
                    return;
                }
                await ClipboardHelper.PasteAsync(target, result.Text);
            }
            else
            {
                _busy = false;
                holdsBusy = false;
                await ShowPopup(text, anchor, target);
            }
        }
        catch (OperationCanceledException)
        {
            _tray.ShowBalloonTip(4000, Strings.TranslateFailed_Title, Strings.ServiceTimeout, ToolTipIcon.Error);
        }
        catch (Exception ex)
        {
            _tray.ShowBalloonTip(4000, Strings.TranslateFailed_Title, ex.Message, ToolTipIcon.Error);
        }
        finally
        {
            if (holdsBusy) _busy = false;
        }
    }

    /// <summary>
    /// Translates the text typed since the caret last moved and types the translation in its place. Spaces
    /// around the text are kept, so typing can go on.
    /// </summary>
    async Task TranslateTyped(IntPtr target)
    {
        var typed = _typing.Text;
        var text = typed.Trim();
        if (text.Length == 0 || _typing.Window != target)
        {
            _tray.ShowBalloonTip(2000, AppName, Strings.NoTypedText, ToolTipIcon.None);
            return;
        }

        int version = _typing.Version;
        using var cts = new CancellationTokenSource(ReplaceTimeout);
        var result = await Translate(text, cts.Token);
        if (result.Text == text)
        {
            // Already in the main language and no second one: say so, or the hotkey seems dead.
            _tray.ShowBalloonTip(3000, AppName, Strings.Typed_SameLanguage, ToolTipIcon.None);
            return;
        }

        await ClipboardHelper.WaitForModifiersReleasedAsync();
        if (_typing.Version != version || Native.GetForegroundWindow() != target)
        {
            // The text at the caret is no longer the one that was translated: deleting it would eat something else.
            ClipboardHelper.SetText(result.Text);
            _tray.ShowBalloonTip(4000, AppName, Strings.Typed_Changed, ToolTipIcon.Info);
            return;
        }

        int lead = typed.Length - typed.TrimStart().Length;
        _typing.ReplaceAll(typed[..lead] + result.Text + typed[(lead + text.Length)..]);
    }

    static readonly TimeSpan ReplaceTimeout = TimeSpan.FromSeconds(20);

    /// <summary>Longer converted texts aren't selected again: that many Shift+Left presses would take too long.</summary>
    const int MaxReselect = 2000;

    Task<Translation> Translate(string text, CancellationToken ct) =>
        Translator.TranslateAsync(text, _settings.TargetLanguage, _settings.EffectiveFallback, ct);

    // ---- Windows ----

    /// <param name="target">Window to paste into on "Replace"; IntPtr.Zero hides the Replace button.</param>
    async Task ShowPopup(string text, Point anchor, IntPtr target)
    {
        _popup?.Close();
        var popup = new PopupForm(anchor, text, _settings.TargetLanguage, canReplace: target != IntPtr.Zero);
        var cts = new CancellationTokenSource();
        _popup = popup;
        popup.FormClosed += (_, _) =>
        {
            // Stop the translation the user no longer waits for. The source is disposed here and
            // only here: this handler outlives the translation, and Cancel() throws once disposed.
            cts.Cancel();
            cts.Dispose();
            if (_popup == popup) _popup = null;
            popup.Dispose();
        };
        popup.ReplaceRequested += async translated =>
        {
            try { await ClipboardHelper.PasteAsync(target, translated); }
            catch (Exception ex) { _tray.ShowBalloonTip(4000, AppName, ex.Message, ToolTipIcon.Error); }
        };
        popup.Show();

        try
        {
            var result = await Translate(text, cts.Token);
            popup.ShowResult(result);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Popup was closed before the translation arrived.
        }
        catch (Exception ex)
        {
            popup.ShowError(string.Format(Strings.TranslateFailed_Text, ex.Message));
        }
    }

    async void TranslateClipboard()
    {
        string? text = null;
        try { text = Clipboard.ContainsText() ? Clipboard.GetText() : null; } catch { }
        if (string.IsNullOrWhiteSpace(text))
        {
            _tray.ShowBalloonTip(2000, AppName, Strings.ClipboardEmpty, ToolTipIcon.None);
            return;
        }
        await ShowPopup(text, Cursor.Position, IntPtr.Zero);
    }

    public void OpenSettings()
    {
        if (_settingsForm is { IsDisposed: false })
        {
            _settingsForm.Activate();
            Native.SetForegroundWindow(_settingsForm.Handle);
            return;
        }

        // Global hotkeys are disabled while the window is open so they can be recorded in the box.
        UnregisterHotkeys();
        _settingsForm = new SettingsForm(_settings, _hotkeys.IsAvailable, ApplySettings);
        _settingsForm.FormClosed += (_, _) =>
        {
            _settingsForm?.Dispose();
            _settingsForm = null;
            RegisterHotkeys();
        };
        _settingsForm.Show();
        _settingsForm.Activate();
        Native.SetForegroundWindow(_settingsForm.Handle);
    }

    string? ApplySettings(Settings settings)
    {
        var problems = TryRegisterHotkeys(settings);
        UnregisterHotkeys(); // re-registered for good when the window closes
        if (problems.Count > 0)
            return string.Format(Strings.Hotkey_RegisterFailedChoose, string.Join(", ", problems));

        // UI language and theme are owned by the tray menu (they can change while this window is open).
        settings.UiLanguage = _settings.UiLanguage;
        settings.Theme = _settings.Theme;
        _settings = settings;
        _settings.Save();
        UpdateActiveHotkeys();
        ApplyTexts();
        return null;
    }

    void OpenAbout()
    {
        if (_aboutForm is { IsDisposed: false })
        {
            _aboutForm.Activate();
            return;
        }
        _aboutForm = new AboutForm();
        _aboutForm.FormClosed += (_, _) => { _aboutForm?.Dispose(); _aboutForm = null; };
        _aboutForm.Show();
        _aboutForm.Activate();
        Native.SetForegroundWindow(_aboutForm.Handle);
    }

#if DEBUG
    /// <summary>Debug-only: opens a window or the menu directly, for screenshots ("--preview popup|menu|about").</summary>
    public async void Preview(string what)
    {
        // Menu previews open in the screen half away from the real mouse cursor, so it doesn't hover a row.
        var work = Screen.PrimaryScreen!.WorkingArea;
        var menuAt = Cursor.Position.X < work.Left + work.Width / 2
            ? new Point(work.Right - S(500), work.Top + S(40))
            : work.Location + new Size(S(40), S(40));
        switch (what)
        {
            case "about": OpenAbout(); break;
            case "menu": _menu.Show(menuAt); break;
            case "menu-hover": // the "Swap" row highlighted
                _menu.Show(menuAt);
                _swapItem.Select();
                break;
            case "menu-exit": // the last row highlighted, to measure the bottom gap
                _menu.Show(menuAt);
                _exitItem.Select();
                break;
            case "menu-tray": // opened from a point on the taskbar, as a right-click on the tray icon
                var screen = Screen.PrimaryScreen!.Bounds;
                _menu.Show(new Point(screen.Right - S(300), screen.Bottom - S(10)));
                break;
            case "menu-sub": // the theme submenu open
                _menu.Show(menuAt);
                _menu.Show(work.Location + new Size(S(40), S(40))); // left side: the submenu opens to the right
                _themeItem.Select();
                _themeItem.ShowDropDown();
                await Task.Delay(300);
                Choices(_themeItem).First().Select();
                break;
            case "popup":
                await ShowPopup("The quarterly report is ready for review. Please send your comments by Friday.",
                    Screen.PrimaryScreen!.WorkingArea.Location + new Size(S(20), S(20)), Native.GetForegroundWindow());
                break;
            case "popup-tray":
                // Long text, opened from a point on the taskbar (as a click on the tray icon).
                var bounds = Screen.PrimaryScreen!.Bounds;
                await ShowPopup(string.Join("\n\n", Enumerable.Repeat(
                        "The quarterly report is ready for review. Please send your comments by Friday, and mention any open questions.", 8)),
                    new Point(bounds.Right - S(500), bounds.Bottom - S(10)), IntPtr.Zero);
                break;
        }
    }
#endif

    // ---- Autostart ----

    static string AutostartCommand => $"\"{Environment.ProcessPath}\"";

    /// <summary>
    /// On only if the Run entry points at this exe: after the exe is moved, an entry with the old path
    /// doesn't start anything, so the menu shows it as off and turning it on writes the new path.
    /// </summary>
    static bool IsAutostartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(AppName) is string command &&
                   string.Equals(command.Trim(), AutostartCommand, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    void ToggleAutostart() => SetAutostart(!IsAutostartEnabled());

    void SetAutostart(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled)
                key.SetValue(AppName, AutostartCommand);
            else
                key.DeleteValue(AppName, false);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            _tray.ShowBalloonTip(4000, AppName, string.Format(Strings.Autostart_Failed, ex.Message), ToolTipIcon.Error);
        }
        _autostartItem.Checked = IsAutostartEnabled();
    }

    protected override void ExitThreadCore()
    {
        Theme.Changed -= OnThemeChanged;
        _popup?.Close();
        _settingsForm?.Close();
        _aboutForm?.Close();
        _hotkeys.Dispose();
        _typing.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        base.ExitThreadCore();
    }
}
