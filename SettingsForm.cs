using System.ComponentModel;
using QLingo.Resources;

namespace QLingo;

/// <summary>
/// Settings window (design artboard "Settings"): hotkeys and translation languages. Theme and autostart are in the tray
/// menu only, so the design's "General" section is left out.
/// </summary>
sealed class SettingsForm : Form
{
    /// <summary>Translation languages; names come from the Lang_* resources.</summary>
    static readonly string[] Languages =
        { "be", BelarusianLatin.Code, "en", "ru", "uk", "pl", "lt", "lv", "de", "fr", "es", "it", "cs", "zh-CN", "ja" };

    const int LabelColumn = 220, ColumnGap = 12, RowHeight = 36, RowGap = 12, HotkeyRowGap = 14;

    /// <summary>A hotkey row: the name, what it works on (small, under the name) and the box.</summary>
    sealed record HotkeyRow(QtLabel Label, QtLabel Sub, HotkeyBox Box, Func<Settings, string> Get, Action<Settings, string> Set);

    readonly Settings _current;
    readonly Func<Hotkey, bool> _isAvailable;
    readonly Func<Settings, string?> _apply;
    Palette _p = Theme.Current;

    /// <summary>Each label with the palette color it uses, to recolor them when the theme changes.</summary>
    readonly List<(QtLabel Label, Func<Palette, Color> Color)> _labelColors = new();
    int _layoutDpi; // the DPI the fonts and the layout were last made for

    readonly CardPanel _hotkeysCard, _translationCard;
    readonly QtLabel _hotkeysHeader, _translationHeader;
    readonly QtLabel _hotkeyWarning, _hotkeyHint;
    readonly HotkeyRow[] _hotkeyRows;
    readonly HotkeyBox _hotkey; // "show translation": the one that must be set
    readonly Panel _hotkeyDivider; // between the translation and the keyboard layout hotkeys
    const int LayoutRowsStart = 3;
    readonly QtLabel _mainLabel, _whenLabel, _secondLabel, _translationHint;
    readonly ThemedComboBox _main, _when, _second;
    readonly QtButton _defaults, _save, _cancel;
    int _footerY;

