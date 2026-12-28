# UI checks

These scripts drive Gumption's screens through UI Automation, read what the screens show,
and capture them at given sizes. A new or changed screen is checked with them before it
is called done (D9 in [`docs/decisions.md`](../../docs/decisions.md)).

They work on a Gumption that is already running, and need a signed-in Windows desktop and
PowerShell 7; `desktop.ps1` runs a whole check on a desktop of its own, out of the way
of whoever is using the computer. They are not part of `dotnet test`. What the station
decides is tested headless in `tests/Gumption.Station.Tests`; how its screens look is
checked here.

| Script | What it does |
|---|---|
| `desktop.ps1 -Script <ps1> [-Arguments <arg>,...] [-TimeoutSeconds <s>]` | Runs a check script on a desktop of its own, never shown, and prints what it said when it ends: see below. |
| `drive.ps1 -ProcessId <id> -Steps <step>,...` | Acts on controls by the names they show. Steps: `invoke:<name>`, `select:<list item>`, `toggle:<name>`, `open:<name>` (what opens and closes, such as a reason in the Checks), `tab:<name>`, `set:<name>=<value>`, `put:<name>=<value>`, `scroll:<name>`, `text:<part of a text>`, `wait:<ms>`, `windows`. A name ending in `*` is any that starts so, for a card or row named by all it shows, such as `scroll:Example 1*`. `scroll:` scrolls the page or list holding the element until its top is at the top of what the page shows, without focusing anything; a page that shows all of itself is left as it is. `set:` focuses the field first, so one that takes its value when it loses focus takes it at the next step; focusing brings Gumption's window to the front, and keys typed on the desktop meanwhile go to it. `put:` does not focus, for a field that takes a change as it is typed. Of elements sharing a name, such as a field and the label it is named by, a step acts on the one that can do it. A step that cannot be done stops the script, and `text:` fails when no text shown has its words. `-Window <title>` picks a window, such as a dialog. |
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

   A program just started can come to the front, and a dialog opened in it does and
   stays there, taking what you type: for anything but a quick look, run the check on a
   desktop of its own (below).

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

   What is below the fold is measured where it lies, past the window's edge; to see how
   it sits on screen, bring it up first with `drive.ps1`'s `scroll:` step, at each size,
   since each size scrolls differently.

4. **Read `findings.csv` and look at the pictures.** The audit measures where targets
   are. It cannot tell whether a screen reads well.

## In a contrast theme

Start Gumption with `--contrast <theme file>` to see a screen in a Windows contrast theme's
colors (D56), without turning the theme on for the whole computer. Windows 11's four are in
`C:\Windows\Resources\Ease of Access Themes`: `hcblack` (Aquatic), `hcwhite` (Desert), `hc1`
(Dusk) and `hc2` (Night sky). Windows' own buttons, on the Design screen, and its scroll bars
keep some of their usual look this way; with the theme on, WPF draws them in its colors.

## With larger text

Start Gumption with `--textSize <percent>`, 100 to 225, to see a screen as Windows' text size
setting would have it (D57), without setting it for the whole computer. The hardest case is
225 at 800x600. Look for words that are cut, for a line of one word after another, and for keys
too short for their numbers.

## Checking a dialog, on a desktop of its own

A modal window, such as Stations, Settings, Sharing between stations or the guided setup,
takes the foreground when it opens and keeps it while it is open: on 2026-12-24 one held
it against every way of handing it back that was tried, and only closing it gave the
keyboard back. Whatever its user types meanwhile goes into the dialog. So check a dialog
with `desktop.ps1`, which runs a script on a second desktop of the same window station,
one that is never switched to. Windows gives keys only to the desktop on the screen, so
nothing there can take them; UI Automation, the audit and Axe.Windows work there as on the
desktop in use.

Write the check as a script that starts Gumption, drives and audits it, and stops it:

```powershell
# check-rules.ps1
param([string] $Site, [string] $Out)
$app = Start-Process src\Gumption.Station\bin\Debug\net10.0-windows\Gumption.exe -PassThru `
    -ArgumentList '--design', '--config', "`"$Site\gumption.jsonc`"", '--settings', "`"$Site\settings.json`""
try {
    Start-Sleep -Seconds 6
    tools\ui\drive.ps1 -ProcessId $app.Id -Steps 'invoke:Stations...', 'wait:2500'
    tools\ui\drive.ps1 -ProcessId $app.Id -Window Stations -Steps 'select:Rules*', 'scroll:Example 1*'
    tools\ui\audit.ps1 -ProcessId $app.Id -Window Stations -View rules -Screens 800x600 -OutDir $Out
}
finally { Stop-Process -Id $app.Id -Force }
```

```powershell
tools\ui\desktop.ps1 -Script check-rules.ps1 -Arguments '-Site', "$env:TEMP\ui-site", '-Out', 'out\ui'
```

It runs from the folder it is started in. Each argument arrives whole, spaces and all.
What the script prints, its errors included, is printed when it ends, and the exit code is
the script's, or 1 when it runs past `-TimeoutSeconds` (600 by default) and is stopped.
Anything the script started that still has a window there is then stopped, and said so:
nobody could see it to close it.

**Pictures taken there are empty**: each window has its frame and title, and nothing
inside it. The audit's measurements, the texts and the Axe.Windows scan are as on the
desktop in use; to look at a dialog, open it on your own desktop when you are not typing.

## What the audit reports

| Finding | Meaning |
|---|---|
| `small` | A target under 48 px. Also reported for what a finger does not use: scroll bars (`#PART_LineUpButton`, `#PageDown` and the like), the parts of a larger target, and the elements drawn on the Design screen's label, which are the label's size. Also the rows of a list that is only read, such as the guided setup's "The list as read": UI Automation calls an `ItemsControl`'s items data items, though nothing taps them. |
| `cut-off` | A target past the screen's edge, not inside something that scrolls. |
| `hidden-unscrollable` | A target off screen with nothing to scroll it into view. |
| `overlap` | Two targets partly over each other, as far as each is shown: a target in a page or list that scrolls is measured on the part that page or list shows, and one scrolled out of its view is left out. WPF does not mark what is scrolled away as off screen, so until 2026-12-24 a page scrolled down reported its content under the window's header. Also reported, and not a problem: whatever lies under a panel that slides over it, such as the label under the Design screen's Properties panel. The screenshot tells which. |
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

On 2026-12-27 the Design screen's Checks had two more while its list by reason was made:

| Rule | What it found, and the fix |
|---|---|
| `NameNotNull` | The button that opens a reason: an `Expander`'s name does not reach the button in its template, which now takes it. |
| `BoundingRectangleNotNull` | The empty Validation list, again of no size: now collapsed while it is empty. |

What a rule cannot check is listed under Limits.

## Limits

- **Axe.Windows checks what a program can.** That each control has a name, a size and a
  place: not that a name makes sense read aloud, nor the order the Tab key moves in, nor
  what Narrator or NVDA make of a screen. Those need a screen reader, and best a person who
  uses one: Narrator read a message three times over that these rules had passed (D59).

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
