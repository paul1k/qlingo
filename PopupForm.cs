using QLingo.Resources;

namespace QLingo;

/// <summary>
/// Popup near the cursor with the original and its translation (design artboard "Translation popup").
/// Closes on Esc or when it loses focus, unless pinned.
/// </summary>
sealed class PopupForm : Form
{
    const int MaxOriginalLines = 3;

    readonly Point _anchor;
    readonly bool _canReplace;
    readonly string _original;
    Palette _p = Theme.Current;

    // Recreated when the window's DPI turns out to differ from the one they were made for.
    Font _nameFont = null!, _labelFont = null!, _originalFont = null!, _translationFont = null!, _hintFont = null!;
    int _fontDpi;
    readonly QtButton _pin, _close, _copy, _replace;
    readonly TextBox _box;
    readonly ToolTip _tips = new();

    string _sourceName = "…";
    string _targetName;
    string _translationLabel = Strings.Popup_Translation;
    Color _translationLabelColor;
    string? _translation;
    bool _failed;
    bool _pinned;

    // Layout results (client coordinates).
    int _separatorY;
    Rectangle _originalLabel, _originalText, _card, _cardLabel, _hint;

    public event Action<string>? ReplaceRequested;

    public PopupForm(Point anchor, string original, string targetLanguage, bool canReplace)
    {
        _anchor = anchor;
        _original = original.ReplaceLineEndings(" ").Trim();
        _canReplace = canReplace;
        _targetName = Localization.ShortLanguageName(targetLanguage);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Text = Strings.Popup_Translation;

        CreateFonts();

        _pin = IconButton(Glyph.Pin, Strings.Popup_Pin);
        _pin.Click += (_, _) => TogglePin();
        _close = IconButton(Glyph.Close, Strings.Popup_Close);
        _close.GlyphPx = 11;
        _close.Click += (_, _) => Close();

        _box = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            WordWrap = true,
            BorderStyle = BorderStyle.None,
            Font = _translationFont,
            ScrollBars = ScrollBars.None,
            TabStop = false,
            Text = Strings.Popup_Translating,
        };

        _copy = new QtButton { Text = Strings.Popup_Copy, Icon = Glyph.Copy, Kind = ButtonKind.Secondary, Enabled = false };
        _copy.Click += (_, _) => CopyAndClose();
        _replace = new QtButton { Text = Strings.Popup_Replace, Kind = ButtonKind.Primary, Bold = true, Enabled = false, Visible = canReplace };
        _replace.Click += (_, _) => Replace();
        _tips.SetToolTip(_copy, Strings.Popup_CopyTip);
        _tips.SetToolTip(_replace, Strings.Popup_ReplaceTip);