    /// <param name="isAvailable">Whether a hotkey can be registered (not taken by another program).</param>
    /// <param name="apply">Applies the settings; returns an error message or null.</param>
    public SettingsForm(Settings current, Func<Hotkey, bool> isAvailable, Func<Settings, string?> apply)
    {
        _current = current;
        _isAvailable = isAvailable;
        _apply = apply;

        Text = Strings.Settings_Title;
        Icon = AppIcon.WindowIcon(SystemInformation.SmallIconSize);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        DoubleBuffered = true;
        _layoutDpi = DeviceDpi;
        Font = Ui.Font(DeviceDpi, 14);

        // Hotkeys.
        _hotkeysCard = Card();
        _hotkeysHeader = Header(_hotkeysCard, Strings.Settings_SectionHotkeys);
        HotkeyRow AddHotkey(string name, string sub, Func<Settings, string> get, Action<Settings, string> set)
        {
            var label = Label(_hotkeysCard, name);
            var subLabel = Label(_hotkeysCard, sub, 12, p => p.TextMuted);
            var box = new HotkeyBox { Value = get(current) };
            _hotkeysCard.Controls.Add(box); // in row order: it is the tab order
            return new HotkeyRow(label, subLabel, box, get, set);
        }
        _hotkeyRows = new[]
        {
            AddHotkey(Strings.Settings_TypedHotkey, Strings.Settings_TypedHotkeySub, s => s.TranslateTypedHotkey, (s, v) => s.TranslateTypedHotkey = v),
            AddHotkey(Strings.Settings_ShowHotkey, Strings.Settings_ShowHotkeySub, s => s.Hotkey, (s, v) => s.Hotkey = v),
            AddHotkey(Strings.Settings_ReplaceHotkey, Strings.Settings_ReplaceHotkeySub, s => s.ReplaceHotkey, (s, v) => s.ReplaceHotkey = v),
            AddHotkey(Strings.Settings_LayoutWordHotkey, Strings.Settings_LayoutWordHotkeySub, s => s.LayoutWordHotkey, (s, v) => s.LayoutWordHotkey = v),
            AddHotkey(Strings.Settings_LayoutLineHotkey, Strings.Settings_LayoutLineHotkeySub, s => s.LayoutLineHotkey, (s, v) => s.LayoutLineHotkey = v),
            AddHotkey(Strings.Settings_LayoutTextHotkey, Strings.Settings_LayoutTextHotkeySub, s => s.LayoutSelectionHotkey, (s, v) => s.LayoutSelectionHotkey = v),
        };
        _hotkey = _hotkeyRows[1].Box;
        _hotkeyDivider = new Panel();
        _hotkeysCard.Controls.Add(_hotkeyDivider);
        _hotkeyWarning = Label(_hotkeysCard, "", 12, p => p.Warning);
        _hotkeyWarning.Icon = Glyph.Warning;
        _hotkeyWarning.Wrap = true;
        _hotkeyHint = Label(_hotkeysCard, Strings.Settings_HotkeyHint, 12, p => p.TextMuted);
        _hotkeyHint.Wrap = true;
        foreach (var row in _hotkeyRows)
        {
            row.Box.ValueChanged += (_, _) => ValidateHotkeys();
            row.Box.ModifierMissing += (_, _) => ShowHotkeyProblem(row.Box, Strings.Hotkey_NeedModifier);
        }

        // Translation.
        _translationCard = Card();
        _translationHeader = Header(_translationCard, Strings.Settings_SectionTranslation);
        _mainLabel = Label(_translationCard, Strings.Settings_MainLanguage);
        _whenLabel = Label(_translationCard, Strings.Settings_WhenAlreadyMain);
        _secondLabel = Label(_translationCard, Strings.Settings_SecondLanguage);
        _main = LanguageCombo(current.TargetLanguage);
        _second = LanguageCombo(current.FallbackLanguage);
        _when = new ThemedComboBox();
        _when.Items.Add(new Item("second", Strings.Settings_TranslateToSecond));
        _when.Items.Add(new Item("nothing", Strings.Settings_NoFallback));
        _when.SelectedIndex = current.TranslateToSecond ? 0 : 1;
        _when.SelectedIndexChanged += (_, _) => UpdateTranslationHint();
        _translationCard.Controls.AddRange(new Control[] { _main, _when, _second });
        _translationHint = Label(_translationCard, "", 12, p => p.TextMuted);
        _translationHint.Wrap = true;
        UpdateTranslationHint();

        // Footer.
        _defaults = new QtButton { Text = Strings.Settings_Defaults, Icon = Glyph.Reset, Kind = ButtonKind.Secondary };
        _save = new QtButton { Text = Strings.Settings_Save, Kind = ButtonKind.Primary, Bold = true };
        _cancel = new QtButton { Text = Strings.Settings_Cancel, Kind = ButtonKind.Secondary };
        _defaults.Click += (_, _) => ResetDefaults();
        _save.Click += (_, _) => Save();
        _cancel.Click += (_, _) => Close(); // the form is modeless, so DialogResult alone won't close it
        AcceptButton = _save;
        CancelButton = _cancel;

        Controls.AddRange(new Control[] { _hotkeysCard, _translationCard, _defaults, _save, _cancel });
        ApplyTheme();
        ValidateHotkeys();
        Relayout();
        Theme.Changed += ApplyTheme; // the theme can be switched in the tray menu while this window is open
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.StyleWindow(Handle);
    }

    ThemedComboBox[] Combos => new[] { _main, _when, _second };

