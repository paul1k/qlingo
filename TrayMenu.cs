using System.ComponentModel;

namespace QLingo;

/// <summary>Menu item that shows a value on the right, before the submenu arrow ("Theme   System  ›").</summary>
sealed class ValueMenuItem : ToolStripMenuItem
{
    public ValueMenuItem(Glyph glyph) { Glyph = glyph; }

    /// <summary>Icon; can change with the item's state (Pause ↔ Resume).</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Glyph? Glyph { get; set; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? Value { get; set; }
}

/// <summary>
/// Non-interactive, custom-painted menu row. Based on ToolStripMenuItem (not ToolStripItem/Separator) so that it
/// spans the full menu width instead of starting after the image margin.
/// </summary>
abstract class PaintedMenuItem : ToolStripMenuItem
{
    protected PaintedMenuItem() { AutoSize = false; }

    public override bool CanSelect => false;

    protected abstract void PaintRow(Graphics g, int dpi);

    protected override void OnPaint(PaintEventArgs e) => PaintRow(e.Graphics, Owner?.DeviceDpi ?? 96);
}

/// <summary>
/// Empty row at the top and bottom of a menu. ToolStripDropDownMenu forces a 2px vertical padding, so these
/// make the gap between the menu border and the first/last row 6px — the same as on the sides.
/// </summary>
sealed class MenuSpacerItem : PaintedMenuItem
{
    public MenuSpacerItem(float heightPx) { HeightPx = heightPx; }

    /// <summary>Height in design pixels (tuned on screenshots so the gap to the border is the design's 4px).</summary>
    public float HeightPx { get; }

    protected override void PaintRow(Graphics g, int dpi) { }
}

/// <summary>
/// Separator line with 4px side margins inside the menu padding, as in the design. Its 5px row puts the line
/// 4px from the neighbouring highlights (2px here + 2px of each row's half gap).
/// </summary>
sealed class MenuSeparatorItem : PaintedMenuItem
{
    protected override void PaintRow(Graphics g, int dpi)
    {
        var c = TrayMenuRenderer.Content(this);
        using var pen = new Pen(Theme.Current.Separator);
        int y = Height / 2;
        g.DrawLine(pen, c.Left + Ui.S(dpi, 4), y, c.Right - Ui.S(dpi, 4), y);
    }
}

/// <summary>Top of the tray menu: app icon, name and status ("On · EN ⇄ BE").</summary>
sealed class MenuHeaderItem : PaintedMenuItem
{
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Status { get; set; } = "";

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Paused { get; set; }

    protected override void PaintRow(Graphics g, int dpi) => PaintHeader(g, dpi);

