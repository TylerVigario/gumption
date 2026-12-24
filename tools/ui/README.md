# UI checks

These scripts drive Gumption's screens through UI Automation, read what the screens show,
and capture them at given sizes. A new or changed screen is checked with them before it
is called done (D9 in [`docs/decisions.md`](../../docs/decisions.md)).

They work on a Gumption that is already running, and need a signed-in Windows desktop and
PowerShell 7. They are not part of `dotnet test`. What the station decides is tested
headless in `tests/Gumption.Station.Tests`; how its screens look is checked here.

| Script | What it does |
|---|---|
| `drive.ps1 -ProcessId <id> -Steps <step>,...` | Acts on controls by the names they show. Steps: `invoke:<name>`, `select:<list item>`, `toggle:<name>`, `tab:<name>`, `set:<name>=<value>`, `put:<name>=<value>`, `text:<part of a text>`, `wait:<ms>`, `windows`. `set:` focuses the field first, so one that takes its value when it loses focus takes it at the next step; focusing brings Gumption's window to the front, and keys typed on the desktop meanwhile go to it. `put:` does not focus, for a field that takes a change as it is typed. Of elements sharing a name, such as a field and the label it is named by, a step acts on the one that can do it. A step that cannot be done stops the script, and `text:` fails when no text shown has its words. `-Window <title>` picks a window, such as a dialog. |
| `texts.ps1 -ProcessId <id> [-Match <regex>]` | Lists the texts and list items a window shows. |
| `shot.ps1 -ProcessId <id> -Out <png> [-Width <px>] [-Height <px>]` | Resizes the window, without bringing it to the front, and saves it as a PNG. It captures the window alone, so nothing else on the desktop gets in. |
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
   so 800x600 gives D9's floor of 800 x 552. It is restored and resized without being
   activated, so the audit does not take the keyboard from whoever is using the desktop:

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
| `small` | A target under 48 px. Also reported for what a finger does not use: scroll bars (`#PART_LineUpButton`, `#PageDown` and the like), the parts of a larger target, and the elements drawn on the Design screen's label, which are the label's size. Also the rows of a list that is only read, such as the guided setup's "The list as read": UI Automation calls an `ItemsControl`'s items data items, though nothing taps them. |
| `cut-off` | A target past the screen's edge, not inside something that scrolls. |
| `hidden-unscrollable` | A target off screen with nothing to scroll it into view. |
| `overlap` | Two targets partly over each other. Also reported, and not a problem: a row or field half scrolled out of view, whose hidden part its list or panel clips, and whatever lies under a panel that slides over it, such as the label under the Design screen's Properties panel. The screenshot tells which. |
| `window-too-big` | The window would not shrink to the size asked for. |

## Checking accessibility

`tools/Gumption.Accessibility` runs Axe.Windows, Microsoft's accessibility rules and the
automated checks of Accessibility Insights for Windows, against one of a running
Gumption's windows. Get the screen on display with `drive.ps1`, then:

```powershell
dotnet run --project tools\Gumption.Accessibility -- --process $app.Id `
    --window 'Gumption: Design screen' --label 'design, Element tab'
```

`--window` is the start of the window's title: the station's whole title for the station,
such as `Gumption: Label station` (`Gumption:` alone finds the Design screen too, when the
station has it open), `Gumption: Design screen`, `Settings`, `Sharing between stations`,
`About Gumption`, `Set up this station`. A window's scan takes in the windows it opened,
such as the Design screen opened from the station, because UI Automation holds them under
it; scan the one on top. Each finding is printed with its rule, the element
and what holds it, and the exit code is 1 when there is one. `--out <folder>` keeps
Axe.Windows' `.a11ytest` files, which Accessibility Insights for Windows opens to show
each element in its tree. The first, `<label>_1_of_<n>`, is the whole window; the rest
are parts of it again. Axe.Windows sends nothing anywhere: its telemetry is an
interface the program running it fills, and this one does not.

On 2026-12-10 every screen scanned with no findings: the station, with and without its
keyboard; the Design screen on each tab, and with a text, a barcode and a box selected;
each Settings section, About added later that day; Shared setup; and the About window the
Design screen opens. Before that day's fixes, the same views but About had 131
findings between them, many of them one control seen from several views, under two rules:

| Rule | What it found, and the fix |
|---|---|
| `NameNotNull` | A field or list a screen reader would call only "edit" or "list". Each is now labelled by the text beside it with `AutomationProperties.LabeledBy`, or named where nothing is beside it, and a test in `Gumption.Station.Tests` holds every field to it. Also a check box drawn inside "Regulated text" as its box, which took the focus, and rows of keys that were stops for the Tab key. |
| `BoundingRectangleNotNull` | Something of no size reported as on screen: a picture not there yet, such as a site's logo before one is set, and an empty list. Both are now collapsed until there is something to show. |

Those scans were at the size each screen opens at. **Scan at 800 x 552 as well:** what is
drawn to fit the window shrinks with it. On 2026-12-13, at 800 x 552 and 1024 x 720, the
Design screen had four findings that its opening size did not show:

| Rule | What it found, and the fix |
|---|---|
| `BoundingRectangleSizeReasonable` | The tag over each element on the label, its id, a few pixels tall on a label zoomed out to fit. The element's own name already says it to a screen reader, so the tag is now drawn for the eye alone (`DrawnText`). |
| `BoundingRectangleNotNull` | The Designs panel's two lists, with no height left at 800 x 552. Each now keeps two rows, and the panel scrolls (D9). |

What a rule cannot check is listed under Limits.

## Limits

- **Axe.Windows checks what a program can.** That each control has a name, a size and a
  place: not that a name makes sense read aloud, nor the order the Tab key moves in, nor
  what Narrator or NVDA make of a screen. Those need a person with a screen reader.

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
