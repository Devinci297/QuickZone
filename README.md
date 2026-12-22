<p align="center"><img src="assets/icon-512.png" width="112" alt="QuickZone icon"></p>

<h1 align="center">QuickZone</h1>

<p align="center">Divide your monitor into zones and drop any window into one of them.<br>
A small, free and open source app for Windows, made for wide screens.</p>

![Dragging a window: all zones are visible and the one under the mouse lights up](docs/drag.jpg)

## Download

1. Get `QuickZone.exe` from the [latest release](https://github.com/Devinci297/QuickZone/releases/latest).
2. Double-click it. There is nothing to install: it needs only what Windows 10 (version 1903 or later) and Windows 11 already have.

Windows may warn about an unknown app, because the file is not signed. Choose "More info" and then "Run anyway".

The zone editor opens. When you close it, QuickZone waits as an icon next to the clock. Windows may hide the icon behind the small arrow there.

## Pin it

QuickZone adds itself to the Start menu the first time it runs. Search for "QuickZone" in Start, right-click it, and choose "Pin to taskbar" or "Pin to Start". The pin opens the zone editor, whether QuickZone is already running or not.

Keep `QuickZone.exe` in a fixed place before you pin it, because a pin on the taskbar does not follow the file to another folder.

## Snap a window

| While dragging a window | What happens |
| --- | --- |
| Start dragging | All zones appear at once |
| Drop in a zone | The window fills that zone |
| Hold Ctrl | The window covers every zone from the first to the current one |
| Hold Shift | The zones disappear and the window stays where you drop it, at the size it had before it was snapped |
| Press E | The zone editor opens. E is a normal letter again as soon as the drag ends |
| Press Esc | The drag is cancelled |

## Change the zones

![The zone editor, with a line between two zones ready to be dragged](docs/editor.jpg)

Press E while dragging a window, click the icon next to the clock, or start QuickZone again from the Start menu or your pin.

- Pick a ready-made layout at the bottom, or split a zone with the buttons in its middle.
- Drag the line between two zones to resize them. It pulls gently to halves, thirds, quarters and fifths.
- Keyboard: Tab selects a zone, C splits it side by side, R splits it top and bottom, Delete removes it, Ctrl+Z undoes, Enter saves, Esc cancels.

Every monitor has its own layout.

## Menu

Right-click the icon to pause snapping, start QuickZone with Windows, remove it from the Start menu, or quit. "Windows' own snapping settings" opens the Windows page where you can turn off its edge snapping, if the two get in each other's way.

## Good to know

- Windows does not let a normal app move a window that runs as administrator. To snap those too, start QuickZone with "Run as administrator".
- A window that cannot be resized goes to the middle of the zone.
- Small floating tool palettes do not trigger the zones.
- Your zones are saved in `%APPDATA%\QuickZone\settings.json`.

## Build it yourself

With the .NET SDK 8 or later:

    dotnet build QuickZone.csproj -c Release -o dist

The checks for the zone maths: open the `tests` folder and run `dotnet run`.

| File | What it does |
| --- | --- |
| `src/DragWatcher.cs` | Notices when a window drag starts and ends |
| `src/DragKey.cs` | The key that opens the editor during a drag |
| `src/SnapController.cs` | Shows the zones and decides where the window goes |
| `src/Overlay.cs` | Draws the zones over the screen |
| `src/WindowPlacer.cs` | Moves and resizes the window |
| `src/EditorForm.cs` | The zone editor |
| `src/ZoneNode.cs`, `src/Layouts.cs` | The zones themselves and the ready-made layouts |
| `src/TrayApp.cs` | The icon next to the clock and its menu |
| `src/StartMenu.cs` | The Start menu shortcut |

## License

[MIT](LICENSE)
