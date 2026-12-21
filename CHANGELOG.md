# Changelog

## [0.4.2](https://github.com/TylerVigario/gumption/compare/v0.4.1...v0.4.2) (2026-12-21)

### Bug Fixes

- A number in an item's name that cannot be read holds that product, not the whole list ([#80](https://github.com/TylerVigario/gumption/pull/80))
- A setting turned off with null stays off in the station a computer runs as ([#81](https://github.com/TylerVigario/gumption/pull/81))
- A shared site's copy is held by its age whatever the last check found, and what a station reads from one is bounded ([#82](https://github.com/TylerVigario/gumption/pull/82))
- The test pattern prints on any stock, with what fits there ([#83](https://github.com/TylerVigario/gumption/pull/83))
- Save never loses a design or a stock to another's name ([#84](https://github.com/TylerVigario/gumption/pull/84))

## [0.4.1](https://github.com/TylerVigario/gumption/compare/v0.4.0...v0.4.1) (2026-12-20)

### Bug Fixes

- A net weight is stated in two decimal places at most, and fractions to thirty-seconds ([#70](https://github.com/TylerVigario/gumption/pull/70))
- The starter's 4 x 6 label holds its net quantity at the size its panel needs, in its bottom 30% ([#75](https://github.com/TylerVigario/gumption/pull/75))
- A printer language is named SBPL, not Sbpl, and the Design screen's window is called so ([#76](https://github.com/TylerVigario/gumption/pull/76))
- A net quantity statement that wraps keeps each amount with its unit ([#77](https://github.com/TylerVigario/gumption/pull/77))
- The UI audit resizes a window without taking the keyboard ([#79](https://github.com/TylerVigario/gumption/pull/79))

## [0.4.0](https://github.com/TylerVigario/gumption/compare/v0.3.0...v0.4.0) (2026-12-18)

### Features

- Gumption ships its own fonts, and a face is known by what it says it is ([#56](https://github.com/TylerVigario/gumption/pull/56))
- Stations sets which design each kind of product gets ([#59](https://github.com/TylerVigario/gumption/pull/59))
- A station's rules work values out of its list, and a value they cannot read holds its product ([#61](https://github.com/TylerVigario/gumption/pull/61))
- Stations shows a station in five sections, each saying its problems ([#62](https://github.com/TylerVigario/gumption/pull/62))
- The weight rule reads a weight run into the word before it ([#65](https://github.com/TylerVigario/gumption/pull/65))
- A net quantity may be a count, alone only where the labeler says it is enough ([#67](https://github.com/TylerVigario/gumption/pull/67))

### Bug Fixes

- The log names each configuration error, S3 names a wrong clock, and a station with no list is not read ([#57](https://github.com/TylerVigario/gumption/pull/57))
- Regulated text is fitted so its o is 1/16 in in the dots sent, not only in its outline ([#58](https://github.com/TylerVigario/gumption/pull/58))
- A site's patterns run in linear time, so none can hold a station ([#60](https://github.com/TylerVigario/gumption/pull/60))
- A screen without a taskbar button minimizes with the window under it ([#63](https://github.com/TylerVigario/gumption/pull/63))
- Labels name what they are, without "its" ([#66](https://github.com/TylerVigario/gumption/pull/66))
- Drop-downs are drawn for touch like the rest, and a filter's Remove sits beside it ([#68](https://github.com/TylerVigario/gumption/pull/68))

### Build & Packaging

- **deps:** Bump dotnet-sdk from 10.0.404 to 10.0.405 ([#47](https://github.com/TylerVigario/gumption/pull/47))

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