    void PaintHeader(Graphics g, int dpi)
    {
        var p = Theme.Current;
        int S(float v) => Ui.S(dpi, v);

        int icon = S(28);
        int x = TrayMenuRenderer.Content(this).Left + S(10);
        g.DrawImage(AppIcon.Cached(icon), x, (Height - icon) / 2);
        x += icon + S(10);

        using var bold = Ui.Font(dpi, 14, FontStyle.Bold);
        using var small = Ui.Font(dpi, 12);
        int top = (Height - S(20) - S(16)) / 2;
        Ui.Text(g, "qLingo", bold, p.Text, new Rectangle(x, top, Width - x, S(20)), TextFormatFlags.SingleLine);

        int dot = S(8);
        int sy = top + S(20);
        using (var brush = new SolidBrush(Paused ? p.TextMuted : p.SuccessDot))
        {
            var state = g.Save();
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(brush, x, sy + (S(16) - dot) / 2f, dot, dot);
            g.Restore(state);
        }
        Ui.Text(g, Status, small, Paused ? p.TextMuted : p.Success, new Rectangle(x + dot + S(6), sy, Width - x, S(16)),
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>
/// Draws the tray menu in the current theme as in the design artboards "Tray menu", "Tray menu — submenu"
/// and their "— dark" versions.
/// </summary>
sealed class TrayMenuRenderer : ToolStripRenderer
{
    static int S(ToolStripItem item, float v) => Ui.S(item.Owner?.DeviceDpi ?? 96, v);

    /// <summary>Design: 4px menu padding and a 4px gap between rows (row = 40px + 4px, i.e. 2px above and below).</summary>
    public const float PaddingPx = 4, RowGapPx = 4;

    /// <summary>Gap between the parent row's highlight and its submenu's border (design: 4px).</summary>
    public const float SubmenuGapPx = 4;

    /// <summary>
    /// The item's row in its own coordinates: 1px border + 4px menu padding from the menu's sides, and half the
    /// 4px row gap above and below. Computed from the real menu bounds because ToolStripDropDownMenu ignores
    /// horizontal Padding for items, and rows don't span the whole menu (e.g. 376px in a 380px menu).
    /// </summary>
    public static Rectangle Content(ToolStripItem item)
    {
        int ownerWidth = item.Owner?.Width ?? item.Width;
        int itemLeft = Math.Max(0, item.Bounds.X);
        int itemRight = ownerWidth - itemLeft - item.Width;
        int edge = 1 + S(item, PaddingPx);
        int left = Math.Max(0, edge - itemLeft);
        int right = Math.Max(0, edge - itemRight);
        int half = item is PaintedMenuItem ? 0 : S(item, RowGapPx / 2);
        return new Rectangle(left, half, item.Width - left - right, item.Height - 2 * half);
    }

    // Design: items have 10px side padding, a 16px icon and a 10px gap before the text.
    static RectangleF IconRect(ToolStripItem item)
    {
        int s = S(item, 16);
        return new RectangleF(Content(item).Left + S(item, 10), (item.Height - s) / 2f, s, s);
    }

    static int TextX(ToolStripItem item) => Content(item).Left + S(item, 10 + 16 + 10);

    /// <summary>Right edge for right-aligned content (shortcut, chevron): 10px item padding.</summary>
    static int RightX(ToolStripItem item) => Content(item).Right - S(item, 10);

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var back = new SolidBrush(Theme.Current.Surface);
        e.Graphics.FillRectangle(back, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(Theme.Current.MenuBorder);
        var r = e.AffectedBounds;
        e.Graphics.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
    }

    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { /* same as the background */ }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        Ui.RoundRect(e.Graphics, Content(e.Item), S(e.Item, 4), Theme.Current.AccentSoft, null);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        var p = Theme.Current;
        bool isShortcut = e.Item is ToolStripMenuItem mi && e.Text == mi.ShortcutKeyDisplayString;
        using var font = Ui.Font(e.Item.Owner?.DeviceDpi ?? 96, isShortcut ? 12 : 14);
        var color = !e.Item.Enabled ? p.TextMuted : isShortcut ? p.TextMuted : p.Text;
        int textX = TextX(e.Item), right = RightX(e.Item);
        var r = new Rectangle(textX, 0, right - textX, e.Item.Height);
        var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        if (isShortcut) flags |= TextFormatFlags.Right;
        Ui.Text(e.Graphics, e.Text ?? "", font, color, r, flags);

        // Submenu: "value  ›" on the right (design: 10px gap between value and the 12px chevron).
        if (!isShortcut && e.Item is ToolStripMenuItem { HasDropDownItems: true })
        {
            int s = S(e.Item, 12);
            Glyphs.Draw(e.Graphics, Glyph.ChevronRight, new RectangleF(right - s, (e.Item.Height - s) / 2f, s, s), p.TextMuted);
            if (e.Item is ValueMenuItem { Value: { } value })
            {
                using var small = Ui.Font(e.Item.Owner?.DeviceDpi ?? 96, 12);
                var vr = new Rectangle(textX, 0, right - s - S(e.Item, 10) - textX, e.Item.Height);
                Ui.Text(e.Graphics, value, small, p.TextMuted, vr, flags | TextFormatFlags.Right);
            }
        }
    }

    protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
    {
        if (e.Image is not null) e.Graphics.DrawImage(e.Image, IconRect(e.Item));
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) =>
        Glyphs.Draw(e.Graphics, Glyph.Check, IconRect(e.Item), Theme.Current.AccentSoftText, 1.8f);

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { /* drawn with the item text */ }
}
