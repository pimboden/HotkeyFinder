# PI Hotkey Finder

A small tray app that lets you search `Laptop hotkeys.md` and edit it.
It is a free hobby project with no warranty and no support.

## Search

- Left-click the tray icon, or press **Ctrl+Alt+K** anywhere.
- Type keys (`ctrl+shift+c`, `win e`, `prtsc`) or words (`clipboard`).
- Or click the key buttons under the search box: **Win**, then **Ctrl** gives `Win+Ctrl`. Then type the last key, e.g. `v`. There are also buttons for Alt, Shift, `+`, PrtSc, Space, Enter, Esc, Tab and Del. **F1–12 ▾** opens a list of the function keys. A second key replaces the first one (Win+F5 → Win+F6), and modifiers always go before the key.
- Or click **Record keys** (Ctrl+R) and press the combination. Win-key combinations are captured too, so Windows does not act on them.
- ↑/↓ to move through the results, **Enter** copies the keys, **Esc** clears the search and then closes the window.
- If a combination isn't in the list, click **Add …** to put it in the editor.

## Edit

Use **Edit hotkeys…** (tray menu, the popup, or Ctrl+E) to open the editor. In it you can:

- add, rename, delete and reorder categories (each category is a `##` section);
- add, delete, reorder and move shortcuts (**Record keys** works here too);
- save with Ctrl+S.

When you add keys that are already used, the editor tells you where.
Saving rewrites only the tables. The title, the intro and the text-only sections such as "Unidentified" are kept as they are.
The previous version of the file is saved as `*.md.bak`.
If another program changes the file, the app reloads it.

## Scan PC for taken hotkeys

**Scan PC for taken hotkeys…** in the tray menu tests every combination of Win/Ctrl/Alt/Shift with a key.
The scan takes about a second.
It lists the combinations that are taken on this PC, by Windows or by some program.
Windows does not say which program owns a hotkey.
Tick the ones you want and add them to the "Unidentified" section. Once you know what one does, move it into a category in the editor.
Shortcuts that a program catches with a keyboard hook, or that only work inside one app, cannot be found this way.

## Settings

`%APPDATA%\PiHotkeyFinder\settings.json` (settings from the old `HotkeyFinder` folder are read once):

```json
{ "MarkdownPath": "C:\\_Projects\\Hotkeys\\Laptop hotkeys.md", "Hotkey": "Ctrl+Alt+K" }
```

The tray menu also has **Choose hotkeys file…**, **Start with Windows**, **Check for updates…** and **About PI Hotkey Finder…**.

## Updates

About 10 seconds after it starts, the app looks for a newer GitHub release of `pimboden/HotkeyFinder`.
If there is one, it shows a notification. Click the notification to install the update.
If you decline an update, it is not offered again automatically. **Check for updates…** in the tray menu always checks.
The update replaces `PiHotkeyFinder.exe` and restarts the app.

## Easter eggs

The About box hides one of several easter eggs each time it opens. A few search words hide something too.

## Build

```powershell
dotnet build -c Release
```

To build the single exe (it needs the .NET 11 Desktop Runtime), run this:

```powershell
dotnet publish PiHotkeyFinder.csproj -c Release -o publish
```

## Release

Push a tag like `v1.0.0`. The GitHub workflow then builds `PiHotkeyFinder.exe` with that version and attaches it to a GitHub release. The in-app update check looks for that release.