    /// <summary>
    /// Colors that are stored in the controls rather than read while painting. The buttons, hotkey boxes and
    /// combo frames read the theme themselves, so without this a theme switch would leave the window half-themed.
    /// </summary>
    void ApplyTheme()
    {
        _p = Theme.Current;
        BackColor = _p.Window;
        ForeColor = _p.Text;
        foreach (var card in new[] { _hotkeysCard, _translationCard })
        {
            card.Fill = _p.Surface;
            card.Stroke = _p.Border;
            card.BackColor = _p.Window;
        }
        _hotkeyDivider.BackColor = _p.Separator;
        foreach (var (label, color) in _labelColors) label.ForeColor = color(_p);
        foreach (var combo in Combos) combo.ApplyTheme();
        if (IsHandleCreated) Theme.StyleWindow(Handle);
        Invalidate(true);
    }

    /// <summary>
    /// The constructor measures with the system DPI; the window may open on a monitor with another scaling
    /// or be dragged to one, and then the fonts and the layout have to follow.
    /// </summary>
    void RescaleIfDpiChanged()
    {
        if (_layoutDpi == DeviceDpi) return;
        _layoutDpi = DeviceDpi;
        var old = Font; // set by the constructor, so it is ours to dispose
        Font = Ui.Font(DeviceDpi, 14);
        old.Dispose();
        foreach (var combo in Combos) combo.ApplyDpi(DeviceDpi);
        Relayout();
    }

    // Child handles exist by now (so labels and buttons measure themselves with the real DPI),
    // and base.OnLoad centers the window at its final size.
    protected override void OnLoad(EventArgs e)
    {
        RescaleIfDpiChanged();
        base.OnLoad(e);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        RescaleIfDpiChanged();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Theme.Changed -= ApplyTheme;
        base.Dispose(disposing);
    }

    CardPanel Card() => new();

    QtLabel Header(Control parent, string text) =>
        Label(parent, text, 12, p => p.TextMuted, FontStyle.Bold, uppercase: true);

    /// <param name="color">Which palette color the label uses; the main text color by default.</param>
    QtLabel Label(Control parent, string text, float px = 14, Func<Palette, Color>? color = null, FontStyle style = FontStyle.Regular, bool uppercase = false)
    {
        color ??= p => p.Text;
        var label = new QtLabel { Text = text, FontPx = px, ForeColor = color(_p), Style = style, Uppercase = uppercase };
        _labelColors.Add((label, color));
        parent.Controls.Add(label);
        return label;
    }

    ThemedComboBox LanguageCombo(string selected)
    {
        var combo = new ThemedComboBox();
        foreach (var code in Languages)
            combo.Items.Add(new Item(code, Localization.LanguageName(code)));
        if (!Languages.Contains(selected, StringComparer.OrdinalIgnoreCase))
            combo.Items.Add(new Item(selected, selected));
        combo.SelectedItem = combo.Items.Cast<Item>().First(i => string.Equals(i.Code, selected, StringComparison.OrdinalIgnoreCase));
        return combo;
    }

    void UpdateTranslationHint()
    {
        bool toSecond = _when.SelectedIndex == 0;
        _second.Enabled = toSecond;
        _translationHint.Text = toSecond ? Strings.Settings_TranslationHint : Strings.Settings_TranslationHintNoSecond;
    }

    // ---- Hotkey validation (live) ----

    /// <returns>The first problem with the hotkeys, and the box it belongs to.</returns>
    (HotkeyBox? Box, string? Message) FindHotkeyProblem()
    {
        if (string.IsNullOrEmpty(_hotkey.Value)) return (_hotkey, Strings.Settings_MainHotkeyRequired);
        var boxes = _hotkeyRows.Select(r => r.Box).ToArray();
        for (int i = 1; i < boxes.Length; i++)
        {
            if (boxes[i].Value.Length > 0 && boxes.Take(i).Any(b => b.Value == boxes[i].Value))
                return (boxes[i], Strings.Settings_HotkeysEqual);
        }
        foreach (var box in boxes)
        {
            if (string.IsNullOrEmpty(box.Value)) continue;
            if (!Hotkey.TryParse(box.Value, out var hk) || !_isAvailable(hk))
                return (box, Strings.Settings_HotkeyConflict);
        }
        return (null, null);
    }

    void ValidateHotkeys()
    {
        var (box, message) = FindHotkeyProblem();
        ShowHotkeyProblem(box, message);
    }

