# qLingo

A small Windows tray app that quickly translates selected or freshly typed text in any program — to Belarusian
by default — and fixes text typed in the wrong keyboard layout.

## Usage

| Action | Result |
|---|---|
| Type text → **Alt+Pause** | The text you have just typed is replaced with its translation |
| Select text → **Ctrl+Pause** | A popup with the translation appears next to the cursor |
| Select text → **Ctrl+Shift+Pause** | The selected text is replaced with its translation right away |
| Type a word → **Pause** | The last word you have typed is retyped in the next keyboard layout (`lpzreq` → `дзякуй`) |
| Type text → **Ctrl+Alt+Pause** | Everything you have just typed is retyped in the next keyboard layout |
| Select text → **Shift+Pause** | The selected text is converted to the next keyboard layout |
| In the popup: **Enter** / "Copy" | Copy the translation to the clipboard |
| In the popup: **Ctrl+Enter** / "Replace text" | Paste the translation over the selected text |
| In the popup: **Esc** or click outside | Close (unless the popup is pinned with the pin button) |
| Left-click the tray icon | Translate the text on the clipboard |

The popup shows the original and the translation, with the detected and target languages in its header.

Text in other languages is translated to the **main language**. Text already in the main language is left as is
by default ("Do nothing"); in the settings it can go to the **second language** instead. The clipboard contents
are restored after translating.

### Typed text and keyboard layouts

Like Punto Switcher / dotSwitcher, the app remembers what you have just typed (`TypingTracker.cs`, low-level
keyboard and mouse hooks). The text is kept only in memory and is forgotten as soon as the caret may have moved:
a mouse click, an arrow key, Enter, a shortcut, another window. Nothing is remembered while the app is paused.

- **Pause** deletes the last typed word (with the spaces typed after it) and types what the same keys give in
  the next installed layout, then switches the window to that layout. With more than two layouts, pressing
  again goes on to the following one and finally back. With nothing typed it just switches the layout.
- **Ctrl+Alt+Pause** does the same for everything typed since the caret last moved (the whole sentence).
- **Shift+Pause** does the same for the selected text; the source layout is the installed one that can type the
  most letters of the text. The converted text stays selected, so another press continues the cycle.
- **Alt+Pause** translates everything typed since the caret last moved and types the translation in its place.
  If you keep typing or change the window while the translation is on its way, nothing is replaced and the
  translation is put on the clipboard instead.

Pause and F1–F24 can be hotkeys on their own; other keys need Ctrl, Alt, Shift or Win.

The tray icon shows the main language code (BE, EN, …; ŁA for Łacinka); while paused it shows the grey app icon.

## Tray menu

- the status ("On · EN ⇄ BE" or "Paused");
- translate the clipboard text;
- **Swap languages** — the main and the second language trade places;
- **Pause / Resume** — turns the hotkeys off and on;
- app language, theme (system, light, dark), start with Windows;
- settings, about, exit.

## Settings

Tray icon menu → "Settings…". If the app is already running, launching `qLingo.exe` again also
opens the settings window. There you can:

- record key combinations: click the box and press the combination (the × button or Backspace clears it);
- choose the main and the second language, and what to do when the text is already in the main one.

The theme and "Start with Windows" are in the tray menu.

If a combination is taken by another program, the window says so right away and doesn't save the settings.
Settings are stored in `%APPDATA%\qLingo\settings.json`.

## Design

The UI follows the qLingo design canvas (light and dark themes). Colors live in `Theme.cs`, shared
controls and line icons in `Ui.cs`, the tray menu look in `TrayMenu.cs`. A Debug build can open a window
directly for screenshots: `qLingo.exe --preview popup|menu|about`.

## UI languages

The app language is chosen in the tray icon menu → "App language": Belarusian, Biełaruskaja łacinka, English or
"System default" (English if the system language isn't supported). It switches immediately, without a restart.

All UI texts live in resources:

- `Resources/Strings.resx` — English (neutral language);
- `Resources/Strings.be.resx` — Belarusian;
- `Resources/Strings.be-Latn.resx` — Biełaruskaja łacinka, generated from `Strings.be.resx` with
  `BelarusianLatin.Transliterate`. MSBuild doesn't recognize `be-Latn` from the file name, so its culture
  and resource name are set explicitly in the `.csproj`.

After changing the Belarusian texts, regenerate the Łacinka ones (from the repository root):

```bash
dotnet run --project tools/GenerateLatinResources
```

The `QLingo.Resources.Strings` class is generated from them at build time (e.g. `Strings.Menu_Exit`).

To add a new language (e.g. Polish):

1. Copy `Strings.be.resx` to `Strings.pl.resx` and translate the values.
2. Add `pl` to `SatelliteResourceLanguages` in `qLingo.csproj` (separated by `;`).
3. Add `("pl", "Polski")` to `Localization.UiLanguages`.

## Translation

**Belarusian Łacinka** (Biełaruskaja łacinka) is available as a target language. The services don't support it,
so the text is translated to Belarusian Cyrillic and then transliterated locally (`BelarusianLatin.cs`).
If the selected text is already Belarusian, it is handled like any text already in the main language: left as is,
or translated to the second language if that's turned on.

Free keyless services are used, tried in order: Google (the Chrome extension endpoint) →
Google `translate_a/single` → MyMemory (up to 500 bytes of text, about 250 Cyrillic characters). The selected text is sent to these services.

## Icon

The icon (variant C "Exchange": "A" ⇄ "Ў" on a dark square) is drawn in code by `AppIcon.cs`, used for the
tray and the windows. The exe icon `Resources/AppIcon.ico` is generated from the same drawing; after changing
`AppIcon.cs`, regenerate it (optionally pass a folder to also get PNG previews of every size):

```bash
dotnet run --project tools/GenerateAppIcon
```

## Building

Requires the .NET 10 SDK.

```bash
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

Output: `publish\qLingo.exe`. It is framework-dependent: running it needs the .NET 10 Desktop Runtime (x64).

## Releases

`.github/workflows/release.yml` publishes a GitHub release with `qLingo.exe` when `<Version>` in
`qLingo.csproj` reaches `main` with a value that has no `v<Version>` tag yet. It can also be started
by hand: Actions → Release → Run workflow (on `main`).

The release description is the `## <Version>` section of [CHANGELOG.md](CHANGELOG.md), so write that section in
the same change that bumps the version. Without it the release falls back to GitHub's list of pull requests.

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by
[SignPath Foundation](https://signpath.org).

Signing is being set up: the releases published so far are not signed yet.

- Committers and reviewers: [Paul Harbuzoŭ](https://github.com/paul1k)
- Approvers: [Paul Harbuzoŭ](https://github.com/paul1k)

Release binaries are built from this repository by `.github/workflows/release.yml` on GitHub-hosted runners;
nothing is built or signed by hand.

Privacy: this program will not transfer any information to other networked systems unless specifically
requested by the user or the person installing or operating it. The text you ask it to translate is sent to
the translation services listed under [Translation](#translation); see the
[privacy policy](https://paul1k.github.io/qlingo/privacy.html).

## License

[MIT](LICENSE).
