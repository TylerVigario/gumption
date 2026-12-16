# Changelog

## [0.3.0](https://github.com/TylerVigario/gumption/compare/v0.2.0...v0.3.0) (2026-12-16)

### Features

- A running station looks for updates again, and its status bar says when one waits ([#28](https://github.com/TylerVigario/gumption/pull/28))
- A station is a file of its own, stations/<id>.json, and the starter's moves there ([#32](https://github.com/TylerVigario/gumption/pull/32))
- The Design screen's Station tab names a station and sets its list, columns and values ([#33](https://github.com/TylerVigario/gumption/pull/33))
- The station screen's menu holds Shared setup, Settings, Design, Reload, About and Close Gumption ([#36](https://github.com/TylerVigario/gumption/pull/36))
- A station not ready to print opens into a guided setup, one step a page ([#37](https://github.com/TylerVigario/gumption/pull/37))
- The starter asks for its products and packer line, and its setup offers the made-up sample ([#38](https://github.com/TylerVigario/gumption/pull/38))
- About offers Gumption's updates, Settings holds only this computer's settings, and Shared setup becomes Sharing ([#39](https://github.com/TylerVigario/gumption/pull/39))
- Gumption prints to GoDEX printers in their own language, EZPL ([#42](https://github.com/TylerVigario/gumption/pull/42))
- Gumption prints to Datamax and Honeywell printers in their own language, DPL ([#43](https://github.com/TylerVigario/gumption/pull/43))
- A facts table that is not whole does not replace the station's copy ([#44](https://github.com/TylerVigario/gumption/pull/44))
- A station keeps a copy of its item list and reads it again while it runs ([#45](https://github.com/TylerVigario/gumption/pull/45))
- A station reads its item list from a database through ODBC ([#46](https://github.com/TylerVigario/gumption/pull/46))
- The Design screen sets a database list up, and Test reads it ([#48](https://github.com/TylerVigario/gumption/pull/48))
- A station computer keeps its database user's password, encrypted for it ([#49](https://github.com/TylerVigario/gumption/pull/49))
- The guided setup and the Station tab set a station's products in one panel ([#51](https://github.com/TylerVigario/gumption/pull/51))
- The product list panel holds this computer's part too, and Settings none of it ([#52](https://github.com/TylerVigario/gumption/pull/52))
- Stations are edited on a screen of their own, and the Design screen keeps to labels ([#53](https://github.com/TylerVigario/gumption/pull/53))

### Bug Fixes

- A station that leaves its packer line empty is told its labels print without it ([#35](https://github.com/TylerVigario/gumption/pull/35))
- A run from the source tree uses a copy of the starter, so answering its setup never changes what ships ([#40](https://github.com/TylerVigario/gumption/pull/40))
- Drive.ps1 acts on the element that can do a step, and stops at a step it cannot do ([#41](https://github.com/TylerVigario/gumption/pull/41))
- Settings says where a station's products come from, and what a file chosen there replaces ([#50](https://github.com/TylerVigario/gumption/pull/50))

## [0.2.0](https://github.com/TylerVigario/gumption/compare/v0.1.0...v0.2.0) (2026-12-14)

### Features

- Gumption has a mark, a label lifting at its corner ([#15](https://github.com/TylerVigario/gumption/pull/15))

### Bug Fixes

- The station's header keeps where prints go apart from its buttons ([#17](https://github.com/TylerVigario/gumption/pull/17))
- The screens call a site a setup, and Settings' tab for it Sharing ([#18](https://github.com/TylerVigario/gumption/pull/18))
- The Design screen previews this machine's station as it prints ([#19](https://github.com/TylerVigario/gumption/pull/19))
- The Design screen's Designs panel scrolls rather than lose its lists ([#20](https://github.com/TylerVigario/gumption/pull/20))
- The tags on the Design screen's label are drawn for the eye alone ([#21](https://github.com/TylerVigario/gumption/pull/21))
- A wrong font, image, format or branding value is refused, not thrown ([#23](https://github.com/TylerVigario/gumption/pull/23))
- A running station's facts age from their last read, and it reads them again ([#24](https://github.com/TylerVigario/gumption/pull/24))
- A published site leaves out the log, names only real files, and updates need https ([#26](https://github.com/TylerVigario/gumption/pull/26))
- A list is read in its encoding, and a byte it cannot read is never printed ([#25](https://github.com/TylerVigario/gumption/pull/25))
- A net quantity whose minimum is left to the product is listed when it has none ([#27](https://github.com/TylerVigario/gumption/pull/27))

## [0.1.0](https://github.com/TylerVigario/gumption/releases/tag/v0.1.0) (2026-12-12)

Initial release.
