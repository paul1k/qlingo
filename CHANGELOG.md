# Changelog

What changed in each version of qLingo, written for the people who use it. The release workflow copies
the section of the version being released into the GitHub release description, so add a `## <Version>` section
here in the same change that bumps `<Version>` in `qLingo.csproj`.

## 1.0.0

The first version: a small Windows tray app that translates text in any program.

- Translate the selected text in a popup (**Ctrl+Pause**) or replace it with its translation (**Ctrl+Shift+Pause**).
- The app remembers what you have just typed (in memory only, and only until the caret may have moved) and can work with it without selecting anything:
  - **Pause** retypes the last typed word in the next keyboard layout; the spaces typed after a word belong to it, so a word can still be fixed after the space;
  - **Ctrl+Alt+Pause** retypes everything typed since the caret last moved (the whole sentence) in the next keyboard layout;
  - **Alt+Pause** replaces the typed text with its translation.
- **Shift+Pause** converts the selected text to the next keyboard layout and keeps it selected.
- Every hotkey can be changed in the settings; Pause and F1–F24 can be hotkeys on their own, without Ctrl, Alt, Shift or Win.
- The About window shows the version and the build number, and links to the [qLingo site](https://paul1k.github.io/qlingo) and to the author's GitHub profile.
- qLingo has a site with the download link, the default hotkeys, a privacy policy and terms of service, in English and Belarusian.