    void ShowHotkeyProblem(HotkeyBox? box, string? message)
    {
        foreach (var row in _hotkeyRows) row.Box.Conflict = row.Box == box;
        _warningBox = box;
        _hotkeyWarning.Text = message ?? "";
        _hotkeyWarning.Visible = message is not null;
        if (IsHandleCreated) Relayout();
    }

    // ---- Layout ----

    void Relayout()
    {
        SuspendLayout();
        int w = this.S(640);
        int side = this.S(24);
        int cardW = w - 2 * side;
        int y = this.S(16);

        y = LayoutHotkeys(side, y, cardW) + this.S(16);
        y = LayoutTranslation(side, y, cardW) + this.S(16);

        // Footer: 14px padding, 32px buttons.
        _footerY = y;
        int bh = this.S(32);
        int by = y + this.S(14);
        _defaults.SetBounds(side, by, _defaults.PreferredWidth(112, 14), bh);
        _cancel.Size = new Size(_cancel.PreferredWidth(112, 16), bh);
        _cancel.Location = new Point(w - side - _cancel.Width, by);
        _save.Size = new Size(_save.PreferredWidth(112, 16), bh);
        _save.Location = new Point(_cancel.Left - this.S(8) - _save.Width, by);

        ClientSize = new Size(w, by + bh + this.S(14));
        ResumeLayout();
        Invalidate();
    }

    int FieldX => this.S(16 + LabelColumn + ColumnGap);

    int FieldWidth(int cardW) => cardW - FieldX - this.S(16);

    /// <summary>Places a "label | field" row inside a card at <paramref name="y"/>; returns the row's bottom.</summary>
    int Row(QtLabel label, Control field, int y, int cardW, int height = RowHeight)
    {
        int h = this.S(height);
        label.SetBounds(this.S(16), y, this.S(LabelColumn), h);
        field.SetBounds(FieldX, y, FieldWidth(cardW), h);
        return y + h;
    }

    int Below(QtLabel label, int y, int cardW)
    {
        int width = FieldWidth(cardW);
        label.SetBounds(FieldX, y, width, label.PreferredHeightFor(width));
        return label.Bottom;
    }

    int SectionStart(QtLabel header, int cardW)
    {
        header.SetBounds(this.S(16), this.S(16), cardW - this.S(32), this.S(16));
        return header.Bottom + this.S(12);
    }

    HotkeyBox? _warningBox; // the box the warning is shown under

    int LayoutHotkeys(int x, int y, int cardW)
    {
        int cy = SectionStart(_hotkeysHeader, cardW);
        for (int i = 0; i < _hotkeyRows.Length; i++)
        {
            var row = _hotkeyRows[i];
            if (i == LayoutRowsStart)
            {
                _hotkeyDivider.SetBounds(this.S(16), cy, cardW - this.S(32), 1);
                cy += 1 + this.S(HotkeyRowGap);
            }
            // The name (20px line) over the small description (16px line): together as tall as the box.
            row.Label.SetBounds(this.S(16), cy, this.S(LabelColumn), this.S(20));
            row.Sub.SetBounds(this.S(16), cy + this.S(20), this.S(LabelColumn), this.S(16));
            row.Box.SetBounds(FieldX, cy, FieldWidth(cardW), this.S(RowHeight));
            cy += this.S(RowHeight);
            // The warning sits under its box (8px), as in the design; without a box it goes after the last row.
            bool warnHere = _hotkeyWarning.Visible && (row.Box == _warningBox || (_warningBox is null && i == _hotkeyRows.Length - 1));
            if (warnHere) cy = Below(_hotkeyWarning, cy + this.S(8), cardW);
            cy += this.S(i == _hotkeyRows.Length - 1 ? 12 : HotkeyRowGap);
        }
        cy = Below(_hotkeyHint, cy, cardW) + this.S(16);
        _hotkeysCard.SetBounds(x, y, cardW, cy);
        return y + cy;
    }

