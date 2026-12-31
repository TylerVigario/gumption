# Screenshots

The README's pictures of Gumption. They are taken on the starter with its made-up sample
products, so they show nobody's data, and taken again when a screen they show changes.

| File | What | Window |
|---|---|---|
| `station.png` | the station screen, with Trail Mix picked | 1280 x 800 |
| `design.png` | the Design screen, on the 4 x 6 product label with its net weight line selected | 1440 x 900 |

`design.png` was taken on 2026-12-28 and `station.png` on 2026-12-30, at 100% display
scaling, like this, but for the windows' frames, which are from 2026-12-27:

1. **Copy `config/` to a scratch folder**, and answer its setup in its station's file:
   `products.path` is `sample/products.csv`, `values.packedBy` a made-up packer line, and
   `printer` a network printer at no real address:
   `{ "output": "tcp", "language": "sbpl", "host": "192.0.2.10", "dpi": 203 }`.
   192.0.2.0/24 is reserved for documentation (RFC 5737), so nothing prints. Pictures as the
   printer would do too, but the station's header then names the folder they are written
   to, on the computer that took the screenshot.
2. **Give the scratch folder a drive letter of its own**, `subst L: <folder>`, and remove
   it after with `subst L: /d`. The Design screen names the folder its designs are saved
   in, so this way it says `L:\designs`.
3. **Start Gumption on it**, with a settings file of its own, so this computer's site and
   settings stay as they are: `Gumption.exe --config L:\gumption.jsonc --settings
   L:\settings.json`, with `--design` for the Design screen.
4. **Size the window and pick what to show**: `tools/ui/shot.ps1 -Width <w> -Height <h>`
   sizes it without bringing it to the front, and `tools/ui/drive.ps1` picks
   `select:100002 Trail Mix` on the station screen, and an element in the Design screen's
   list. Then capture it with `tools/ui/shot.ps1 -NoResize`.

On a computer someone is using, keep Gumption from taking the keyboard from whatever they
are typing in. `shot.ps1` captures a window that is behind others, so it never needs to be
in front:

- **Starting.** When the computer has had no input for a while, Windows brings a program
  that has just started to the front. Start Gumption with `CreateProcess` and a
  `STARTUPINFO` whose `wShowWindow` is `SW_SHOWNOACTIVATE`: Windows uses that for a
  program's first window, which then opens behind the one in front.
- **Selecting.** A step that selects something brings Gumption to the front. Minimize it
  as soon as the step is done, which activates the window under it. If Gumption is still
  in front, give the foreground back to the window that had it before, with
  `AttachThreadInput` and `SetForegroundWindow`. Then show Gumption again with
  `ShowWindow` and `SW_SHOWNOACTIVATE`, which does not take the keyboard back.
