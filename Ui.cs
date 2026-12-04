using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace QLingo;

/// <summary>Shared drawing helpers. Sizes are given in design pixels (96 DPI) and scaled per control.</summary>
static class Ui
{
    static readonly string FontFamilyName = PickFont("Segoe UI Variable Text", "Segoe UI");

    static string PickFont(params string[] names)
    {
        using var installed = new InstalledFontCollection();
        foreach (var name in names)
            if (installed.Families.Any(f => f.Name == name)) return name;
        return SystemFonts.MessageBoxFont?.FontFamily.Name ?? "Segoe UI";
    }

    public static int S(int dpi, float px) => (int)Math.Round(px * dpi / 96f);
    public static int S(this Control c, float px) => S(c.DeviceDpi, px);

    public static Font Font(int dpi, float px, FontStyle style = FontStyle.Regular) =>
        new(FontFamilyName, px * dpi / 96f, style, GraphicsUnit.Pixel);

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Fills and/or outlines a rounded rectangle with a crisp 1px border inside <paramref name="r"/>.</summary>
    public static void RoundRect(Graphics g, Rectangle r, float radius, Color? fill, Color? border, float borderWidth = 1)
    {
        var old = g.SmoothingMode;
        var oldOffset = g.PixelOffsetMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (fill is { } f)
        {
            // Half-pixel offset: straight edges land on pixel boundaries, so the fill covers exactly
            // r.Left..r.Right-1 with crisp sides (only the rounded corners are anti-aliased).
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using var path = Round(r, radius);
            using var brush = new SolidBrush(f);
            g.FillPath(brush, path);
            g.PixelOffsetMode = oldOffset;
        }
        if (border is { } b && borderWidth > 0)
        {
            float inset = borderWidth / 2f;
            using var path = Round(new RectangleF(r.X + inset, r.Y + inset, r.Width - borderWidth, r.Height - borderWidth), radius);
            using var pen = new Pen(b, borderWidth);
            g.DrawPath(pen, path);
        }
        g.SmoothingMode = old;
    }

    public static void Text(Graphics g, string text, Font font, Color color, Rectangle bounds, TextFormatFlags flags) =>
        TextRenderer.DrawText(g, text, font, bounds, color, flags | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

    public static Size Measure(string text, Font font, int width = int.MaxValue, TextFormatFlags flags = TextFormatFlags.WordBreak) =>
        TextRenderer.MeasureText(text.Length == 0 ? " " : text, font, new Size(width, int.MaxValue),
            flags | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

    /// <summary>A glyph rendered to a bitmap, e.g. for menu items.</summary>
    public static Bitmap GlyphBitmap(Glyph glyph, int size, Color color, float stroke = 1.5f)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        Glyphs.Draw(g, glyph, new RectangleF(0, 0, size, size), color, stroke);
        return bmp;
    }
}

enum Glyph { Clipboard, Swap, Pause, Play, Globe, ThemeHalf, Check, Gear, Info, Exit, Copy, Pin, Close, Reset, ChevronRight, ChevronDown, Warning }

/// <summary>Line icons from the design mockups (16×16 SVG view boxes, round caps and joins).</summary>
static class Glyphs
{
    public static void Draw(Graphics g, Glyph glyph, RectangleF r, Color color, float stroke = 1.5f)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(r.X, r.Y);
        g.ScaleTransform(r.Width / 16f, r.Height / 16f);
        using var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);

        void L(params float[] xy)
        {
            var pts = new PointF[xy.Length / 2];
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(xy[2 * i], xy[2 * i + 1]);
            g.DrawLines(pen, pts);
        }
        void Circle(float cx, float cy, float rr) => g.DrawEllipse(pen, cx - rr, cy - rr, 2 * rr, 2 * rr);
        void Dot(float cx, float cy, float rr) => g.FillEllipse(brush, cx - rr, cy - rr, 2 * rr, 2 * rr);
        void RoundBox(float x, float y, float w, float h, float rad)
        {
            using var p = Ui.Round(new RectangleF(x, y, w, h), rad);
            g.DrawPath(pen, p);
        }

