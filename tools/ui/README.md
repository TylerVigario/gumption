# UI checks

These scripts drive Gumption's screens through UI Automation, read what the screens show,
and capture them at given sizes. A new or changed screen is checked with them before it
is called done (D9 in [`docs/decisions.md`](../../docs/decisions.md)).

They work on a Gumption that is already running, and need a signed-in Windows desktop and
PowerShell 7. They are not part of `dotnet test`. What the station decides is tested
headless in `tests/Gumption.Station.Tests`; how its screens look is checked here.

| Script | What it does |
|---|---|
| `drive.ps1 -ProcessId <id> -Steps <step>,...` | Acts on controls by the names they show. Steps: `invoke:<name>`, `select:<list item>`, `toggle:<name>`, `tab:<name>`, `set:<name>=<value>`, `text:<part of a text>`, `wait:<ms>`, `windows`. `-Window <title>` picks a window, such as a dialog. |
| `texts.ps1 -ProcessId <id> [-Match <regex>]` | Lists the texts and list items a window shows. |
| `shot.ps1 -ProcessId <id> -Out <png> [-Width <px>] [-Height <px>]` | Resizes the window and saves it as a PNG. It captures the window alone, so nothing else on the desktop gets in. |
| `audit.ps1 -ProcessId <id> -Window <title> -View <name> -Screens <WxH>,... -OutDir <folder>` | A touch audit of one window across screen sizes: see below. |
| `sheet.ps1 -Dir <folder> -View <name> -Out <png>` | Puts a view's audit screenshots on one picture, at one scale, each labelled with its screen. |
| `windows.ps1 -ProcessId <id>` | Lists a process's windows, dialogs included, by handle and title. |

## Checking a screen

1. **Start Gumption on a copy of the starter**, with a settings file of its own, so that
   neither this computer's site nor its settings change:

   ```powershell
   Copy-Item -Recurse config $env:TEMP\ui-site
   $app = Start-Process src\Gumption.Station\bin\Debug\net10.0-windows\Gumption.exe -PassThru `
       -ArgumentList '--config', "$env:TEMP\ui-site\gumption.jsonc", '--settings', "$env:TEMP\ui-site\settings.json"
   ```

2. **Get the screen to check on display**, with `drive.ps1`, such as the on-screen
   keyboard or a Settings section.

3. **Audit it at D9's sizes.** The window is set to each screen less a 48 px taskbar,
   so 800x600 gives D9's floor of 800 x 552:

   ```powershell
   tools\ui\audit.ps1 -ProcessId $app.Id -Window Gumption -View station `
       -Screens 800x600,1024x768,768x1024,1920x1080 -OutDir out\ui
   tools\ui\sheet.ps1 -Dir out\ui -View station -Out out\ui\station.png
   ```

4. **Read `findings.csv` and look at the pictures.** The audit measures where targets
   are. It cannot tell whether a screen reads well.

## What the audit reports

| Finding | Meaning |
|---|---|
| `small` | A target under 48 px. Also reported for what a finger does not use: scroll bars (`#PART_LineUpButton`, `#PageDown` and the like), the parts of a larger target (a drop-down's `#PART_EditableTextBox`), and the elements drawn on the Design screen's label, which are the label's size. |
| `cut-off` | A target past the screen's edge, not inside something that scrolls. |
| `hidden-unscrollable` | A target off screen with nothing to scroll it into view. |
| `overlap` | Two targets partly over each other. Also reported, and not a problem: a row or field half scrolled out of view, whose hidden part its list or panel clips, and whatever lies under a panel that slides over it, such as the label under the Design screen's Properties panel. The screenshot tells which. |
| `window-too-big` | The window would not shrink to the size asked for. |

## Limits

- **They see what UI Automation sees.** A control missing from the automation tree is
  neither measured nor reported. The Design screen's Properties panel was missing until
  2026-12-10: a restyled `TabControl` has to name its content presenter
  `PART_SelectedContentHost`, or the open tab's contents are not exposed. If a view's
  count of targets does not change when what it shows does, list it with `texts.ps1`
  before trusting the audit.
- **Sizes are in pixels.** At 100% display scaling a pixel is a DIP, the unit of D9's
  sizes, so run the scripts at 100%. At other scaling, divide by the scale. Nothing here
  changes display settings.
- **Tried in PowerShell 7 only**, not in Windows PowerShell 5.1.
- **No touch.** UI Automation presses controls as a program does. Whether a finger
  drags, pans or brings up the Windows touch keyboard needs a touchscreen.
