using System.Diagnostics;
using System.Reflection;
using QLingo.Resources;

namespace QLingo;

/// <summary>"About" window (design artboard "About").</summary>
sealed class AboutForm : Form
{
    const string SiteUrl = "https://paul1k.github.io/qlingo";
    const string SiteText = "qLingo";
    const string Author = "Paul Harbuzoŭ";
    const string AuthorUrl = "https://github.com/paul1k";
    const string Copyright = "© 2026 " + Author;

    Palette _p = Theme.Current;
    readonly QtButton _close;
    readonly LinkLabel _link, _copyright;
    int _footerY;
    Rectangle _descriptionRect;

    // Like the title and the button, taken once: an open window keeps its language until reopened.
    readonly string _description = Strings.About_Description;
    readonly string _versionText = VersionText();

    // Recreated when the window's DPI turns out to differ from the one they were made for.
    Font? _titleFont, _bodyFont, _smallFont;
    int _layoutDpi;

    public AboutForm()
    {
        Text = Strings.About_Title;
        Icon = AppIcon.WindowIcon(SystemInformation.SmallIconSize);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        DoubleBuffered = true;

        _link = Link(SiteText, SiteUrl);
        // Only the author's name is a link; "© 2026" stays plain text.
        _copyright = Link(Copyright, AuthorUrl);
        _copyright.LinkArea = new LinkArea(Copyright.Length - Author.Length, Author.Length);

        _close = new QtButton { Text = Strings.About_Close, Kind = ButtonKind.Primary, Bold = true };
        _close.Click += (_, _) => Close();
        AcceptButton = _close;
        CancelButton = _close;

        Controls.AddRange(new Control[] { _link, _copyright, _close });
        ApplyTheme();
        Relayout();
        Theme.Changed += ApplyTheme;
    }

    /// <summary>A link that opens <paramref name="url"/> in the browser.</summary>
    LinkLabel Link(string text, string url)
    {
        var link = new LinkLabel
        {
            Text = text,
            AutoSize = true,
            LinkBehavior = LinkBehavior.HoverUnderline,
        };
        link.LinkClicked += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                // No browser / association: show the address so it can be opened by hand.
                MessageBox.Show(this, string.Format(Strings.About_LinkFailed, url), Strings.About_Title,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        };
        return link;
    }

    /// <summary>Colors that are stored rather than read while painting; the button reads the theme itself.</summary>
    void ApplyTheme()
    {
        _p = Theme.Current;
        BackColor = _p.Surface;
        ForeColor = _p.Text;
        foreach (var link in new[] { _link, _copyright })
        {
            link.LinkColor = link.ActiveLinkColor = link.VisitedLinkColor = _p.Link;
            link.BackColor = _p.Surface;
        }
        _copyright.ForeColor = _p.TextMuted; // the part that isn't a link
        if (IsHandleCreated) Theme.StyleWindow(Handle);
        Invalidate(true);
    }

    /// <summary>Fonts, size and positions for the window's current DPI.</summary>
    void Relayout()
    {
        _layoutDpi = DeviceDpi;
        Font?[] old = { _titleFont, _bodyFont, _smallFont };
        _titleFont = Ui.Font(DeviceDpi, 24, FontStyle.Bold);
        _bodyFont = Ui.Font(DeviceDpi, 14);
        _smallFont = Ui.Font(DeviceDpi, 13);
        _link.Font = _copyright.Font = _smallFont;
        foreach (var font in old) font?.Dispose();

        ClientSize = new Size(this.S(480), this.S(340));

        // Under the header row (28px top padding, 72px icon, 20px gap): description, link, copyright.
        int x = this.S(32);
        int y = this.S(28) + this.S(72) + this.S(20);
        int width = ClientSize.Width - 2 * x;
        _descriptionRect = new Rectangle(x, y, width, Ui.Measure(_description, _bodyFont, width).Height);
        _link.Location = new Point(x, _descriptionRect.Bottom + this.S(16));
        _copyright.Location = new Point(x, _link.Top + _link.PreferredHeight + this.S(6));

        _footerY = this.S(340 - 60);
        _close.Size = new Size(_close.PreferredWidth(112, 16), this.S(32));
        _close.Location = new Point(ClientSize.Width - this.S(24) - _close.Width, _footerY + this.S(14));
        Invalidate();
    }

    /// <summary>"Version 1.0.0 (build 57)"; the build part is left out when the build number is unknown (0).</summary>
    static string VersionText()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var v = assembly.GetName().Version ?? new Version(1, 0, 0);
        string version = $"{v.Major}.{v.Minor}.{v.Build}";

        // The build number (commit count) is the fourth part of FileVersion, see SetBuildNumber in the .csproj.
        string? file = assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version;
        return System.Version.TryParse(file, out var fv) && fv.Revision > 0
            ? string.Format(Strings.About_VersionBuild, version, fv.Revision)
            : string.Format(Strings.About_Version, version);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.StyleWindow(Handle);
    }

    // The constructor measures with the system DPI; the window may open on a monitor with another scaling.
    // Child handles exist by now (so the button measures itself right), and base.OnLoad centers the final size.
    protected override void OnLoad(EventArgs e)
    {
        if (_layoutDpi != DeviceDpi) Relayout();
        base.OnLoad(e);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (_layoutDpi != DeviceDpi) Relayout();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _close.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        int x = this.S(32), y = this.S(28);

        // Icon 72px + name and version.
        int icon = this.S(72);
        g.DrawImage(AppIcon.Cached(icon), x, y);
        int tx = x + icon + this.S(18);
        Ui.Text(g, "qLingo", _titleFont!, _p.Text, new Rectangle(tx, y + this.S(4), ClientSize.Width - tx, this.S(32)), TextFormatFlags.SingleLine);
        Ui.Text(g, _versionText, _smallFont!, _p.TextMuted,
            new Rectangle(tx, y + this.S(38), ClientSize.Width - tx, this.S(20)), TextFormatFlags.SingleLine);

        // Description; the link and the copyright under it are controls. All three are placed by Relayout.
        Ui.Text(g, _description, _bodyFont!, _p.TextSecondary, _descriptionRect, TextFormatFlags.WordBreak);

        // Footer.
        using var back = new SolidBrush(_p.Window);
        g.FillRectangle(back, 0, _footerY, ClientSize.Width, ClientSize.Height - _footerY);
        using var line = new Pen(_p.Border);
        g.DrawLine(line, 0, _footerY, ClientSize.Width, _footerY);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Theme.Changed -= ApplyTheme;
            _titleFont?.Dispose();
            _bodyFont?.Dispose();
            _smallFont?.Dispose();
        }
        base.Dispose(disposing);
    }
}