        Controls.AddRange(new Control[] { _pin, _close, _box, _copy, _replace });
        ApplyTheme();
        Relayout();
        Theme.Changed += ApplyTheme; // a pinned popup outlives a theme switch
    }

    QtButton IconButton(Glyph glyph, string tip)
    {
        var b = new QtButton { Kind = ButtonKind.Ghost, Icon = glyph, TabStop = false };
        _tips.SetToolTip(b, tip);
        return b;
    }

    void CreateFonts()
    {
        _fontDpi = DeviceDpi;
        _nameFont = Ui.Font(DeviceDpi, 13, FontStyle.Bold);
        _labelFont = Ui.Font(DeviceDpi, 11, FontStyle.Bold);
        _originalFont = Ui.Font(DeviceDpi, 13);
        _translationFont = Ui.Font(DeviceDpi, 16);
        _hintFont = Ui.Font(DeviceDpi, 12);
    }

    /// <summary>
    /// The constructor measures with the system DPI; the window may open on a monitor with another scaling
    /// (or the scaling may change later), and then the fonts and the layout have to follow.
    /// </summary>
    void RescaleIfDpiChanged()
    {
        if (_fontDpi == DeviceDpi) return;
        Font[] old = { _nameFont, _labelFont, _originalFont, _translationFont, _hintFont };
        CreateFonts();
        _box.Font = _translationFont;
        foreach (var font in old) font.Dispose();
        Relayout();
        Invalidate(true);
    }

    /// <summary>Colors that are stored rather than read while painting; the child controls read the theme themselves.</summary>
    void ApplyTheme()
    {
        _p = Theme.Current;
        BackColor = _p.Surface;
        _box.BackColor = _p.TranslationBack;
        _box.ForeColor = _translation is null && !_failed ? _p.TextMuted : _p.Text; // muted while "Translating…"
        _translationLabelColor = _failed ? _p.Warning : _p.TranslationLabel;
        if (IsHandleCreated) Theme.StyleWindow(Handle, rounded: true);
        Invalidate(true);
    }

    // Child handles exist by now, so the buttons measure themselves with the window's real DPI too.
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

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.StyleWindow(Handle, rounded: true);
    }

    public void ShowResult(Translation t)
    {
        if (IsDisposed) return;
        _translation = t.Text;
        _sourceName = Localization.ShortLanguageName(t.SourceLanguage);
        _targetName = Localization.ShortLanguageName(t.TargetLanguage);
        _box.ForeColor = _p.Text;
        _box.Text = t.Text.ReplaceLineEndings("\r\n");
        _box.SelectionStart = 0;
        _box.SelectionLength = 0;
        _copy.Enabled = true;
        _replace.Enabled = true;
        Relayout();
        Invalidate();
        _copy.Focus();
    }

    public void ShowError(string message)
    {
        if (IsDisposed) return;
        _failed = true;
        _translationLabel = Strings.Popup_Error;
        _translationLabelColor = _p.Warning;
        _box.ForeColor = _p.Text;
        _box.Text = message;
        Relayout();
        Invalidate();
    }

    void Relayout()
    {
        int w = this.S(440);
        int pad = this.S(16);
        int inner = w - 2 * pad;

        // Header: 10px padding, 28px buttons.
        int headerH = this.S(48);
        int btn = this.S(28);
        _close.Bounds = new Rectangle(w - this.S(8) - btn, (headerH - btn) / 2, btn, btn);
        _pin.Bounds = new Rectangle(_close.Left - this.S(6) - btn, _close.Top, btn, btn);
        _separatorY = headerH;

        // Original.
        int y = headerH + 1 + this.S(14);
        _originalLabel = new Rectangle(pad, y, inner, this.S(16));
        y += this.S(16) + this.S(4);
        int lineH = Ui.Measure("Ag", _originalFont).Height;
        int originalH = Math.Min(Ui.Measure(_original, _originalFont, inner).Height, lineH * MaxOriginalLines);
        _originalText = new Rectangle(pad, y, inner, originalH);
        y += originalH + this.S(14);

        // Translation card: 12/14 padding, label, 4px gap, text (scrolls past 300px).
        int cardInner = inner - 2 * this.S(14);
        int textH = Ui.Measure(_box.Text, _translationFont, cardInner - this.S(4)).Height;
        // Up to 300px, and never taller than what fits on the screen with the rest of the popup (~250px).
        int maxText = Math.Max(this.S(72), Math.Min(this.S(300), WorkArea.Height - (y + this.S(12 + 16 + 4 + 12 + 14 + 32 + 14)) - this.S(16)));
        _box.ScrollBars = textH > maxText ? ScrollBars.Vertical : ScrollBars.None;
        textH = Math.Clamp(textH, this.S(24), maxText);
        _cardLabel = new Rectangle(pad + this.S(14), y + this.S(12), cardInner, this.S(16));
        _box.Bounds = new Rectangle(pad + this.S(14), _cardLabel.Bottom + this.S(4), cardInner, textH);
        _card = new Rectangle(pad, y, inner, this.S(12) + this.S(16) + this.S(4) + textH + this.S(12));
        y = _card.Bottom + this.S(14);

        // Footer.
        int bh = this.S(32);
        _replace.Size = new Size(_replace.PreferredWidth(0, 14), bh);
        _copy.Size = new Size(_copy.PreferredWidth(0, 14), bh);
        int right = w - pad;
        if (_replace.Visible)
        {
            _replace.Location = new Point(right - _replace.Width, y);
            right = _replace.Left - this.S(8);
        }
        _copy.Location = new Point(right - _copy.Width, y);
        _hint = new Rectangle(pad, y, _copy.Left - pad, bh);
        y += bh + this.S(14);

        ClientSize = new Size(w, y);
        PlaceNearAnchor();
    }

    /// <summary>
    /// Below-right of the cursor, or above it when there's no room; always inside the working area,
    /// so it never covers the taskbar (e.g. when opened from the tray icon).
    /// </summary>
    void PlaceNearAnchor()
    {
        var area = Rectangle.Inflate(WorkArea, -this.S(8), -this.S(8)); // keep a small gap from the taskbar and edges
        int x = _anchor.X + this.S(12);
        int y = _anchor.Y + this.S(18);
        if (y + Height > area.Bottom) y = _anchor.Y - Height - this.S(8);
        x = Math.Max(area.Left, Math.Min(x, area.Right - Width));
        y = Math.Max(area.Top, Math.Min(y, area.Bottom - Height));
        Location = new Point(x, y);
    }

    Rectangle WorkArea => Screen.FromPoint(_anchor).WorkingArea;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;

        // Border (Windows 11 also draws one via DWM in the same color).
        using (var border = new Pen(_p.MenuBorder))
            g.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);

        // Header: icon, "Source ⇄ Target".
        int headerH = _separatorY;
        int icon = this.S(18);
        int x = this.S(14);
        g.DrawImage(AppIcon.Cached(icon), x, (headerH - icon) / 2);
        x += icon + this.S(8);
        x = DrawName(g, _sourceName, x, headerH);
        int swap = this.S(28);
        var swapRect = new Rectangle(x + this.S(6), (headerH - swap) / 2, swap, swap);
        Ui.RoundRect(g, swapRect, this.S(4), _p.AccentSoft, null);
        int sg = this.S(14);
        Glyphs.Draw(g, Glyph.Swap, new RectangleF(swapRect.X + (swap - sg) / 2f, swapRect.Y + (swap - sg) / 2f, sg, sg), _p.AccentSoftText);
        DrawName(g, _targetName, swapRect.Right + this.S(6), headerH, _pin.Left - this.S(6));

        using (var sep = new Pen(_p.Separator))
            g.DrawLine(sep, 1, _separatorY, ClientSize.Width - 2, _separatorY);

        // Original.
        Ui.Text(g, Strings.Popup_Original.ToUpper(), _labelFont, _p.TextMuted, _originalLabel, TextFormatFlags.SingleLine);
        Ui.Text(g, _original, _originalFont, _p.TextSecondary, _originalText,
            TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl);

        // Translation card.
        Ui.RoundRect(g, _card, this.S(8), _p.TranslationBack, null);
        Ui.Text(g, _translationLabel.ToUpper(), _labelFont, _translationLabelColor, _cardLabel, TextFormatFlags.SingleLine);

        // Footer hint.
        Ui.Text(g, Strings.Popup_EscHint, _hintFont, _p.TextMuted, _hint, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
    }

    int DrawName(Graphics g, string name, int x, int headerH, int maxRight = int.MaxValue)
    {
        var size = Ui.Measure(name, _nameFont, flags: TextFormatFlags.SingleLine);
        int width = Math.Min(size.Width + 2, Math.Max(0, maxRight - x));
        Ui.Text(g, name, _nameFont, _p.Text, new Rectangle(x, 0, width, headerH),
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        return x + width;
    }

    void TogglePin()
    {
        _pinned = !_pinned;
        _pin.Active = _pinned;
        _tips.SetToolTip(_pin, _pinned ? Strings.Popup_Unpin : Strings.Popup_Pin);
    }

    void CopyAndClose()
    {
        if (_translation is null) return;
        ClipboardHelper.SetText(_translation);
        Close();
    }

    void Replace()
    {
        if (_translation is null || !_canReplace) return;
        var text = _translation;
        Close();
        ReplaceRequested?.Invoke(text);
    }

    protected override bool ShowWithoutActivation => false;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        Native.SetForegroundWindow(Handle);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        if (!_pinned && !IsDisposed) BeginInvoke(Close);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Enter && e.Control)
        {
            Replace();
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Enter)
        {
            CopyAndClose();
            e.Handled = true;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Theme.Changed -= ApplyTheme;
            _tips.Dispose();
            _nameFont.Dispose();
            _labelFont.Dispose();
            _originalFont.Dispose();
            _translationFont.Dispose();
            _hintFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
