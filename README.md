# Hotkey Finder

A small tray app that lets you search `Laptop hotkeys.md` and edit it.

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

## Settings

`%APPDATA%\HotkeyFinder\settings.json`:

```json
{ "MarkdownPath": "C:\\_Projects\\Hotkeys\\Laptop hotkeys.md", "Hotkey": "Ctrl+Alt+K" }
```

The tray menu also has **Choose hotkeys file…** and **Start with Windows**.

## Build

```powershell
dotnet build -c Release
```

To build a standalone exe, run this:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```