        switch (glyph)
        {
            case Glyph.Clipboard:
                RoundBox(3, 2.5f, 10, 12, 1.5f);
                L(6, 1.5f, 10, 1.5f, 10, 4, 6, 4, 6, 1.5f);
                break;
            case Glyph.Swap:
                L(2, 5, 13, 5); L(10, 2, 13, 5, 10, 8);
                L(14, 11, 3, 11); L(6, 8, 3, 11, 6, 14);
                break;
            case Glyph.Pause:
                L(6, 3.5f, 6, 12.5f); L(10, 3.5f, 10, 12.5f);
                break;
            case Glyph.Play:
                L(5, 3, 13, 8, 5, 13, 5, 3);
                break;
            case Glyph.Globe:
                Circle(8, 8, 6.5f);
                L(1.5f, 8, 14.5f, 8);
                g.DrawBezier(pen, 8, 1.5f, 5.5f, 4, 5.5f, 12, 8, 14.5f);
                g.DrawBezier(pen, 8, 1.5f, 10.5f, 4, 10.5f, 12, 8, 14.5f);
                break;
            case Glyph.ThemeHalf:
                Circle(8, 8, 6.5f);
                g.FillPie(brush, 1.5f, 1.5f, 13, 13, -90, 180);
                break;
            case Glyph.Check:
                L(3, 8.5f, 6.5f, 12, 13, 4.5f);
                break;
            case Glyph.Gear:
                Circle(8, 8, 2.2f);
                L(8, 1.5f, 8, 3.5f); L(8, 12.5f, 8, 14.5f); L(1.5f, 8, 3.5f, 8); L(12.5f, 8, 14.5f, 8);
                L(3.4f, 3.4f, 4.8f, 4.8f); L(11.2f, 11.2f, 12.6f, 12.6f); L(3.4f, 12.6f, 4.8f, 11.2f); L(11.2f, 4.8f, 12.6f, 3.4f);
                break;
            case Glyph.Info:
                Circle(8, 8, 6.5f);
                L(8, 7, 8, 11.5f);
                Dot(8, 4.8f, 0.8f);
                break;
            case Glyph.Exit:
                L(6, 2.5f, 3.5f, 2.5f, 2.5f, 3.5f, 2.5f, 12.5f, 3.5f, 13.5f, 6, 13.5f);
                L(10, 5, 13, 8, 10, 11); L(13, 8, 6, 8);
                break;
            case Glyph.Copy:
                RoundBox(5, 5, 9, 9, 1.5f);
                L(11, 5, 11, 3.5f, 9.5f, 2, 3.5f, 2, 2, 3.5f, 2, 9.5f, 3.5f, 11, 5, 11);
                break;
            case Glyph.Pin:
                L(6, 2, 10, 2, 9.5f, 6.5f, 12, 9, 4, 9, 6.5f, 6.5f, 6, 2);
                L(8, 9, 8, 14);
                break;
            case Glyph.Close:
                L(3, 3, 13, 13); L(13, 3, 3, 13);
                break;
            case Glyph.Reset:
                // M2.5 8 A5.5 5.5 0 1 0 4.2 4: a large arc around the centre, counter-clockwise.
                g.DrawArc(pen, 2.5f, 2.5f, 11, 11, 180, -313.5f);
                L(2, 1.8f, 2, 4.8f, 5, 4.8f);
                break;
            case Glyph.ChevronRight:
                L(6, 3.3f, 10.7f, 8, 6, 12.7f);
                break;
            case Glyph.ChevronDown:
                L(3.3f, 6, 8, 10.7f, 12.7f, 6);
                break;
            case Glyph.Warning:
                L(8, 1.5f, 15, 14, 1, 14, 8, 1.5f);
                L(8, 6, 8, 9.5f);
                Dot(8, 11.8f, 0.9f);
                break;
        }
        g.Restore(state);
    }
}

enum ButtonKind { Primary, Secondary, Ghost }

/// <summary>Flat button from the design: 4px radius, primary (accent fill) or secondary (outlined), optional glyph.</summary>
class QtButton : Control, IButtonControl
{
    bool _hover, _pressed, _spaceDown;

    public QtButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    [DefaultValue(ButtonKind.Secondary)] public ButtonKind Kind { get; set; } = ButtonKind.Secondary;
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Glyph? Icon { get; set; }
    /// <summary>Highlighted (e.g. a pinned toggle or the selected segment).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Active { get; set { field = value; Invalidate(); } }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public float Radius { get; set; } = 4;
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Bold { get; set; }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public float FontPx { get; set; } = 14;
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public float GlyphPx { get; set; } = 14;
    [DefaultValue(DialogResult.None)] public DialogResult DialogResult { get; set; }

    public void NotifyDefault(bool value) { } // the default button isn't drawn differently
    public void PerformClick() { if (Enabled && Visible) OnClick(EventArgs.Empty); }