    int LayoutTranslation(int x, int y, int cardW)
    {
        int cy = SectionStart(_translationHeader, cardW);
        cy = Row(_mainLabel, _main, cy, cardW) + this.S(RowGap);
        cy = Row(_whenLabel, _when, cy, cardW) + this.S(RowGap);
        cy = Row(_secondLabel, _second, cy, cardW) + this.S(12);
        cy = Below(_translationHint, cy, cardW) + this.S(16);
        _translationCard.SetBounds(x, y, cardW, cy);
        return y + cy;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        // Footer: its own background and a top border, as in the design.
        using var back = new SolidBrush(_p.Window);
        e.Graphics.FillRectangle(back, 0, _footerY, ClientSize.Width, ClientSize.Height - _footerY);
        using var line = new Pen(_p.Border);
        e.Graphics.DrawLine(line, 0, _footerY, ClientSize.Width, _footerY);
    }

    // ---- Actions ----

    void ResetDefaults()
    {
        var d = new Settings();
        foreach (var row in _hotkeyRows) row.Box.Value = row.Get(d);
        SelectCode(_main, d.TargetLanguage);
        SelectCode(_second, d.FallbackLanguage);
        _when.SelectedIndex = d.TranslateToSecond ? 0 : 1;
        ValidateHotkeys();
    }

    static void SelectCode(ComboBox combo, string code) =>
        combo.SelectedItem = combo.Items.Cast<Item>().FirstOrDefault(i => i.Code == code) ?? combo.SelectedItem;

