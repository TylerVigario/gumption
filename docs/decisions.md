# Decisions

Each entry says what was decided, why, what was ruled out, and what would reopen it,
so that it is not argued again from scratch. Proposals that are not yet decided live
in the design they belong to (for data, [`data-model.md`](data-model.md)), not here.

## D1. United States only, for now

*Decided 2026-11-09 by Tyler Vigario.*

Gumption implements US food labeling rules only: FDA's, under 21 CFR 101. State rules
on packaging and labeling (NIST Handbook 130, as each state adopts it) are part of
"US" and are **not yet implemented**.

The rules are to be held as **versioned, cited data in a rule pack** rather than as
constants in code (proposed in [`data-model.md`](data-model.md#rule-packs)). Another
jurisdiction is then a new pack and its tests, not a rewrite.

- **Why:** no user outside the US yet, and no way here to check another country's
  rules against a printed label. The rule-pack seam costs little now and a great deal
  once US rules are spread through the code.
- **Ruled out:** leaving the US rules as constants, which is how they are today:
  every later jurisdiction would start with finding them all. Also ruled out:
  building the EU or Canada now, with no user and nothing to verify against.
- **Reopen when:** a site outside the US wants to use Gumption. How the EU and Canada
  differ is noted in [`data-model.md`](data-model.md#rule-packs).

## D2. Windows only, for now

*Decided 2026-11-09 by Tyler Vigario. Rescoped the same day by D3: it covers the
programs that measure and print, not the facts server.*

Gumption (its station and Design screens, D6) and its preflight are Windows desktop programs: .NET 10
and WPF, built and opened in Visual Studio.

- **Why:** the legal-size check is verified against WPF's text layout and font
  resolution, because it measures the glyphs as they are laid out. The label stations
  Gumption is built against run Windows.
- **What a port would cost:** more than a new interface. Every legal-size
  measurement would have to be verified again on the new text engine, because the
  floor is measured from the glyphs that engine lays out.
- **Not covered:** Larder (D3), which measures no glyphs and so is not tied to
  Windows. Larder says what a panel says; only a station can say that a label, in its
  face at its printer's resolution, meets the type-size floor.
- **Ruled out for now:** a cross-platform toolkit (Avalonia, or Skia directly), a web
  app, and MAUI for Gumption. Each means that re-verification, with no
  site asking for it.
- **Reopen when:** a site without Windows wants to use Gumption.

## D3. The facts live in their own program, Larder

*Decided 2026-11-09 by Tyler Vigario.*

Nutrition facts, statements and the map from a site's item numbers to products are
kept by **Larder**: a web app on one server, with a database, an API and a web
editor. Gumption prints. It reads items and facts through two adapters, an **item
source** and a **facts source** ([`data-model.md`](data-model.md#sources-and-snapshots)),
and neither program knows the other's insides: Gumption reaches Larder only through
Larder's published API. Larder's own design and decisions are not recorded here.

- **Why**, in Tyler's words: "csv can only get you so far and the more complex it gets
  the more convulted it gets. typically at that point its better served behind a ui";
  "csv doesnt make sense either and it likely should be a db and api". The facts are
  a separate thing from the register: "the nutrion is a seperate database of facts,
  keyed to the register management software". On the shape: "yes I like this", after
  a check of how the industry builds it (a system of record with an API; label stations
  with data connectors and offline printing).
- **Built, not bought:** "i wasnt say buy i was saying build". Its terms are
  Gumption's: AGPL and free ("yes AGPL"), branding as configuration. **Named** Larder
  by Tyler, the old word for the room where food is kept.
- **The FDA rules are split by job, and nothing is shared** (Tyler, after asking "What
  rules need "sharing"?": "yes to splitting it that way"). Larder owns what a
  Nutrition Facts panel says: rounding, daily values, serving size, which nutrients
  appear, which format the package allows, the allergen line and the order of
  ingredients. Gumption owns how a label prints: type sizes, the net quantity's
  heights, placement and wording, and drawing each panel format. The one contract is
  the API's description of a finished panel. Gumption draws it and refuses one it
  cannot draw or whose content is incomplete; it does not compute it again. A site
  without Larder supplies the panel's figures as they print
  ([`data-model.md`](data-model.md#rule-packs)).
- **The Larder adapter is Gumption's:** "The Larder adapter in Gumption would be owner
  by Gumption". It is built here, against Larder's published API.
- **Ruled out:**
  - keeping CSV as the long-term store for facts. A CSV stays a facts source for a site
    that has only a spreadsheet;
  - putting the facts inside Gumption. A label station is the wrong place to keep the
    record, and a website or a report would then have to read a label program;
  - buying a commercial nutrition tool;
  - building Larder in this repository, which development had proposed so that one
    commit could change a shared rule and both programs. Tyler kept them apart;
  - starting the rules library in this repository and moving it out later, which
    development proposed so that work here need not wait. Tyler said no;
  - one rules library, or one set of rule packs, shared by both programs, and with it
    the station computing the panel again to check Larder's. Once the rules are split
    by job, nothing needs sharing.
- **Reopen when:** not wholesale. Larder's own parts are not decided here.

## D4. A label's wording is the design's; the law is Gumption's

*Decided 2026-11-09 by Tyler Vigario.*

Where 21 CFR 101.7 lets the labeler choose how the net quantity reads (the pounds as
"1 LB 12 OZ", "1 3/4 LB" or "1.75 LB"; grams or none; capitals or mixed), the design
says which, in its token: `{netQuantity:upper lb-oz grams}`. Gumption composes the
statement and holds it to the law for the package in hand: ounces-only from 1 lb is
refused; any form 101.7(m)(1) allows passes.

- **Why**, in Tyler's words: "Gumption will be configurable so that it can print either
  way and isnt that a function of template formatting?" A redesign or a new stock
  changes how a label reads, as it changes fonts. And Gumption "should make no
  assumptions about how lbs should be written", since the projects are "not to be
  client/site specific but universal in adoption".
- **No defaults:** a token that does not say what a package needs is refused, naming
  the options; the Design screen starts a new design with a bare `{netQuantity}`, which asks.
- **Ruled out:**
  - a program default for the form, such as "1 LB 12 OZ": it decides for every adopter;
  - a site-level `netQuantity` setting, built and removed the same day: the form
    belongs to the design, and one site can print several designs;
  - a format string per weight range in each design: it leaves the law's ranges (1 lb,
    4 lb) and remainders for each designer to get right.
- **Reopen when:** a design needs a wording the token cannot say, such as "NET WEIGHT"
  spelled out. Add a word to the token rather than a default.

## D5. Printable documents are made with press

*Decided 2026-12-08 by Tyler Vigario.*

Anything Gumption hands someone to print, such as a sheet or a guide, is a press
document: Typst, built by press's tools into a PDF that is stamped with when its content
last changed and audited for fonts, glyphs and ink near the edge. press is vendored at
`third_party/press`, at release 0.10.0, as its README asks: the copy the repository holds
is the version it builds with.

- **Why**, in Tyler's words: a "ground up redo within press was always the goal". press
  is his own kit, AGPL like Gumption, made so every repository's documents start from
  the same decisions about page, type and parts.
- **Ruled out:** a page of HTML printed to PDF by a browser. It has no stamp to tell an
  old copy from the current one, no audit, and its fonts are whatever the machine has.
- **Reopen when:** press stops being kept. Move it only to a release, never to a commit
  between releases.

## D6. One program, at a desk and at the station

*Decided 2026-12-08 by Tyler Vigario.*

Gumption is one program, `Gumption.exe`. At the counter it prints; its Design screen
edits designs and label sizes, behind the same PIN as Settings. At a desk, `--design`
opens the Design screen alone. The screen lays itself out for the space it has: panels
beside the label on a desk monitor, sliding over it on a 1024x768 touchscreen. A test
print sends the label as edited, saved or not, to this machine's printer, so a design is
judged on the real stock before it is saved.

- **Why:** the first store test, the same day. The printer, the stock and the person who
  can judge a label were all at the station, and a design could not be changed there.
  In Tyler's words: "it was eye opening to see we couldnt edit designs at the label
  station. i think they should be one", and "it should still able to be ran from a desk
  just also editable from the printer station as well".
- **Ruled out:**
  - two programs, the station and Gumption Designer, as built on 2026-11-09. The split
    was never put to Tyler; its only written reason was a project-file comment that
    "staff at the counter print, they do not edit designs". The PIN keeps that
    guard without the second program;
  - a design screen only at the station: it loses the desk, where designs are first
    made and where a site with no printer works.
- **What follows:** every screen is checked by touch at the sizes D9 sets, which include
  a desk's. Saving a design changes it for every station that reads the same design
  folder, and the screen names them.
- **Reopen when:** a site needs designs locked at the station beyond what a PIN gives,
  such as a separate design PIN or an audit of who changed what.

## D7. A site's configuration and designs live together, outside the program

*Decided 2026-12-09 by Tyler Vigario.*

A site is one folder: its `gumption.jsonc`, its designs and label sizes, and its product
lists and pictures. On an installed machine, that folder is never Gumption's own folder.

- Gumption ships its starter beside the executable as `starter\`. Nothing edits it
  there.
- The first run that finds no configuration copies the starter to
  `C:\ProgramData\Gumption\` and uses the copy. That folder already holds the machine's
  settings and its offline copies of the facts.
- `--config` can still point anywhere, such as a shared folder for several stations.
- A `config\gumption.jsonc` in the working folder or above it is found before
  ProgramData, so running from a source tree uses the repository's starter.
- The Design screen refuses to save into Gumption's own folder.
- Every Windows account on the computer may change what is in `C:\ProgramData\Gumption\`
  (added 2026-12-10). Gumption grants the Users group modify rights, to the folder and
  everything in it, when it first makes the folder, or on the next run of an account
  allowed to. A run that names both `--config` and `--settings` leaves the folder alone.
  An account that may not grant them logs why, with the `icacls` line that would.

- **Why:** D6 made the station a place where designs are edited. The build shipped the
  starter as `config\` beside the executable, and a machine with nothing else used that
  copy, so the Design screen saved inside the program's own folder. The documented way
  to update is to copy a new folder over the old one, which would replace or delete
  every design made at that station, along with hand edits to `gumption.jsonc`. Tyler
  asked whether designs should "really live in config".
- **Why every account may change it:** in ProgramData, Windows lets every account read a
  file but only the account that made it change it, as this development machine's
  `icacls C:\ProgramData` shows. The first account to run Gumption would own the
  machine's site and settings, and the store's own account, or the next person at a
  desk, could not save them. Found on 2026-12-10 in a review against Windows practice;
  not yet met at a site.
- **Ruled out:**
  - designs in a folder of their own, apart from the configuration. The files name each
    other: a station names its design, and a design names its stock. A configuration
    whose designs are somewhere else can name a design that is not there. A site that
    wants them apart can still set `designFolder` to any path;
  - leaving the starter in place and warning before an update. The loss is silent, and
    nobody reads a warning in a folder they are replacing;
  - renaming the repository's `config/`. It is the starter, and the starter is a site;
    the name would move tests, documents and the source-tree lookup for one word;
  - Windows' default for ProgramData, with a note in the README. It fails as a refused
    save, met by whoever comes second, long after the first run;
  - a folder for each account. A machine's site and settings are the machine's, which
    is this decision's point;
  - `Everyone` rather than `Users`. Users is everyone who signs in to the computer,
    domain accounts included, and nothing else needs to change a station's site.
- **What follows:**
  - An update replaces the program folder whole (D11) and loses nothing.
  - Any account on the computer can change the site's and the settings' files directly,
    as the account that made them always could. The PIN guards the screens, not the
    files.
  - The starter changing in a later version does not change a site already made from
    it.
  - What running against the repository's `config/` writes, such as pictures and the
    print log, is kept out of the shipped starter.
- **Reopen when:** Gumption gets an installer that owns a data folder of its own, or a
  site needs several configurations on one machine without `--config`, or a site wants
  only some of a computer's accounts to change its site.

## D8. A shared site is published whole, and each station prints from its own copy

*Decided 2026-12-09 by Tyler Vigario.*

Several stations can follow one **shared site**. One place holds it:
- a folder (a mapped drive, a `\\server\share` path, or a folder a sync client keeps);
- a web address or CDN, read only;
- WebDAV;
- an S3 bucket;
- an SFTP server;
- an FTP server.

**Publishing** makes a snapshot: a zip of the whole site, with the size and SHA-256 of
every file in it. The snapshot is written under `snapshots/` at the shared location, and
it is never changed after that. A small pointer, `current.json`, names the current
snapshot. Publishing replaces the pointer only if it still names the snapshot the
publisher's copy was made from.

**A station that follows a shared site** checks the pointer between prints, every
`siteCopy.checkMinutes`. When the pointer names a new snapshot, the station:
1. downloads it;
2. checks every hash;
3. loads it as a configuration on this machine;
4. only then prints from it.

A snapshot that fails any of these is refused there, and the station keeps the copy it
had. When the fault is the station's own, such as a file held open or a full disk,
nothing is refused, and the next check tries again. A pointer naming an earlier publish
than the station's copy is not installed either. A cache or a sync client that has not
caught up can serve one. Earlier means the publish the copy replaced, or one published
before it, unless it was made on top of the copy, so a publisher's slow clock cannot
hold back a publish built on the current one.

The station prints from whatever copy its computer has installed, whoever installed it:
its own check, or a Design screen in another Gumption on that computer. Past
`siteCopy.refuseAfterDays` without the copy confirmed, labels are held while the station
runs, not only when it starts. The next check that confirms the copy, or a Reload,
releases them. Copies are kept in the machine's folder, the one before too, so a station prints
when the network does not work. Everything the station writes, such as the print log,
pictures and its facts copies, goes to the machine's folder, never into a copy. The print
log records which snapshot printed each label.

Any station may publish, behind the settings PIN. Its Design screen edits a working copy,
and Save publishes it. If someone else published after that copy was made, the screen
asks: publish mine, or keep theirs.

- **Why:** Tyler, 2026-12-09: "there should be the ability to define a shared folder
  via common methods, smb, ftp, cdn, etc", then "yes a station can publish and [the
  first site] only needs shared folder, but all should be built". Since D7, each machine has its own
  copy of the site, so a design saved at one station changed no other. The Design screen
  still said "Saving changes their labels", which was untrue on a second machine.
- **Ruled out:**
  - **Reading the site live from the share**, with `--config` pointed at it, as D7
    allowed:
    - every station stops when the share does;
    - a station can read a save half-written;
    - one broken save stops them all at once.
  - **Copying the files across one by one**, as a mirror would. A station can catch a
    site mid-copy, with designs from two different saves. A snapshot is used whole or
    not at all.
  - **Letting the last save win.** Two people saving at two stations would lose one's
    work without either knowing.
  - **Plain FTP by default.** The password and the designs would cross the network
    readable. `ftp://` asks for TLS, and plain FTP needs `allowUnencrypted`; the same
    applies to `http://`, `dav://` and an `http://` S3 endpoint.
  - **The AWS SDK, for S3.** It is a large dependency for three requests. Gumption signs
    them itself, and the signing is tested against Amazon's published examples.
  - **Passwords in plain text, or encrypted for the user rather than the machine.** A
    station may run under different Windows accounts. They are stored encrypted for the
    machine, which protects a copied settings file. It does not protect against someone
    already signed in to that computer.
  - **Trusting any server key on first sight.** An SFTP host key, or a certificate
    Windows does not trust, is accepted only when it matches the `trustedKey` set for
    that location. Try it shows the key the server presented, to be checked with whoever
    runs the server.
- **What follows:**
  - A site that has a file server needs nothing more.
  - A site that publishes to a CDN sets a separate `publish` location: the bucket or
    server behind the CDN.
  - FTP cannot check and replace the pointer in one step, so two publishes in the same
    moment could both succeed, the later replacing the earlier. The message after a
    publish there says so. A folder kept by a sync client has the same weakness, since
    each machine writes its own copy and the client settles the difference afterwards.
  - Old snapshots stay at the shared location; Gumption never deletes one. There is no
    screen to go back to one.
  - A missing font refuses an install at the station that lacks it, not at the publisher,
    whose machine may differ. A product list that is not on this machine is a warning,
    not an error, since a shared site names lists that are on other stations.
  - The print log gains a `site` column. A log made before has the column added to its
    header in place.
  - A site that names one of its own files by its full path is not published. Each
    station would look for that path on its own disk instead of in its copy. Name such
    files from the site's folder.
  - Over HTTPS, WebDAV and S3, a transfer is given up after 60 s in which nothing moves,
    however long it takes in all. A whole-transfer limit cannot tell a slow line from a
    dead server: one long enough for a large site leaves a station waiting minutes on a
    server that will never answer.
  - WebDAV folders are made from the site's folder up, only as far as one is missing. A
    server may refuse to make a folder above the user's own, and asking it is needless.
  - Amazon S3 answers AccessDenied, not "no such key", for a file that is not there when
    the keys may not list the bucket, as for `current.json` before the first publish.
    Gumption cannot tell the two apart, so its message names both. The keys need
    `s3:ListBucket` on the bucket as well as `s3:GetObject`, and `s3:PutObject` to
    publish.
- **Reopen when:**
  - a site needs a publish approved before it reaches the stations;
  - stations need to differ by more than their own settings;
  - someone needs to go back to an older snapshot often enough to want a screen for it.

## D9. Every screen fits the display it is on, either way up

*Required 2026-12-09 by Tyler Vigario. The 800 x 552 floor was chosen in building it,
and is his to change.*

Gumption's screens lay themselves out for the window they have. Sizes here are in DIPs,
device-independent pixels, which already count the display's scaling: a 1920x1080
display at 150% is 1280 x 720 DIPs. The smallest size laid out for is **800 x 552**, an
800x600 screen less its taskbar; a 1024x600 panel is the same height. At that size and
above, landscape or portrait, every target is on screen and at least 48 px. Below it a
screen still fits, with the quantity keys under a finger's size.

- **The station screen.** On a landscape screen the products, the label preview and the
  quantity sit side by side. The preview is as wide as the label's shape and the height
  allow, so a large monitor shows a large label. On a portrait screen the products take
  the top, and the preview and the quantity sit beneath them. The quantity keys give up
  height before Print leaves the screen.
- **The Design screen.** Its panels sit beside the label from 1200 wide and slide over it
  below that (D6). The toolbar takes a second row when one is too narrow, and the tools
  over the label wrap beside an open panel.
- **Settings and Shared site** scroll, and their rows of buttons wrap.

- **Why:** Tyler, 2026-12-09: "not every person who runs gumption will have the same
  resolution". The station screen had been built for one size, the store's 1024x768:
  - its window would not be smaller than 1024 x 740. Even at 1024x768 that is taller than
    the 720 a taskbar leaves;
  - on an 800x600 or 1024x600 screen, Print was off the bottom;
  - on a 1920x1080 monitor, the label preview stayed 232 px wide.
- **Ruled out:**
  - **One layout scaled to fit**, the whole window in a view box. On a small screen its
    targets shrink below a finger. On a large one its text grows past reading size. A
    portrait screen gets a landscape layout with bands above and below.
  - **A layout per resolution.** Resolutions are many, and scaling makes one panel
    several sizes.
  - **A floor below 800 x 552 at full size.** Below it, the station screen cannot hold a
    48 px keypad, the search and the preview at once. The setups that land there are
    scaling a person has chosen, not Windows' defaults: 1920x1080 at 200% is 960 x 492,
    and 1366x768 at 150% is 911 x 464.
- **What follows:**
  - New UI is checked with UI automation and screenshots at several sizes before it is
    called done: at least 800 x 552, 1024 x 720, a portrait size, and a large monitor.
  - Scaling other than 100% has been measured in DIPs but not seen on such a display.
- **Reopen when:**
  - a site's station runs below 800 x 552;
  - a screen needs a different arrangement, not only different sizes, such as a very
    wide, short panel.

## D10. A version comes from its release tag

*Decided 2026-12-10 by Tyler Vigario: "it will be derived from GH tags/releases".*

A release is a tag, `v<major>.<minor>.<patch>`, made on GitHub with the release or by
hand. The build reads its version from the tags through MinVer:

- a tagged commit builds as that version: `v1.2.0` is 1.2.0;
- a commit after it builds as the next patch's pre-release, `1.2.1-alpha.0.<n>`, `n`
  commits on, so no build between releases claims a release's number;
- before the first tag, builds are `0.1.0-alpha.0.<n>`;
- outside git, such as from a release's source archive, `0.0.0-alpha.0`, unless the
  build is given one with `-p:MinVerVersionOverride=<version>`.

The .NET SDK adds the commit. Gumption shows both, as `Gumption 1.2.0 (commit abc1234)`,
on the Settings screen and at the start of each run's log.

- **Why:** a store's Gumption could not say which build it was; every build said
  1.0.0.0. A version set by hand in `Directory.Build.props` is one more thing to
  remember at a release, and is wrong for every build between releases.
- **Ruled out:**
  - **a version set by hand**, as above;
  - **Nerdbank.GitVersioning**: the version lives in a file, and the patch number is
    the count of commits, so releases skip numbers unless every commit is released;
  - **the commit alone**: it says which build, but not which is newer.
- **What follows:**
  - Making a release is making its tag; nothing in the repository changes for it.
  - A build in CI needs the whole history and the tags. GitHub Actions' checkout fetches
    one commit unless told otherwise (`fetch-depth: 0`).
  - The tag prefix (`v`) and the version before the first tag (0.1) are
    `MinVerTagPrefix` and `MinVerMinimumMajorMinor` in `Directory.Build.props`.
- **Reopen when:** releases are made somewhere tags are not, or several products come to
  be released from one repository.

## D11. Gumption installs with Velopack and updates itself

*Decided 2026-12-11 by Tyler Vigario: "an updater built into the application is probably
the way its going to be done vs an installer with an updater"; installs for one account
and for the whole computer, "both"; updates offered at the station, "yes"; "unsigned for
now is fine". The MSI shipped with the WiX Toolset's dialogs under their own licence,
"yes", after the research below.*

A release is packaged with [Velopack](https://github.com/velopack/velopack), from the
self-contained build, as:

- **`Gumption-win-Setup.exe`**, which installs Gumption for the account that runs it, in
  `%LocalAppData%\Gumption`, with no admin rights;
- **`Gumption-win.msi`**, which installs it for every account on the computer, in
  Program Files. It needs an administrator, by hand or by Group Policy;
- **`Gumption-win-Portable.zip`**, which runs from any folder, uninstalled;
- the release's feed: its list of releases, and its packages, each one whole and as a
  change from the one before.

Gumption updates itself, using Velopack's library inside it and Velopack's `Update.exe`
beside it. It checks for a newer version when it starts, and offers it at the station
behind the PIN. It applies an update only when the person there agrees, and never in the
middle of printing; Gumption then restarts as the new version. Where it looks, and
whether it looks at all, are site settings, each with a documented default.

Releases are not code-signed, for now.

- **Why:**
  - A program folder copied by hand is how D7 was written, and how Gumption first ran
    at a store. Every update then means a visit to every station. Tyler wants the
    updater inside the program rather than an installer that comes with an updater.
  - Velopack is MIT-licensed and maintained. Its code keeps its own executables working
    on Windows 7, so Windows 10 LTSC 1809, the oldest Windows Gumption is meant for, is
    inside its range. Gumption itself has already run on 1809 (README, "What is not
    proven").
  - Tried on a development machine on 2026-12-11, Velopack installed Gumption without
    admin rights and updated it from inside Gumption. Its uninstall left the site alone,
    and its packages repeated byte for byte. The README's "What is not proven" has the
    details.
  - The MSI may ship beside Gumption although its dialogs are the WiX Toolset's, under
    the Microsoft Reciprocal License (MS-RL), which the Free Software Foundation lists as
    incompatible with the GNU GPL. That incompatibility is about combining code into one
    program, and an installer is a separate program from what it installs:
    - The GPL FAQ, asked whether an installer for GPL software needs a GPL-compatible
      licence (#GPLCompatInstaller): "No. The installer and the files it installs are
      separate works. As a result, the terms of the GPL do not apply to the installation
      software." Whether works form one program is "unchanged by the involvement of
      containers" (#AggregateContainers), such as an MSI file holding both.
    - The AGPL's own section 5 lets a covered work be put with "separate and independent
      works" in an aggregate without its terms reaching them. Gumption never loads the
      MSI's dialogs; Windows Installer shows them, while it installs, repairs or removes
      Gumption.
    - WiX's copyright holder, the .NET Foundation, on WiX's About page: it "does not view
      the installer packages generated by WiX as falling within the definition of a
      derivative work", and what is "incorporated in installer packages generated by WiX
      can be governed by other licensing terms". Microsoft, offering MS-RL to the Open
      Source Initiative in 2007, said it "places no restrictions on combining MS-RL code
      with other code" so long as the files holding MS-RL code stay under it.
    - The AGPL asks that its source include what is "needed to ... install" the program.
      The MSI is not needed: Setup installs Gumption with none of WiX's dialogs or
      pictures.
    - GPL and LGPL programs shipping MSIs with WiX's dialogs in them include Wireshark,
      VLC, 7-Zip, KeePassXC, the Nextcloud desktop client, calibre and MuseScore Studio.
      None was found arguing a conflict, and none was found dropping WiX over one.
- **Ruled out:**
  - **a zip of the program folder, copied by hand**, as the only form: no updates
    without a visit. The portable zip stays, for whoever wants it;
  - **ClickOnce**, Microsoft's own: ClickOnce's launcher updates the program, not the
    program itself, and only as it starts, because .NET 5 and later cannot update in
    the background. It also needs a web host laid out its own way, which GitHub's list
    of a release's files is not;
  - **MSIX**: it installs only with a signing certificate the computer trusts. Windows
    10 LTSC has no Store, and so no App Installer;
  - **Inno Setup, or an MSI of our own, with an updater written for Gumption.** Tyler
    knows Inno, and Gumption already swaps a shared site whole (D8). But a running
    program cannot replace its own files, so the updater would need folders for each
    version, a launcher, and a way back from a failed update. Velopack's `Update.exe`
    already does that;
  - **WiX's own binaries**: from version 6, they carry WiX's Open Source Maintenance
    Fee for anyone who makes money with them, and version 7 makes its users accept it.
    Its terms apply "only to the Binary Release" and leave "self-compiled binaries"
    alone. Velopack builds its MSI with its own build of WiX's MS-RL source code, which
    its documentation says the fee does not apply to;
  - **dropping the MSI**, for its WiX dialogs: Setup alone installs for one account at a
    time, and the MSI is how an administrator, or Group Policy, installs for the whole
    computer. The reasons above say it may ship;
  - **stripping WiX's dialogs out of the MSI** after Velopack builds it: a silent
    install, as Group Policy runs one, never shows them, and Velopack's install work
    runs without them. But it would mean editing Velopack's output on every release, to
    remove what may ship anyway;
  - **Velopack's 1.3 prerelease**: it fixes Setup hanging when it is given arguments for
    the program (Velopack issue 1039), but it is a prerelease, and Gumption's install
    passes none.
- **What follows:**
  - An update replaces the program's folder whole. The site, the settings and the
    facts stay in `C:\ProgramData\Gumption` (D7), shared by every account and every copy
    of Gumption on the computer, and an update loses none of them.
  - Installed for one account, each Windows account has its own copy. A computer with
    several accounts needs Setup run in each of them, or the MSI.
  - Installed for the whole computer, every update needs an administrator: `Update.exe`
    asks Windows to run it as one, to write to Program Files. At a station whose account
    has no admin rights, an update waits for someone who has them, or comes as a new MSI
    from whoever manages the computers.
  - Checking for an update sends Gumption's update source the computer's architecture,
    its Windows, Gumption's package name and the installed version. Velopack also keeps
    an identifier for each install, which it sends only to Velopack's own paid hosting,
    which Gumption does not use.
  - Unsigned, Windows' SmartScreen warns about a downloaded Setup or MSI ("Windows
    protected your PC") until someone chooses to run it anyway, and an antivirus may flag
    it.
  - Making a release is still making its tag (D10). The release's packages are built
    from the tag.
  - Velopack's executables come with Gumption too: Setup, `Update.exe`, and the MSI's
    own code, all of them Rust programs that compile in other people's libraries.
    Velopack publishes no list of what they carry, so `tools/notices/velopack.ps1` makes
    one from Velopack's source at its tag, `third_party/velopack/THIRD-PARTY-NOTICES.txt`,
    which ships in `notices\`. A test fails when Velopack's version moves and the list
    does not.
  - Velopack keeps 21 of WiX's dialogs, adapted, to build its MSIs from; Gumption's holds
    19 of them, and all five of the pictures they show. MS-RL asks that whoever passes
    them on give their source and their licence with them, and keep their copyright
    notice. The same notices name
    them, with WiX's copyright, MS-RL's text, and their source in Velopack's repository
    at its tag; the test holds that to the Velopack that ships. Velopack's own code
    shows the dialogs' English wording, most of it WiX's word for word, under Velopack's
    MIT licence; the notices say that too. vpk can replace the banner and the background
    with Gumption's own pictures, which the licence does not need.
  - Someone given the MSI sees those notices only once it has installed. So a release
    puts the notices beside the MSI too; the release workflow, still to be built, has to
    do that.
  - `tools/notices/velopack.ps1` stops if a new Velopack's MSI embeds anything besides
    its own code and those pictures, or is built with a WiX extension, which could put
    WiX's own code in it. Either needs a look before that Velopack ships.
  - What of this is proven, and what is not yet, is in the README's "What is not
    proven".
- **Reopen when:** Velopack stops being maintained, or drops a Windows version that a
  site runs; a site cannot run unsigned software; or updates must be applied with no one
  at the station. The MSI's part reopens when WiX's copyright holder or the Free Software
  Foundation says an installer carrying WiX's dialogs makes one work with what it
  installs; when Velopack puts WiX's own code in the MSI; or when WiX's fee reaches
  builds made from its source.
