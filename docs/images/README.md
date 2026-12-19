# Screenshots

The README's pictures of Gumption. They are taken on the starter with its made-up sample
products, so they show nobody's data, and taken again when a screen they show changes.

| File | What | Window |
|---|---|---|
| `station.png` | the station screen, with Trail Mix picked | 1280 x 800 |
| `design.png` | the Design screen, on the 4 x 6 design with its name element selected | 1440 x 900 |

Both were taken on 2026-12-18, at 100% display scaling, like this:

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
4. **Size the window and pick what to show**, with `tools/ui/drive.ps1`:
   `select:100002 Trail Mix` on the station screen, and an element in the Design screen's
   list. Then capture it with `tools/ui/shot.ps1 -NoResize`.

A step that selects something brings Gumption's window to the front, where it takes the
keyboard from whatever else someone is typing in. On a computer in use, minimize it as
soon as the step is done, then show it again with `ShowWindow` and `SW_SHOWNOACTIVATE`,
which does not take the keyboard back. `shot.ps1` captures a window that is behind others.
