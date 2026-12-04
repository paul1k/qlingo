using System.Runtime.InteropServices;
using QLingo.Resources;

namespace QLingo;

/// <summary>Copies the selected text and pastes the translation while preserving clipboard contents.</summary>
static class ClipboardHelper
{
    static readonly int[] Modifiers = { Native.VK_SHIFT, Native.VK_CONTROL, Native.VK_MENU, Native.VK_LWIN, Native.VK_RWIN };

    /// <summary>Waits until the user releases Ctrl/Alt/Shift/Win, otherwise Ctrl+C would become Ctrl+Alt+C.</summary>
    public static async Task WaitForModifiersReleasedAsync()
    {
        for (int i = 0; i < 40; i++)
        {
            if (!Modifiers.Any(Native.IsKeyDown)) return;
            await Task.Delay(20);
        }
        Native.SendKeyUps(Modifiers.Where(Native.IsKeyDown));
        await Task.Delay(30);
    }

    public static async Task<string?> CopySelectionAsync()
    {
        await WaitForModifiersReleasedAsync();

        var backup = Backup();
        uint seq = Native.GetClipboardSequenceNumber();
        Native.SendCtrlChord(Keys.C);

        string? text = null;
        bool changed = false;
        for (int i = 0; i < 30; i++)
        {
            await Task.Delay(25);
            if (Native.GetClipboardSequenceNumber() != seq)
            {
                changed = true;
                await Task.Delay(40); // let the source app finish writing all formats
                text = await RetryAsync(() => Clipboard.ContainsText() ? Clipboard.GetText() : null);
                break;
            }
        }

        if (changed)
            Restore(backup);

        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>
    /// Pastes <paramref name="text"/> into <paramref name="targetWindow"/> over its selection.
    /// Throws instead of sending Ctrl+V whenever the paste could land in the wrong place or
    /// paste the old clipboard contents.
    /// </summary>
    public static async Task PasteAsync(IntPtr targetWindow, string text)
    {
        if (targetWindow == IntPtr.Zero || !Native.IsWindow(targetWindow))
            throw new InvalidOperationException(Strings.Paste_TargetClosed);

        var backup = Backup();
        uint seq = Native.GetClipboardSequenceNumber();
        bool written = await RetryAsync(() => { Clipboard.SetDataObject(CreateHiddenText(text), true, 5, 50); return true; });
        if (!written || Native.GetClipboardSequenceNumber() == seq)
            throw new InvalidOperationException(Strings.Paste_ClipboardWriteFailed);

        Native.SetForegroundWindow(targetWindow);
        await Task.Delay(80);
        await WaitForModifiersReleasedAsync();

        if (Native.GetForegroundWindow() != targetWindow)
        {
            // Leave the translation on the clipboard so the user can paste it by hand.
            throw new InvalidOperationException(Strings.Paste_RefocusFailed);
        }

        Native.SendCtrlChord(Keys.V);
        await Task.Delay(500);
        Restore(backup);
    }

    public static void SetText(string text)
    {
        try { Clipboard.SetText(text); } catch (ExternalException) { }
    }

    /// <summary>Text that is excluded from Windows clipboard history (Win+V).</summary>
    static DataObject CreateHiddenText(string text)
    {
        var data = new DataObject();
        data.SetText(text, TextDataFormat.UnicodeText);
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[] { 0 }));
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
        return data;
    }

    sealed record ClipboardBackup(DataObject? Data, string? Text);

    static ClipboardBackup Backup()
    {
        try
        {
            var src = Clipboard.GetDataObject();
            if (src is null) return new ClipboardBackup(null, null);

            var copy = new DataObject();
            foreach (var format in src.GetFormats(false))
            {
                try
                {
                    var value = src.GetData(format, false);
                    if (value is not null) copy.SetData(format, false, value);
                }
                catch
                {
                    // Some formats can't be read; skip them.
                }
            }

            string? text = src.GetDataPresent(DataFormats.UnicodeText) ? src.GetData(DataFormats.UnicodeText) as string : null;
            return new ClipboardBackup(copy.GetFormats().Length > 0 ? copy : null, text);
        }
        catch
        {
            return new ClipboardBackup(null, null);
        }
    }

    static void Restore(ClipboardBackup backup)
    {
        try
        {
            if (backup.Data is not null)
                Clipboard.SetDataObject(backup.Data, true, 5, 50);
            else
                Clipboard.Clear();
            return;
        }
        catch
        {
            // Complex formats failed; restore at least the text.
        }

        try
        {
            if (backup.Text is not null) Clipboard.SetText(backup.Text);
        }
        catch
        {
        }
    }

    static async Task<T?> RetryAsync<T>(Func<T?> action)
    {
        for (int i = 0; ; i++)
        {
            try { return action(); }
            catch (ExternalException) when (i < 5) { await Task.Delay(30); }
            catch (ExternalException) { return default; }
        }
    }
}