    void Save()
    {
        var (box, message) = FindHotkeyProblem();
        if (message is not null)
        {
            ShowHotkeyProblem(box, message);
            (box ?? _hotkey).Focus();
            return;
        }

        var settings = _current.Clone();
        foreach (var row in _hotkeyRows) row.Set(settings, row.Box.Value);
        settings.TargetLanguage = ((Item)_main.SelectedItem!).Code;
        settings.FallbackLanguage = ((Item)_second.SelectedItem!).Code;
        settings.TranslateToSecond = _when.SelectedIndex == 0;

        var error = _apply(settings);
        if (error is not null)
        {
            ShowHotkeyProblem(_hotkey, error);
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    sealed record Item(string Code, string Name)
    {
        public override string ToString() => Name;
    }
}

/// <summary>
/// Records a key combination and shows it as key caps (design: "Ctrl" "Alt" "B" chips) with a clear button.
/// </summary>
sealed class HotkeyBox : Control
{
    string _value = "";
    string[]? _partial; // modifiers held while recording
    bool _hoverClear;

    public event EventHandler? ValueChanged;

    /// <summary>A key was pressed without Ctrl/Alt/Shift/Win.</summary>
    public event EventHandler? ModifierMissing;

    public HotkeyBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Text;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Value
    {
        get => _value;
        set
        {
            _value = value ?? "";
            _partial = null;
            AccessibleName = _value;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Shows the warning border.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Conflict { get; set { if (field != value) { field = value; Invalidate(); } } }

    Rectangle ClearRect
    {
        get
        {
            int s = this.S(28);
            return new Rectangle(Width - s - this.S(3), (Height - s) / 2, s, s);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Theme.Current;
        var g = e.Graphics;
        var border = Focused ? p.Focus : Conflict ? p.WarningBorder : p.InputBorder;
        Ui.RoundRect(g, ClientRectangle, this.S(4), p.InputBack, border, Focused ? this.S(2) : 1);

        int x = this.S(9);
        var keys = _partial is not null ? _partial.Append("…").ToArray()
                 : _value.Length > 0 ? _value.Split('+') : Array.Empty<string>();
        if (keys.Length == 0)
        {
            using var font = Ui.Font(DeviceDpi, 14);
            Ui.Text(g, Strings.Hotkey_NotSet, font, p.TextMuted, new Rectangle(x, 0, Width - x, Height),
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        }
        else
        {
            using var font = Ui.Font(DeviceDpi, 12, FontStyle.Bold);
            int chipH = this.S(22);
            int cy = (Height - chipH) / 2;
            foreach (var key in keys)
            {
                int tw = Ui.Measure(key, font, flags: TextFormatFlags.SingleLine).Width;
                var chip = new Rectangle(x, cy, tw + this.S(16), chipH);
                if (key == "…")
                {
                    Ui.Text(g, key, font, p.TextMuted, chip, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
                }
                else
                {
                    // <kbd>: 1px border, 2px bottom border, 4px radius.
                    Ui.RoundRect(g, chip, this.S(4), p.KbdBorder, null);
                    var face = new Rectangle(chip.X + 1, chip.Y + 1, chip.Width - 2, chip.Height - 1 - this.S(2));
                    Ui.RoundRect(g, face, this.S(3), p.KbdBack, null);
                    Ui.Text(g, key, font, p.Text, face, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                }
                x = chip.Right + this.S(6);
            }
        }

        if (_value.Length > 0 && _partial is null)
        {
            var r = ClearRect;
            if (_hoverClear) Ui.RoundRect(g, r, this.S(4), p.AccentSoft, null);
            int s = this.S(10);
            Glyphs.Draw(g, Glyph.Close, new RectangleF(r.X + (r.Width - s) / 2f, r.Y + (r.Height - s) / 2f, s, s), p.TextMuted, 1.9f);
        }
    }

    readonly ToolTip _clearTip = new();

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool over = _value.Length > 0 && ClearRect.Contains(e.Location);
        if (over != _hoverClear)
        {
            _hoverClear = over;
            _clearTip.SetToolTip(this, over ? Strings.Settings_ClearHotkey : null); // only over the × button
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hoverClear = false;
        _clearTip.SetToolTip(this, null);
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _clearTip.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        if (_value.Length > 0 && ClearRect.Contains(e.Location)) Value = "";
        base.OnMouseDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }

    protected override void OnLostFocus(EventArgs e)
    {
        _partial = null; // drop an unfinished combination
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Capture everything except plain Tab/Esc/Enter so that Alt+… doesn't reach the menu.
        var key = keyData & Keys.KeyCode;
        var mods = keyData & Keys.Modifiers;
        if (mods == Keys.None && key is Keys.Tab or Keys.Escape or Keys.Enter)
            return base.ProcessCmdKey(ref msg, keyData);
        if (mods == Keys.Shift && key == Keys.Tab)
            return base.ProcessCmdKey(ref msg, keyData);

        Record(key, mods);
        return true;
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        // Released all modifiers without a key: forget the partial combination.
        if (_partial is not null && e.Modifiers == Keys.None && !WinDown())
        {
            _partial = null;
            Invalidate();
        }
        base.OnKeyUp(e);
    }

    static bool WinDown() => Native.IsKeyDown(Native.VK_LWIN) || Native.IsKeyDown(Native.VK_RWIN);

    void Record(Keys key, Keys mods)
    {
        bool win = WinDown();

        if (mods == Keys.None && !win && key is Keys.Back or Keys.Delete)
        {
            // Any box can be cleared; whether an empty one is acceptable is the form's validation.
            if (_value.Length > 0) Value = "";
            return;
        }

        var parts = new List<string>();
        if (mods.HasFlag(Keys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(Keys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(Keys.Shift)) parts.Add("Shift");
        if (win) parts.Add("Win");

        bool modifierOnly = key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin or Keys.None;
        if (modifierOnly)
        {
            _partial = parts.Count > 0 ? parts.ToArray() : null;
            Invalidate();
            return;
        }

        if (key == Keys.Cancel) key = Keys.Pause; // Ctrl+Pause arrives as Break
        if (parts.Count == 0 && !Hotkey.WorksAlone(key))
        {
            ModifierMissing?.Invoke(this, EventArgs.Empty);
            return;
        }

        parts.Add(key is >= Keys.D0 and <= Keys.D9 ? ((char)('0' + (key - Keys.D0))).ToString() : key.ToString());
        Value = string.Join("+", parts);
    }
}

/// <summary>Combo box drawn in the theme's colors (36px tall, as the design's selects).</summary>
sealed class ThemedComboBox : ComboBox
{
    public ThemedComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        Cursor = Cursors.Hand;
        ApplyTheme();
        ApplyDpi(DeviceDpi); // before the handle exists: changing ItemHeight later recreates the handle
    }

    Font? _ownFont;

    /// <summary>The colors the system part of the control (the list, the edit portion) is drawn with.</summary>
    public void ApplyTheme()
    {
        var p = Theme.Current;
        BackColor = p.InputBack;
        ForeColor = p.Text;
        Invalidate();
    }

    /// <summary>
    /// Font and heights for <paramref name="dpi"/>. Takes the DPI from the caller because this control's own
    /// DeviceDpi is only right once its handle exists.
    /// </summary>
    public void ApplyDpi(int dpi)
    {
        var old = _ownFont;
        Font = _ownFont = Ui.Font(dpi, 14);
        old?.Dispose();
        ItemHeight = Ui.S(dpi, 36) - 6; // the edit portion adds a 3px frame on each side
        DropDownHeight = Ui.S(dpi, 36) * 8;
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        const int WM_PAINT = 0x000F;
        if (m.Msg != WM_PAINT) return;

        // Over the system frame and arrow button: the design's 1px border, 4px radius and chevron.
        var p = Theme.Current;
        using var g = Graphics.FromHwnd(Handle);
        var r = ClientRectangle;
        if (!Enabled)
        {
            PaintDisabled(g, p, r);
            return;
        }
        int arrowW = SystemInformation.VerticalScrollBarWidth + 2;
        using (var back = new SolidBrush(p.InputBack))
        {
            g.FillRectangle(back, r.Right - arrowW - 1, 1, arrowW, r.Height - 2);
            using var frame = new Pen(back.Color, 3);
            g.DrawRectangle(frame, 1, 1, r.Width - 3, r.Height - 3);
        }
        using (var parentBack = new SolidBrush(Parent is CardPanel card ? card.Fill : Parent?.BackColor ?? p.Surface))
        using (var corner = new Pen(parentBack.Color))
            g.DrawRectangle(corner, 0, 0, r.Width - 1, r.Height - 1);
        Ui.RoundRect(g, r, this.S(4), null, Focused ? p.Focus : p.InputBorder);
        int s = this.S(12);
        Glyphs.Draw(g, Glyph.ChevronDown, new RectangleF(r.Right - this.S(12) - s, (r.Height - s) / 2f, s, s), p.TextMuted, 1.6f);
    }

    /// <summary>
    /// The system draws a disabled combo box grey; instead keep the theme's input look, with muted text and
    /// border, so it reads as "not used" rather than broken.
    /// </summary>
    void PaintDisabled(Graphics g, Palette p, Rectangle r)
    {
        using (var parentBack = new SolidBrush(Parent is CardPanel card ? card.Fill : Parent?.BackColor ?? p.Surface))
            g.FillRectangle(parentBack, r);
        Ui.RoundRect(g, r, this.S(4), p.InputBack, p.Border);
        var text = SelectedItem?.ToString() ?? "";
        Ui.Text(g, text, Font, p.TextMuted, new Rectangle(this.S(10), 0, r.Width - this.S(40), r.Height),
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        int s = this.S(12);
        Glyphs.Draw(g, Glyph.ChevronDown, new RectangleF(r.Right - this.S(12) - s, (r.Height - s) / 2f, s, s),
            Color.FromArgb(110, p.TextMuted), 1.6f);
    }

    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        var p = Theme.Current;
        bool isEdit = (e.State & DrawItemState.ComboBoxEdit) != 0;
        bool selected = !isEdit && (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? p.AccentSoft : p.InputBack))
            e.Graphics.FillRectangle(back, e.Bounds);
        if (e.Index >= 0)
        {
            var text = Items[e.Index]?.ToString() ?? "";
            var bounds = new Rectangle(e.Bounds.X + this.S(7), e.Bounds.Y, e.Bounds.Width - this.S(7), e.Bounds.Height);
            Ui.Text(e.Graphics, text, Font, Enabled ? p.Text : p.TextMuted, bounds,
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}