    /// <summary>Width that fits the text and glyph, at least <paramref name="minPx"/> design pixels.</summary>
    public int PreferredWidth(float minPx = 0, float padPx = 14)
    {
        using var font = Ui.Font(DeviceDpi, FontPx, Bold ? FontStyle.Bold : FontStyle.Regular);
        int w = Ui.Measure(Text, font, flags: TextFormatFlags.SingleLine).Width + this.S(padPx * 2);
        if (Icon is not null && Text.Length > 0) w += this.S(GlyphPx + 6);
        if (Text.Length == 0) w = this.S(28);
        return Math.Max(w, this.S(minPx));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Theme.Current;
        var g = e.Graphics;
        var r = ClientRectangle;

        Color? fill, border = null;
        Color fore;
        switch (Kind)
        {
            case ButtonKind.Primary:
                fill = Enabled ? (_pressed ? ControlPaint.Dark(p.Accent, 0.1f) : _hover ? ControlPaint.Dark(p.Accent, 0.05f) : p.Accent) : p.InputBorder;
                fore = Color.White;
                break;
            case ButtonKind.Secondary:
                fill = _hover || _pressed ? p.AccentSoft : p.SecondaryButton;
                border = p.InputBorder;
                fore = Enabled ? p.Text : p.TextMuted;
                break;
            default: // ghost
                fill = Active ? p.AccentSoft : (_hover || _pressed ? p.AccentSoft : null);
                fore = Active ? p.AccentSoftText : p.TextMuted;
                break;
        }
        if (Kind == ButtonKind.Secondary && Active) { fill = p.Accent; fore = Color.White; border = p.Accent; }

        Ui.RoundRect(g, r, this.S(Radius), fill, border);

        using var font = Ui.Font(DeviceDpi, FontPx, Bold ? FontStyle.Bold : FontStyle.Regular);
        int glyph = this.S(GlyphPx);
        if (Text.Length == 0 && Icon is { } only)
        {
            Glyphs.Draw(g, only, new RectangleF((r.Width - glyph) / 2f, (r.Height - glyph) / 2f, glyph, glyph), fore);
        }
        else
        {
            var textSize = Ui.Measure(Text, font, flags: TextFormatFlags.SingleLine);
            int total = textSize.Width + (Icon is null ? 0 : glyph + this.S(6));
            int x = (r.Width - total) / 2;
            if (Icon is { } icon)
            {
                Glyphs.Draw(g, icon, new RectangleF(x, (r.Height - glyph) / 2f, glyph, glyph), fore);
                x += glyph + this.S(6);
            }
            Ui.Text(g, Text, font, fore, new Rectangle(x, 0, textSize.Width + 2, r.Height),
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        if (Focused && ShowFocusCues)
            Ui.RoundRect(g, Rectangle.Inflate(r, -1, -1), this.S(Radius), null, p.Focus, this.S(1.5f));
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnLostFocus(EventArgs e)
    {
        if (_spaceDown) _spaceDown = _pressed = false;
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (DialogResult != DialogResult.None && FindForm() is { } form) form.DialogResult = DialogResult;
    }

    // Space clicks on release, like a standard button — but only when the press started here: a key-up alone
    // can arrive after the focus moved to this button (e.g. the Enter that opened the window from a menu).
    // Enter isn't handled here at all: the form clicks its default button (the focused one) on key-down.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode != Keys.Space) return;
        _spaceDown = _pressed = true;
        Invalidate();
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.KeyCode != Keys.Space || !_spaceDown) return;
        _spaceDown = _pressed = false;
        Invalidate();
        PerformClick();
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Space || base.IsInputKey(keyData);
}

/// <summary>A rounded card (border + surface fill) that hosts child controls.</summary>
sealed class CardPanel : Panel
{
    public CardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color Fill { get; set; }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color? Stroke { get; set; }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public float Radius { get; set; } = 8;

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // Paint the parent's color in the corners, then the card.
        using (var back = new SolidBrush(Parent?.BackColor ?? BackColor))
            e.Graphics.FillRectangle(back, ClientRectangle);
        Ui.RoundRect(e.Graphics, ClientRectangle, this.S(Radius), Fill, Stroke);
    }
}

/// <summary>Label painted with TextRenderer in the design's pixel font sizes.</summary>
sealed class QtLabel : Control
{
    public QtLabel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        TabStop = false;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public float FontPx { get; set; } = 14;
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public FontStyle Style { get; set; }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Uppercase { get; set; }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool Wrap { get; set; }
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Glyph? Icon { get; set; }

    string Shown => Uppercase ? Text.ToUpper(System.Globalization.CultureInfo.CurrentUICulture) : Text;

    /// <summary>Height needed at the current width.</summary>
    public int PreferredHeightFor(int width)
    {
        using var font = Ui.Font(DeviceDpi, FontPx, Style);
        int textWidth = width - (Icon is null ? 0 : this.S(22));
        return Wrap ? Ui.Measure(Shown, font, textWidth).Height : Ui.Measure(Shown, font, flags: TextFormatFlags.SingleLine).Height;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var font = Ui.Font(DeviceDpi, FontPx, Style);
        var r = ClientRectangle;
        if (Icon is { } icon)
        {
            int s = this.S(14);
            Glyphs.Draw(e.Graphics, icon, new RectangleF(0, this.S(1), s, s), ForeColor);
            r = new Rectangle(r.X + this.S(22), r.Y, r.Width - this.S(22), r.Height);
        }
        var flags = Wrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        Ui.Text(e.Graphics, Shown, font, ForeColor, r, flags);
    }

    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
}
