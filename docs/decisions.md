# Decisions

Each entry says what was decided, why, what was ruled out, and what would reopen it,
so that it is not argued again from scratch. Proposals that are not yet decided live
in the design they belong to (for data, [`data-model.md`](data-model.md)), not here.

## D1. United States only, for now

*Decided 2026-11-09 by Tyler Vigario.*

Gumption implements US food labeling rules only: FDA's, under 21 CFR 101. State rules
on packaging and labeling (NIST Handbook 130, as each state adopts it) are part of
"US" and are **not yet implemented**, but for the words two states set beside a food's
date (D24).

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
  cannot draw or whose content is incomplete; it does not compute it again. Which program
  checks what is D48's. A site without Larder supplies the panel's figures as they print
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
"1 LB 12 OZ", "1 3/4 LB" or "1.75 LB"; grams or none, where the packaging law leaves it
open (D19); capitals or mixed), the design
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
opens the Design screen alone, as does a computer set up for designing (D45). The screen lays
itself out for the space it has: panels beside the label on a desk monitor, sliding over it on a 1024x768 touchscreen. A test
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
  settings and its offline copies of the items and the facts.
- `--config` can still point anywhere, such as a shared folder for several stations.
- A `config\gumption.jsonc` in the working folder or above it is found before
  ProgramData, and a site folder's is used where it is. In Gumption's own source tree,
  marked by `Gumption.slnx` beside it, that is the starter that ships, so a run there
  uses a copy in `out\site\`, made from it the first time and git-ignored; editing the
  starter itself takes `--config config\gumption.jsonc` (amended 2026-12-14, Tyler).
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
- **Why a copy in a source tree:** since D15 the starter ships unanswered, so a run from
  the source tree opens its guided setup, and its answers were saved into the starter
  that ships. On 2026-12-14 a run from Visual Studio, started to try the setup, wrote a
  product list and a packer line into `config\stations\station.json`. Trying Gumption
  is common, as F5 in Visual Studio; changing the starter is rare, and is better done on
  purpose.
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
    domain accounts included, and nothing else needs to change a station's site;
  - in a source tree, the repository's starter, with a note that answering the setup
    changes what ships and `git checkout` undoes it (2026-12-14): the change is easy to
    commit unseen, and the fix is needed after every run that tried the setup;
  - a copy for a site folder's `config\` too: it is a business's own site, which
    Gumption edits in place, as it always has.
- **What follows:**
  - An update replaces the program folder whole (D11) and loses nothing.
  - Any account on the computer can change the site's and the settings' files directly,
    as the account that made them always could. The PIN guards the screens, not the
    files.
  - The starter changing in a later version does not change a site already made from
    it.
  - What a run from the source tree writes, such as its answers, pictures and print
    log, goes to `out\site\`, never into the starter. The copy is made once; deleting
    it starts again from the starter as it is then.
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
snapshot. Publishing replaces the pointer only if it still names the snapshot the new one
was put together from.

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

Any station may publish, behind the settings PIN. Its Design screen and Stations edit a
working copy, and each publishes what was changed on it, added to what is published by then
(D73). Until 2026-12-30 a publish sent everything changed in the working copy, and if someone
else had published meanwhile the whole of one or the other was kept.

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
  - Publishers to a folder, SFTP or FTP take turns by a lock file beside the pointer,
    taken the same way for all three (`SiteLock`). One left by a computer that lost its
    connection is broken once it is five minutes old, by the server's clock against the
    station's, so clocks minutes apart break one early or late. An FTP server that does
    not say a file's age (MDTM) has its locks never broken, since one wrongly thought
    abandoned lets two publishes both succeed: the message says to delete it there if no
    computer is publishing. Until 2026-12-24 such a server had every lock broken at once,
    as did an FTP lock let go as it was looked at, and one read east of UTC, whose time
    was taken as the station's; SFTP failed the publish for a lock let go as it was
    looked at. Found by reading SSH.NET 2026.0.1 and FluentFTP 55.1.0; the lock's steps
    are tested with a stand-in that lets go when a test says, and what ran against
    servers is in [`not-proven.md`](not-proven.md).
  - A WebDAV publish is refused as stale by the server, which compares the pointer's ETag.
    Two pointers written in one second may share an ETag, so it is let settle first (D51).
  - Old snapshots stay at the shared location; Gumption never deletes one. There is no
    screen to go back to one.
  - A missing font refuses an install at the station that lacks it, not at the publisher,
    whose machine may differ. What a station refused is not fetched again until another is
    published or Gumption there starts again. Until 2026-12-25 only a publish did it, so a
    station given the font went on refusing the setup. A product list that is not on this
    machine is a warning, not an error, since a shared site names lists that are on other
    stations.
  - The print log gains a `site` column. A log made before has the column added to its
    header in place.
  - A site that names one of its own files by its full path is not published. Each
    station would look for that path on its own disk instead of in its copy. Name such
    files from the site's folder.
  - Over HTTPS, WebDAV and S3, a transfer is given up after 60 s in which nothing moves,
    however long it takes in all. A whole-transfer limit cannot tell a slow line from a
    dead server: one long enough for a large site leaves a station waiting minutes on a
    server that will never answer.
  - Over the same three, an answer is read no further than any site can be: a snapshot's
    256 MB and its zip's headers. An answer is read whole, so one that never ends, from a
    server gone wrong or someone on a line that is not encrypted, filled the station's
    memory; it keeps moving, so the 60 s never comes.
  - WebDAV folders are made from the site's folder up, only as far as one is missing. A
    server may refuse to make a folder above the user's own, and asking it is needless.
  - Amazon S3 answers AccessDenied, not "no such key", for a file that is not there when
    the keys may not list the bucket, as for `current.json` before the first publish.
    Gumption cannot tell the two apart, so its message names both. The keys need
    `s3:ListBucket` on the bucket as well as `s3:GetObject`, and `s3:PutObject` to
    publish.
  - The screens call a site a **setup**, and Settings' tab for it is **Sharing**
    (decided 2026-12-12 by Tyler Vigario). "Site" is this project's word: whoever runs
    a store reads it as a place on the web or a store, and a facts file's `site`
    column means a store. "Setup" says in plain words what is shared: the designs and
    label sizes, the stations, and where their products come from. The configuration
    and its keys (`siteCopy`), the files' formats, the log and these documents keep
    "site", so the two name one thing: the screens are for the people at a store, the
    files for whoever sets Gumption up.
    - Ruled out: "Shared site" as the tab, which named one of its two answers, in the
      files' word; "Sync", which says changes flow both ways by themselves, where a
      station follows what was published and a change leaves only when Save publishes
      it; "Designs", beside the station's Design button, and less than what is shared.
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
screen still fits, with the quantity keys under a finger's size, down to windows of
480 x 400, where the station scrolls. Windows' larger text needs more room than this, and
D57 says what gives way.

- **The station screen.** On a landscape screen the products, the label preview and the
  quantity sit side by side. The preview is as wide as the label's shape and the height
  allow, so a large monitor shows a large label. On a portrait screen the products take
  the top, and the preview and the quantity sit beneath them, as they do in any window
  narrower than 700. The quantity keys give up height before Print leaves the screen.
- **The Design screen.** Its panels sit beside the label from 1200 wide and slide over it
  below that (D6). The toolbar takes a second row when one is too narrow, and the tools
  over the label wrap beside an open panel. The Designs panel's two lists share the
  height the rest of it leaves, each keeping at least two of its rows in view; where the
  panel is too short for that, as at 800 x 552, it scrolls as a whole.
- **Settings and Sharing** scroll, and their rows of buttons wrap.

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
  - **Lists that only shrink with their panel.** The Designs panel's did, and at
    800 x 552 neither showed a row, nor could be picked from (found 2026-12-13). Nor a
    panel that always scrolls, its lists as long as what they hold: on a large monitor a
    long list would stretch the panel rather than scroll in its place. Nor a least of
    three elements: at 1024 x 720 the panel would then scroll too.
- **What follows:**
  - New UI is checked with UI automation and screenshots at several sizes before it is
    called done: at least 800 x 552, 1024 x 720, a portrait size, and a large monitor.
  - Scaling other than 100% has been looked at as the window it leaves, but not on such a
    display. On 2026-12-27 the station was looked at in 960 x 492, 911 x 464 and 614 x 1044,
    the last an upright 1080-wide display at 175%, and the Design screen in the last. Their
    windows had refused to be narrower than 720, so there part of each was off the edge.
- **Reopen when:**
  - a site's station runs below 800 x 552;
  - a screen needs a different arrangement, not only different sizes, such as a very
    wide, short panel.

## D10. A version comes from its release tag

*Decided 2026-12-10 by Tyler Vigario: "it will be derived from GH tags/releases".
Amended 2026-12-11: the release records itself in the branch as well, "MinVer, plus a
record" (D12).*

A release is a tag, `v<major>.<minor>.<patch>`, which the release workflow makes, and
nothing else may (D12). The build reads its version from the tags through MinVer:

- a tagged commit builds as that version: `v1.2.0` is 1.2.0;
- a commit after it builds as the next patch's pre-release, `1.2.1-alpha.0.<n>`, `n`
  commits on, so no build between releases claims a release's number;
- before the first tag, builds are `0.1.0-alpha.0.<n>`;
- outside git, such as from a release's source archive, the version the tree records,
  `ReleasedVersion` in `Directory.Build.props`: exact from a release's own archive; from
  an archive of a later commit, the release that commit follows, since without git
  nothing says how far past it the commit is. Before the first release,
  `0.1.0-alpha.0`: MinVer's `0.0.0-alpha.0`, raised to the 0.1 minimum. (This said
  `0.0.0-alpha.0` until 2026-12-11, when a build outside git showed otherwise.)
  `-p:MinVerVersionOverride=<version>` gives one instead.

The .NET SDK adds the commit. Gumption shows both, as `Gumption 1.2.0 (commit abc1234)`,
on the Settings screen and at the start of each run's log.

- **Why:** a store's Gumption could not say which build it was; every build said
  1.0.0.0. A version set by hand in `Directory.Build.props` is one more thing to
  remember at a release, and is wrong for every build between releases.
  - The record (2026-12-11): deciding the version from the commits and writing it down
    are not alternatives. The tags decide; the release's commit is the receipt. A
    repository whose tree holds no version and no changelog cannot be read from itself,
    only from the forge that holds its tags and releases.
- **Ruled out:**
  - **a version set by hand**, as above;
  - **Nerdbank.GitVersioning**: the version lives in a file, and the patch number is
    the count of commits, so releases skip numbers unless every commit is released;
  - **the commit alone**: it says which build, but not which is newer;
  - **the record as the version, without MinVer** (2026-12-11): builds between releases
    would claim the last release's number, unless something marked them as later, which
    is what MinVer does from the tags already;
  - **the tags alone, as first decided** (2026-12-11): no changelog, and nothing in the
    tree says what was released.
- **What follows:**
  - A release writes its version into `ReleasedVersion` in `Directory.Build.props` and
    its entries into `CHANGELOG.md`, in a commit of its own after the tag (D12). A build
    in git reads neither.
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
"yes", after the research below. Amended 2026-12-14: a running station looks again, and
its screen says when a newer version waits, "yes", after 0.2.0 went unseen at a station.*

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
beside it. It checks for a newer version when it starts and again while it runs, and
offers it on the station screen's About, which anyone may open; installing it asks for
the settings PIN (amended 2026-12-14). While one waits, the station screen's status bar
says so, and asks nothing; tapping that opens About. It applies an update only when the
person there agrees, and never in the middle of printing; Gumption then restarts as the
new version. Where it looks, how often, and whether it looks at all, are
site settings, each with a documented default.

Releases are not code-signed, for now.

- **Why:**
  - A program folder copied by hand is how D7 was written, and how Gumption first ran
    at a store. Every update then means a visit to every station. Tyler wants the
    updater inside the program rather than an installer that comes with an updater.
  - Velopack is MIT-licensed and maintained. Its code keeps its own executables working
    on Windows 7, so Windows 10 LTSC 1809, the oldest Windows Gumption is meant for, is
    inside its range. Gumption itself has already run on 1809
    ([`not-proven.md`](not-proven.md)).
  - An offer no one sees updates nothing. When 0.2.0 came out on 2026-12-14, the first
    release after 0.1.0, nothing at a station running 0.1.0 said so: a newer version was
    shown only on Settings, which no one opens without a reason, and a station looked
    only when it started, though one may run for weeks. Hence the second look and the
    notice in the status bar (amended 2026-12-14).
  - A newer version is news about this build, and installing it is something done about
    that, not something the computer is set to. Chrome's and Firefox's About pages look
    for a newer version when they open and install it from there
    ([Chrome](https://support.google.com/chrome/answer/95414),
    [Firefox](https://support.mozilla.org/kb/update-firefox-latest-release)); their
    settings hold only how updates behave, which for Gumption is the site's `updates`.
    So the offer is on About, under the build it would replace, and Settings holds only
    what the computer is set to (Tyler, 2026-12-14: "updates, about dont feel like they
    belong in settings window").
  - Tried on a development machine on 2026-12-11, Velopack installed Gumption without
    admin rights and updated it from inside Gumption. Its uninstall left the site alone,
    and its packages repeated byte for byte. [`not-proven.md`](not-proven.md) has the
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
    passes none;
  - **a question at the counter when a newer version is found** (2026-12-14): the person
    there is seldom the one with the PIN, and a question in a busy hour gets dismissed,
    or answered by the wrong person. The notice tells whoever looks after the station,
    and is no one's to dismiss;
  - **the notice anywhere but the status bar** (2026-12-14, two places tried): a row of
    its own across the foot of the screen pushed the quantity keys under a finger's
    48 px at 800 x 552, and under the product list it sat among what the counter taps
    all day. In the status bar it is a short notice at the end, the bar 15 px taller
    only while a version waits, and the keys keep a finger's 48 px;
  - **a setting for the notice alone** (2026-12-14): `updates.check` false turns looking
    off, and the notice with it. A site whose updates come another way, such as a new MSI
    from whoever manages its computers, sets that;
  - **the offer as a section of Settings, behind the PIN** (how 0.1.0 and 0.2.0 shipped,
    until 2026-12-14): which build a station runs, and whether a newer one waits, could
    be read only with the PIN, though neither is a secret; installing from there dropped
    the changes on Settings not yet saved; and About was there too, a second time beside
    the menu's. The PIN now guards what changes the station, the install;
  - **updates on the Design screen's About**: installing closes Gumption, and with it
    designs not yet saved.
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
  - A running station looks again every `updates.checkHours`, 24 by default, from 1 to
    168. A look that fails is tried again in an hour, so a station started before its
    network was up does not wait a day. GitHub's API, which reads Gumption's own
    releases, takes 60 requests an hour without a token from one address, and the
    stations behind one address share them.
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
    puts the notices beside the MSI too, with Gumption's licence (D12).
  - Velopack gives each MSI it builds two random codes and the time it was built, so no
    two builds of one version match. The release sets them from the version and the
    commit instead (`tools/release/msi.ps1`, D12).
  - `tools/notices/velopack.ps1` stops if a new Velopack's MSI embeds anything besides
    its own code and those pictures, or is built with a WiX extension, which could put
    WiX's own code in it. Either needs a look before that Velopack ships.
  - What of this is proven, and what is not yet, is in [`not-proven.md`](not-proven.md).
- **Reopen when:** Velopack stops being maintained, or drops a Windows version that a
  site runs; a site cannot run unsigned software; updates must be applied with no one
  at the station; or the notice in the status bar proves easy to miss, or is pressed by
  people it was not meant for. The MSI's part reopens when WiX's copyright holder or the
  Free Software Foundation says an installer carrying WiX's dialogs makes one work with
  what it installs; when Velopack puts WiX's own code in the MSI; or when WiX's fee
  reaches builds made from its source.

## D12. A release is made by a workflow, with an App

*Decided 2026-12-11 by Tyler Vigario: a release is "a workflow with an app"; it records
itself, "MinVer, plus a record" (D10); the MSI is made to rebuild byte for byte, "make it
reproducible". The same day, before the first release, he agreed that a type other than
`feat` and `fix` counts when it reaches the users ("things change that may need to reach
downstream users"), and that the changelog and the release take the same form as his
other projects'.*

A release is made by `.github/workflows/release.yml`, started by hand from Actions on
main, with two inputs: the step from the last release (auto, patch, minor or major) and a
dry run, which writes nothing. It decides the version with git-cliff from the commits
since the last release, gates and builds the release's files, has GitHub sign where they
came from, publishes them, and then records the version and the changelog in main. The
file's header says each step and why it comes where it does.

- **One GitHub App, the release's**, installed on Gumption alone, is the only thing that
  may write main without a pull request, and the only thing that may create a `v` tag.
  Its key is a secret of the `release` environment, which only main may deploy to and
  only the publishing job declares.
- **The record is a commit GitHub makes and signs for the App**, on the commit the release
  built; main moves to it by fast-forward once the release is published.
- **Releases are immutable:** once published, a release's tag and files cannot change.
- **Each file has build provenance:** a statement, signed through GitHub when it is built,
  that the release workflow, run from main, built a file with exactly those bytes. It is
  also a file on the release. [Check a release](installing.md#check-a-release) says how to check both. The
  job that signs sees only the digests the build reported, and the job that publishes
  attaches only files with exactly those digests.
- **What a station gets decides a release.** `feat` raises the minor version and `fix`
  the patch, as the specification has them; `revert`, `perf`, `refactor` and `build`
  raise the patch, since each changes the program or what ships beside it; `style`, `ci`,
  `docs`, `test` and `chore` neither raise the version nor appear in the changelog. One
  list in `tools/release/cliff.toml` decides both. A run with nothing since the last
  release that reaches a station releases nothing, whatever step it names, and says so.
- **The changelog lists each change by its pull request's title**, linked to the pull
  request, breaking changes first under their own heading. The first release says
  "Initial release." The release's commit is `chore(release): v1.2.0`, the release is
  titled with its tag, and `ReleasedVersion` must be the last release's on every run,
  pull requests' included, so nobody edits the record by hand.
- **A release's files build again from its tag, byte for byte**
  (`tools/release/build.ps1`), by exactly the SDK `global.json` names and the vpk the
  tool manifest names. The release itself is built that way, and every pull request
  builds its files twice that way and fails if they differ.

- **Why:**
  - Recording a release in the branch needs a writer that main's protection lets
    through, which it lets nothing through but a merged pull request. An App installed
    on one repository is an actor nothing else can authenticate as; a role, or every
    deploy key, would exempt everyone holding it, which is everyone the protection
    is for.
  - It is that actor only while its key is out of reach. A repository secret reaches any
    run of any branch, so anyone able to push a branch could take the App's token and
    write main with no pull request. The environment gives the key only to a job running
    from main, so a workflow changed on another branch is refused it.
  - Its bypass is in mode `always`, so each of its writes is recorded as a bypass; one in
    mode `exempt` passes the rules without a record, and could never be shown. A bypass
    reaches every rule of the ruleset that lists it, so it is listed where the App needs
    it and nowhere else: on `main-protection`, since its commit comes through no pull
    request and is never checked; not on `main-history-protection`, since it adds one
    commit by fast-forward and removes none; not on `tag-protection`, since it creates a
    tag and never moves one. An exemption from either would be an exemption from the one
    thing that ruleset is for.
  - Only the release creates a `v` tag, in a ruleset of its own (`version-tag-protection`,
    creation alone, the App its one bypass). The newest version tag is what tells a
    release that the one before it was left half-done, and finishing one moves main past
    every review. Were creation open, anything able to write the repository's contents
    could name a version, and since no tag can be deleted, every release after it would
    be refused until the protection was relaxed to remove it.
  - It publishes first and records after. Publishing is the step that cannot be taken
    back, and a tag cannot be moved or deleted; tag and record first, and a failed
    publish leaves the repository asserting a release that does not exist, under a name
    nobody can remove.
  - It publishes only while main is still at the commit it built. The record's parent is
    that commit, so the tag names the tree the files came from and the record lands by
    fast-forward. A pull request merged while the release built would leave the record
    unable to land; laid on the moved branch instead, it would name a tree nobody built,
    which no rebuild could match.
  - It asks GitHub for its commit rather than pushing one. The release is the one writer
    that reaches main unreviewed, and every commit on main is signed, though no rule
    requires it (`.github/rulesets/README.md`). A commit pushed from a runner would be
    signed by whatever the runner held, or not at all. GitHub signs a commit it makes
    for an App that supplies no author, committer or signature of its own.
  - A release left half-done, published and not recorded, is finished onto the release's
    own commit and nothing else: one GitHub made and signed for the App, changing only
    the version and the changelog, with the version the tag's and a published release
    the App made. A tag alone is not that evidence.
  - A release's file was never in git, so replacing one leaves the history untouched, and
    without provenance a file shows only that someone able to write the repository put it
    there. Immutability says a file has not changed since it was published; provenance
    says where it came from. Both are needed, and each has its own signature. Building
    and signing are separate jobs, so the job that runs everything the build depends on
    holds no signing identity; and the job that signs checks out nothing and downloads
    nothing, signing the digests the build reported, so it holds nothing that could
    change what it signs. Publishing then attaches only files with those digests. That
    meets SLSA's Build Level 2. Level 3 asks that the
    platform keep the signing material from the build's own steps, and is not claimed
    while one person maintains both the builder and what calls it.
  - A rebuild that matches is the one check of a release that takes nobody's word,
    GitHub's included. So nothing from the moment or the machine reaches the files: the
    MSI's times are the commit's and its codes come from its version (Velopack's zips
    already give every entry one fixed date), line ends are as the repository stores
    them, and recorded paths start at the copy. And the SDK is exactly
    the one named: a compiler or a compressor can lay the same input out differently from
    one version to the next, and the provenance records the workflow and the commit, not
    which version of a tool ran.
  - The step is an input beside the commits: a squash merged under the wrong type cannot
    be retyped, and leaving 0.x is a choice no commit carries. Without it, both would
    need a commit made only to steer the tool. Before 1.0 a breaking change moves only
    the minor version; that is a choice, so it is written in `tools/release/cliff.toml`
    rather than left to the tool's default.
  - What a station gets decides a release, because every release is offered to every
    station as an update, which a store's staff take from Settings behind its PIN. A
    release that changes nothing a station gets interrupts a store for nothing; a change
    that does, a dependency's security fix among them, must reach the stations without
    anybody having to remember to name the step. The specification gives `feat` and
    `fix` their meaning and leaves every other type's to the project, so the line is
    drawn here: a type counts when a change of it alters the program a station runs or
    what ships beside it (the starter, the licence and the notices, the installer).
    Dependabot's updates already fall on the right side: .NET's packages and SDK are
    `build`, GitHub's actions `ci` (`.github/dependabot.yml`). A whitespace change alters
    the bytes of the debug symbols that ship and nothing a station does, so `style`
    waits for the next release.
  - One list decides both the changelog and the version, so a type cannot appear
    without raising the version, nor raise it without appearing. git-cliff gives back
    the last release's version when every commit since it is left out, whatever step is
    named (`git-cliff-core/src/changelog.rs` in 2.14.2, lines 176 to 185, drops the
    pending release that has no commits), so the run reports that there is nothing to
    release and writes nothing.
  - The changelog's form: each entry links its pull request, since the squash's body is
    blank and what a change means is written there; types are matched whatever their
    case, since the title check takes `Fix:` as readily as `fix:`; a scope is shown;
    breaking changes come first, since each needs a step at a site before its stations
    take the release. The release's commit is a `chore`, so the changelog it writes
    leaves it out; the release is titled with its tag, as its version's ref.
  - `ReleasedVersion` is checked against the last release on every run: it is the
    record, and a record edited by hand is one nobody can trust. On a pull request, the
    check refuses that edit before it merges.
  - No reviewer and no wait timer on the environment while one person maintains
    Gumption: an environment's reviewer may approve their own run, so it would only
    confirm what that person decided by starting it.
- **Ruled out:**
  - **a token or a deploy key for the release:** a person's token writes as that person,
    and a deploy key's exemption is every deploy key's;
  - **a release pull request, as release-please makes:** the record would land before the
    release was published, and a failed publish would leave main recording a release
    that does not exist;
  - **tools that push the release's commit or tag themselves**, as much version tooling
    does: see why the commit is GitHub's;
  - **`vpk upload github`**, Velopack's own publisher: it makes the tag and the release
    itself, with nowhere for the provenance or the checks between drafting and
    publishing;
  - **building from the working tree:** a checkout's line ends follow the machine's
    settings, and reach the files through the licence, the starter and the source the
    debug files record;
  - **Velopack's MSI as it builds it:** two random codes and its build time in each, so
    no rebuild matches; and holding the MSI back until Velopack builds it the same each
    time;
  - **a reusable workflow for SLSA's Build Level 3:** see why above;
  - **every type raising the version and listed**, git-cliff's default and how this was
    first set up: a release could change nothing a station gets, and still ask every
    store to update;
  - **only `feat` and `fix` raising it**, the specification read alone: a dependency's
    security fix, typed `build`, would reach no station unless somebody remembered to
    name the step;
  - **the signing job signing the files themselves**, downloaded: it would hold the
    build's output where nothing needs it, when the digests say the same;
  - **a delta package beside the whole one**, the change from the release before, which
    a station downloads instead when it can. `vpk pack` makes one only from the earlier
    version's whole package in its output folder: an update trial packed with the version
    before in its folder downloaded 180 KB (D11), and a release's build, which starts
    with none, makes the whole package alone. Each release's files would then depend on
    the release before it, which the build would have to download and check, and a
    rebuild from a tag would need that package too. Without one, a station downloads
    the whole package, about 72 MB, once per update.
- **What follows:**
  - Set up by hand on 2026-12-11, before the first release, as `.github/rulesets/README.md`
    records under "Set by hand":
    - Tyler made the App, `gumption-release`, and the `release` environment with its
      secret and variable.
    - The environment was then restricted to `main`, with administrators' bypass off,
      and read back.
    - Immutable releases were turned on and read back.
  - The rulesets took the App and the release's checks once the workflow was on main
    (#12). Before then, a required check that no workflow on main runs would have held
    every pull request.
  - Each is proven by an attempt once it is in place:
    - On 2026-12-11, after #12 merged, `v` tags pushed by the maintainer, one for each of
      the ruleset's two patterns, were refused by its creation rule alone.
    - At the first release, 0.1.0 on 2026-12-12, the rule log records the App's tag and
      its write to main as bypasses naming the App. The tag bypassed only
      `version-tag-protection`'s creation rule, and passed `tag-protection`'s. The write
      to main bypassed `main-protection`'s three rules, and passed the history rules as a
      fast-forward.
    - A file added to the published release was refused: "Cannot upload assets to an
      immutable release".
    - A workflow on a scratch branch, since deleted, that declared the environment was
      refused it, "not allowed to deploy to release due to environment protection
      rules", and ran no step.
  - The first release's publishing job first failed at the App's token, "Invalid
    keyData", before writing anything: the environment's secret held the key in a form
    that could not be read. Set from the key's file, as `.github/rulesets/README.md` now
    says, it was read, and a re-run of the failed job alone published and recorded the
    release from the first attempt's files, signature and changelog.
  - A change to a file that ships is never typed `docs`, nor any type that cannot reach a
    station (`.github/CONTRIBUTING.md`). Typed so, it reaches the stations only with the
    next change that counts: naming the step cannot release it, since git-cliff finds
    nothing to raise.
  - The first release's entry in the changelog, and its notes, say "Initial release."
    rather than listing its commits (decided 2026-12-11, as the maintainer's other
    projects do).
    - Why: what came before the first release is the program being built, not changes to
      a program anyone had. Its 48 titles would read as a history of changes to something
      no user ever had.
    - The template writes the line, so nobody writes the changelog by hand. It knows the
      first release because git-cliff gives it no release before it: in 2.14.2 it takes
      the one before from the tag before the one being written (`git-cliff/src/lib.rs`,
      lines 502 to 536), and before the first release there is none.
    - Ruled out: listing every commit, which is git-cliff's default; and a first entry
      written by hand and kept by each release after it, which would be the one part of
      the file written by hand.
  - `tools/release/msi.ps1` changes bytes inside Velopack's MSI, and stops if the MSI is
    not laid out as vpk 1.2.161 lays it out. Velopack's issue 1219
    (github.com/velopack/velopack/issues/1219) asks it to build the MSI the same each
    time itself.
  - A rebuild needs Windows, PowerShell 7 and exactly the SDK `global.json` names.
- **Reopen when:** a second person maintains Gumption (reviewers on the environment come
  with them, and who holds the App's key is reviewed); Velopack builds its MSIs the same
  each time, and `msi.ps1` can go; GitHub stops signing the commits it makes for an App;
  a release must edit a workflow; or a station's connection makes downloading the whole
  package for each update too slow or too costly.

## D13. Gumption's mark is a label lifting at its corner

*Decided 2026-12-12 by Tyler Vigario, "peel", from three directions drawn for him.*

Gumption's mark is a die-cut label in the station's ink, its bottom-right corner lifting
to show the gum side in amber, with a white g on it. It is the program's own, like its
name: a site's `branding` puts the site's name and logo on its station, and replaces
neither. `assets/mark/` holds it, and its README says what each file is:

- the mark in SVG, drawn again for 32, 24 and 16 px; a version for dark backgrounds, and
  one in black alone, as a label printer prints;
- `gumption.ico`, every size Windows asks for, which `tools/mark/icon.ps1` makes from the
  SVGs. `Gumption.exe` carries it (`ApplicationIcon`), and so every window, which shows
  its program's icon when it has none of its own; so does Setup (`vpk pack --icon`);
- the README opens with it.

- **Why**, as argued when the three were shown:
  - The README already says what the name means: label gum, and the good sense to refuse
    a label below the legal type size. A label lifting at its corner is the gum, and what
    Gumption makes.
  - The label's outline is the icon's shape. At 16 px in a taskbar, a rounded square with
    a letter on it could be any program.
  - It has to hold on a dark taskbar or the station's dark header, where an ink label
    vanishes and leaves a loose g: hence the lighter edge inside the label. And it has to
    print in black alone.
  - The mark scaled down to 16 or 24 px blurs every edge. Drawn again on each size's own
    grid, the label's edges and the g's stem fall on whole pixels; both were rendered and
    compared, magnified.
- **Ruled out:**
  - **a lowercase o standing on a ruler**, the name's other half, since US labels
    measure type on the o: at small sizes, an o over a line, which says little. Its first
    drawing, an o beside a measuring bar, read as "oI", or a text cursor;
  - **a roll of labels whose web unwinds into a g**: it reads as a roll only when large.
    Its first drawing, with a dot at the roll's core, read as an eye;
  - **the corner folded at the top right**, as first drawn: that is a dog-eared page, the
    sign of a document;
  - **the 256 px image alone, scaled by Windows**: blurred at every small size;
  - **icon images stored as bitmaps**: a PNG is smaller, and the icon readers tried read
    the PNGs (below).
- **What follows:**
  - Checked when it was made: WPF's icon reader takes all eight sizes from the icon, and
    Windows' (`System.Drawing.Icon`) every size but 256, for which it gave the 64; the
    Design screen's title bar shows the mark, set on no window; the published
    `Gumption.exe` and Setup carry all eight of the icon's images, and the MSI holds them
    as its icon. `MarkTests` fails a build whose `Gumption.exe` carries any other icon,
    and an icon missing a size.
  - Not yet seen: the mark on an installed Gumption's shortcuts and in Add/Remove
    Programs. The MSI's shortcuts name no icon of their own, and it sets no
    `ARPPRODUCTICON`; neither installer has been installed with the mark.
  - **There is no wordmark**, the name drawn in a typeface beside the mark. The faces it
    was shown with were for feel only. One would be the glyphs drawn as shapes, and its
    font's licence read before it ships.
  - The station's own screens do not show the mark: the station is the site's, and shows
    the site's name and logo.
  - Another version of Edge may draw the icon's edges a little differently, so the icon
    is made only when the mark changes, and committed. Nothing in the build makes it.
- **Reopen when:** Gumption needs a wordmark; the mark has to stand beside another
  program's at the same size and cannot be told apart; or the label printer's single
  colour has to print it smaller than its black version holds.

## D14. A station is a file Gumption writes, edited on Stations

*Decided 2026-12-14 by Tyler Vigario: "Stations as files the program writes: a Station
screen edits them", after asking where a station's name is changed, and whether
research showed a hand-edited file was the best shape. Where that screen goes is argued
below. Amended 2026-12-14 by D15: a station is first set up by a guided setup, and the
tab is where it is changed after. Amended 2026-12-15, Tyler: asking what the point of
a station's list on the Design screen was ("the need for it in the designer"), which
felt to him like Settings', then whether there was a better way to handle all of it; the
Design screen's tab became a screen of its own, Stations ("own screen is fine"),
argued under "Why a screen of its own". Amended 2026-12-17 by D18: Stations shows the
station picked in five sections, each saying its problems.*

Each station is a file of its own in the site, `stations/<id>.json`, which Gumption
writes, as the Design screen writes each design. **Stations**, a screen of its own,
lists the site's stations, and edits the one picked, whichever computer it is opened on:

- its name;
- its default design;
- its product list: the file, its encoding, and which column holds what;
- which design each product gets: the list's column that says which kind each product
  is, and a design for each of its values (`templateCodes`), added 2026-12-16;
- which of the list's rows it reads, the weight rule and the item values (D17), added
  2026-12-16;
- its fixed values, such as the packer line.

It also makes a new station, copies one and deletes one. It is in the station screen's
menu, behind the settings PIN, and on the Design screen as **Stations...** beside
*Preview for station*, since a desk running the Design screen alone (D6) has no menu.

Stations saves through the Design screen's working copy (D8), as the guided setup does:
Save writes the station's file, and in a shared setup publishes the stations (D73).
From the menu it opens the working copy by itself, and closing with changes unsaved asks
first. From the Design screen it shows that screen's own, so the two never hold
different unsaved changes to one site; what is left unsaved there is saved with the
designs. Settings → Station, where a computer picks which station it is, says where
stations are changed.

A station's file may still be written by hand, as a design's may. What Stations does not
edit yet is written there:

- the printer a computer uses until its Settings picks one;
- the facts join and the offline copy's limits;
- rules other than the weight rule, which it lists (D17);
- the print log.

`gumption.jsonc` keeps what whoever sets Gumption up writes once: branding, the shared
PIN, the default station, the shared-setup limits, updates, and where the designs are.

- **Why:**
  - Nothing in Gumption changed a station's name. Settings → Station listed it, and the
    only way to change it, or to point a station at its own product list, was the
    site's `gumption.jsonc` in a text editor, under `C:\ProgramData\Gumption`, at a
    touchscreen.
  - Label programs do this on screens, and write the files themselves. BarTender sets up
    a database connection with a wizard, and keeps named connections and its printer
    settings as XML files it writes; NiceLabel manages printers, users and files from its
    Control Center.
  - `gumption.jsonc`'s comments are its documentation, and writing a hand-commented file
    back is a problem the biggest editors have not solved:
    - VS Code's settings screen deletes the comments above a setting it changes. The
      report was closed "as-designed" in 2019 (microsoft/vscode#75599).
    - Resetting a setting there can still delete them; that report has been open since
      2025-11 (microsoft/vscode#275792).
    - Windows Terminal's settings screen rewrites its file "in a hard to read way"; that
      report has been open since 2021 (microsoft/terminal#8991).
  - Home Assistant configured everything in hand-written YAML. In 2020 it decided that
    what ordinary users set up goes through screens into configuration the program keeps,
    and left YAML for what is static and set up once (its ADR 0010): "Config flows
    empower users of all knowledge levels".
  - Gumption already has that split everywhere else. Designs and label sizes are files
    the Design screen writes, which may also be written by hand, and each computer's
    settings are written by Settings. `gumption.jsonc` was the exception.
  - The Design screen already writes the site (D8): a working copy, Save, publishing to a
    shared setup, and Keep theirs when someone published since.
- **Why a screen of its own** (2026-12-15):
  - A station was edited on a tab of the Design screen, whose entry in the menu says
    "Designs and label sizes"; below 1200 px wide that tab sat in a panel that stayed
    hidden until it was opened (D15). Tyler, asking why it was there, expected a
    station's list in Settings.
  - Point-of-sale systems keep what a device is apart from what the business sells, each
    on its own screen. Toast's device settings "are device-specific and can only be
    configured on each individual device"
    (doc.toasttab.com/doc/platformguide/adminConfigureDevice.html), and its printer setup
    has a section "Receipt printer for this device"
    (support.toasttab.com/en/article/Accessing-the-Printer-Setup). Its Device Hub shows
    a device's settings read-only: "To change a setting, you'll still need to update it
    directly on the device" (support.toasttab.com/en/article/Device-Hub-Overview). Menus
    are edited in Toast Web, the back office. Clover says of one setting: "This setting
    is device-specific, so you'll need to change this on other Clover devices if you want
    them to work the same way" (clover.com/en-US/help/set-up-order-receipts). Square's
    Dashboard sets devices up through modes
    (squareup.com/help/article/8114-create-and-manage-device-profiles).
  - Label and scale programs do the same. BarTender sets a database up in its Designer,
    saved in the label, and may share it as a named connection
    (help.seagullscientific.com/11.5/en/Content/DatabaseNamedConnectionAbout.htm).
    Loftware lets each computer replace a label's connection string without changing the
    label (help.loftware.com/cloud/Automation/Reference-and-Troubleshooting/Database-Connection-String-Replacement.html).
    A Mettler Toledo scale changes only some of an item's numbers itself: "Quick Edits is
    not for adding new records or deleting PLU's" (its UC Evo CT user's guide, 2016).
    Item data reaches every scale from a central DistributionServer (its 2022 datasheet).
  - None of them sets what a station sells on the device's own settings screen. So
    Settings stays this computer's, and stations get a screen like a back office's: a
    list of them, and what the one picked is.
- **Ruled out:**
  - **editing `gumption.jsonc` in place**, value by value, keeping its comments: what VS
    Code and Windows Terminal show, above;
  - **stations written by hand only**, with the README saying where: a store's own
    person could not name their station, or point it at their product list, without a
    text editor;
  - **a screen of its own that writes the site itself**: it would need its own working
    copy, Save, publish and Keep theirs, and could hold unsaved changes to files the
    Design screen has open. Stations is a screen of its own, but writes as D15's guided
    setup does, through the Design screen's working copy: a second way in, not a second
    writer;
  - **stations as a section of Settings** (proposed 2026-12-15): Settings is "Settings
    for this machine", and every product above keeps a business's data off a device's
    settings screen. A Settings saving some answers for this computer and others for
    every computer at a station would need each field to say which;
  - **the Design screen's tab kept beside Stations**: two places to change one station,
    the drift D15 took out of the product list;
  - **a switch to open Stations alone at a desk**, as `--design` opens the Design
    screen: the Design screen's button reaches it, and a desk opens that already;
  - **one file for every station**: a design is a file of its own, and so is a station,
    so one station's change is one file's;
  - **configuration only the program reads and writes**, as Home Assistant keeps its
    config entries: Gumption's design files are for people to read and write too, and so
    are its stations';
  - **moving stations out of `gumption.jsonc` when a site loads**: loading writes
    nothing, and a station's copy of a shared site is never edited (D8);
  - **a station in both places, the file winning**: two definitions, and whoever edits
    by hand trusts the stale one.
- **What follows:**
  - A station's id is fixed when it is made, from its name, made unique. Each computer's
    settings name it, its offline facts are kept under it (`facts\<id>\`), and the print
    log records it. Stations changes a station's name, never its id.
  - Paths in a station's file are relative to the site, as in `gumption.jsonc` today,
    not to the file's own folder.
  - Stations written in `gumption.jsonc` still load: existing sites, and the tests'
    made-up stores. A station defined in both places is an error.
  - The first Save that changes such a station moves it. Its file is written, and its
    entry leaves `gumption.jsonc` with the comments inside it and directly above it. That
    removal is the one change Gumption ever makes to `gumption.jsonc`; the rest stays as
    written, comments included.
  - Deleting a station stops every computer that chose it until its Settings picks
    another, as when a computer asks for a station the configuration does not have.
    Stations says so before it deletes.
  - The starter's station moves to `stations/station.json`. What its comments said goes
    into the documentation, beside the rest of what the site's files hold
    ([`sites-and-stations.md`](sites-and-stations.md#stations)).
  - The checks are unchanged, and name the station's file.
  - Branding is next under the same rule. It stays in `gumption.jsonc` until it has a
    screen.
  - A column changed on Stations is not seen on a label beside it, as it was on the tab.
    Test shows the first products as they are read, and the Design screen's preview the
    label, once Stations is closed over it.
- **Reopen when:** a station needs to differ per computer beyond what each computer
  keeps (printer, alignment, its database password); people who edit stations by hand
  want comments back; or a station's columns are set wrong for want of seeing the label
  beside them.

## D15. A station is set up by a guided setup before it prints

*Decided 2026-12-14 by Tyler Vigario: "there should be a guided setup", and a menu to
reach it again ("file menu?"), after asking why a station, set up once before it prints,
is set up on the Design screen. The shape below is argued from the research. Amended
2026-12-15, Tyler: the products step and the Station tab were "two places to set this and
one is more advanced than the other"; they are now one panel (step 3). Then, of Settings'
product list: "why we combined the setup and the designer station product lists but left
this one out"; the panel holds that too, and Settings none of it.*

Until a station is ready to print its own labels, Gumption shows a guided setup in place
of the station screen, one step a page. Since D45 a page before these asks what the computer
is for, and one for designing is asked fewer:

1. **Where this computer's setup comes from**: its own, or a shared setup another
   computer publishes (D8), which is what the Sharing screen asks.
2. **Which station it is**: one of the site's, or a new one, named here. Its id comes
   from the name and never changes (D14).
3. **The station's products**: the product list panel of Stations (D14), the same in both, as it
   was of the Design screen's tab before Stations: a file and its encoding, or a database's connection and query; which
   column holds what; Test; and the first products shown as they are read. Gumption's
   made-up sample products are offered too, named as such, to try it with.
   - **Why one panel:** the step was written apart from the tab, and when the tab
     learned to read a database the step did not. A station set up by the setup could
     not be given a database there, and someone who met both saw two places setting one
     thing, one of them more able. Both write the same station file, through the Design
     screen's save, so they now show the same panel; anything a list learns reaches both.
   - **Ruled out:** the setup alone setting the list, the tab showing a summary and a
     way back into it, since a column changed on the tab shows on the label as it is
     made (D14); and the tab alone, the setup sending a new station to the Design
     screen, which is not a walk-through.
   - **This computer's part is in the panel too.** Settings had a third place: a file of
     this computer's own in place of the station's list, and the database user's
     password. The password stays this computer's, encrypted for it, since the station's
     file is shared in plain text; but it is asked beside the connection it is for, on
     this computer's own station, and Save keeps it in this computer's settings. The own
     file was older than stations in the site, and its one use, a list each computer
     receives, is a full path in the station's list: publishing leaves a full path
     outside the site alone (D8), and each computer reads the file there. The panel says
     what a path means. A computer that has an own file still reads it, and the panel
     offers to drop it, rather than change what it prints unseen.
   - **Ruled out:** a third choice beside a file and a database, "a file on each
     computer", which a full path already is; Settings keeping the password alone, which
     leaves a second place to look; and dropping an own file on update, which changes
     what a station prints without anyone seeing why.
4. **What the labels say of the business**: the values the designs name, such as the
   packer line. None has a default: the law requires the name and place of business of
   the manufacturer, packer or distributor (21 CFR 101.5), and only the business knows
   it.
5. **The printer**: this computer's, as Settings → Printer sets it; or no printer,
   writing pictures of the labels, chosen as such.
6. **A test label**: the first product, printed, with the alignment to adjust, as
   Settings → Alignment does. It can be left for later.
7. **A settings PIN**, or none, chosen as such. It can be left for later.

Then the station screen. A computer that follows a shared setup answers 1, 2, 5, 6 and
7. Its station's products and statements are the shared setup's, changed where it is
published; if one is missing, the setup says what and where, as a load error does. It
answers 3 as well when its station reads a database as a user the connection names: the
step shows the shared list as it is, unchanged, and asks for what this computer keeps,
the user's password, and a Test.

**Ready** is read from the files, never recorded. A station is ready when:

- this computer has a station the site has: the one its Settings chose, the site's
  default station, or the site's only one. Of several, with neither chosen, the first is
  not taken for it: the setup asks which;
- the station has a product list, and a column for the item number;
- every value a design prints in a regulated line is set, to more than spaces;
- this computer has a printer, or chose to write pictures.

So:

- the setup opens at its first step with every answer already given filled in, so a
  setup left half done keeps what was answered, and Next moves past it;
- a site set up by hand, or before D15, is ready and never sees it;
- something set that stops working later, such as a list that cannot be read or a shared
  setup that cannot be reached, is a load error as now, not a reason to set up again.

Each step saves as it is left. The station's steps save through the Design screen's save
(D14): one working copy, one publish. The computer's steps save through Settings'. Back
keeps what was answered.

**The menu.** The station screen's header gets a **☰ Menu** button at its left. It
opens a full-height panel of 48 px items, not a Windows menu bar:

- **Set up this station…**: the same steps, with the answers as they are, behind the
  PIN;
- **Settings**, **Design**, **Reload**, **About** and **Close Gumption**.

The header's Reload, Design and Settings buttons move into it. Where this computer's
setup comes from is changed on the **Sharing** screen, from the setup's first step,
Settings' Sharing section, or the screen shown when the setup cannot load (amended
2026-12-14: it was an entry of the menu, **Shared setup…**).

- **Why:**
  - A station is set up once, before it prints, and rarely after. D14 put that on a tab
    of the Design screen, behind "✎ Design", whose tooltip says "Change the designs and
    label sizes". Below 1200 px wide, as at a 1024 x 768 station, the tab sits in a panel
    that stays hidden until it is opened.
  - Nothing asks for it. The first run copies the starter, and the station prints at
    once: four made-up products, "Packed by Your Business, Your City, ST 00000", and
    pictures rather than labels until a printer is chosen.
  - A station with no packer line prints its labels without one, and nothing says so.
    The empty line hides itself, and the preflight, which says when a net quantity or an
    ingredients statement is missing, says nothing about it (found 2026-12-14 by
    rendering the starter without its packer line; a fix of its own makes the preflight
    say so).
  - Microsoft's guidance on wizards:
    - "one wizard, one task", and "a whole program should never be a wizard";
    - wizards are "a relatively heavy form of user interface", but right where something
      "known and stable" meets something "unknown and variable", such as a printer;
    - "Preserve user selections through navigation", and let a wizard be restarted.

    ([Windows UX guidelines, wizards](https://learn.microsoft.com/en-us/windows/win32/uxguide/win-wizards).)
    Its guidance on first experiences adds two more points. Settings with legal
    implications "can't have default selections". And a first experience takes the whole
    screen only when users "can't productively perform other tasks"
    ([first experience](https://learn.microsoft.com/en-us/windows/win32/uxguide/exper-first-exper)).
    A station's one task is printing its own labels, which it cannot do before these
    answers.
  - [Nielsen Norman Group](https://www.nngroup.com/articles/wizards/), 2017: "Use wizards
    for novice users or infrequent processes (e.g., configuration or setup)"; let people
    leave midway and resume later; take the steps in order. Here each step needs the
    ones before: the columns need the list, the statements need the designs' fields, and
    the test label needs all of it.
  - Home Assistant's [onboarding](https://www.home-assistant.io/getting-started/onboarding/):
    - it is a short sequence that "continues at the step where you left off";
    - what it asks is changed later in Settings;
    - its integrations can be reconfigured without being removed, since removing one
      "loses all customization" (its
      [reconfiguration rule](https://contributors.home-assistant.io/core/quality-scale/reconfiguration-flow/)).
  - Label programs run a wizard the first time data is connected, and an editable
    dialog after:
    - BarTender's toolbar starts "the Database Setup wizard" when nothing is connected,
      and the Database Setup dialog once something is
      ([BarTender help](https://help.seagullscientific.com/2022/en/Content/read-dbases.htm));
    - Loftware's wizard for a text file ends by previewing the data it read
      ([Loftware help](https://help.loftware.com/cloud/Designer/Dynamic-Data-Sources/Databases/Database-Wizard/Text-Files.html));
    - Loftware's getting-started guide ends with a test print of a shipped sample label
      ([test printing](https://help.loftware.com/cloud/GetStartedCloudDesigner/08_Test-printing-in-Control-Center.html)).
  - Point-of-sale programs:
    - a second device is joined to a store chosen as it joins: Square's
      [device codes](https://squareup.com/help/us/en/article/8339-set-up-device-codes)
      ("Select the location where this device is used"), Shopify POS's
      [login](https://help.shopify.com/manual/sell-in-person/shopify-pos/login) ("Select
      the correct store and location to complete login");
    - both put settings in a menu: Square under
      [≡ More > Settings](https://squareup.com/help/us/en/article/8246-connect-printer-to-square);
      Shopify POS's [More menu](https://changelog.shopify.com/posts/new-navigation-menu-bar),
      which puts Settings "one tap away";
    - Shopify's [launch checklist](https://help.shopify.com/en/manual/intro-to-shopify/shopify-pos-launch-checklist)
      includes a test sale of $1.00, refunded.
  - Office's [File tab](https://support.microsoft.com/en-us/office/start-backstage-with-the-file-tab-04610088-406c-43d0-98a0-c1999ab4ef53)
    opens a page of its own (Backstage), not a drop-down. Microsoft's WinUI guidance puts
    settings among the last items of a command bar's overflow menu
    ([app settings](https://learn.microsoft.com/en-us/windows/apps/design/app-settings/guidelines-for-app-settings)).
    Its guidance on
    [touch targets](https://learn.microsoft.com/en-us/windows/apps/design/input/guidelines-for-targeting)
    is 7.5 mm, 40 x 40 px at 135 PPI; Gumption's floor is 48 px.
- **Ruled out:**
  - **a setup checklist beside a working station screen**, as Shopify's
    [setup guide](https://shopify.dev/docs/api/app-home/patterns/compositions/setup-guide):
    a sale made before setup harms no one, but a label printed before it carries a
    made-up packer line, or none. And these steps depend on each other, so they are
    taken in order, not ticked off in any order;
  - **a wizard for each design, as label programs have**: their user designs a label at
    a desk and connects its data; a station's user is at a counter and never sees a
    design. Gumption keeps their other half: after setup the answers are changed in
    place, on Stations and in Settings, or by running the setup again;
  - **printing the starter's labels out of the box**: the first label anyone printed
    with Gumption would name a business that does not exist;
  - **a record that setup was done**: it could disagree with the files. Read from them, a
    half-done setup keeps its answers, and a site set up by hand skips it;
  - **a test label as a condition of being ready**: the point-of-sale guides recommend a
    test sale and require none, and a misaligned label shows itself at once, where a
    missing statement does not;
  - **a Windows menu bar, or a press-and-hold menu**: a menu bar's items are sized for a
    mouse pointer, and a context menu cannot be seen on a touchscreen;
  - **calling the menu "File"**: the File menus of Office and label programs are about
    the open document, and the station screen opens none. The point-of-sale programs
    shop staff know use ≡ for these commands;
  - **a second writer of the site** (D14): the setup saves through the Design screen's
    save;
  - **Sharing as an entry of the menu** (2026-12-14, Tyler: "shared setup feels slightly
    out of place and duplicative"): a third way to one screen, beside Set up this
    station and Settings, which both lead to it; and its name then, Shared setup, beside
    Set up this station read as two names for one thing. "Setup" stays the word for the
    designs, stations and lists a computer prints from; the screen that says where they
    come from is Sharing.
- **What follows:**
  - The starter's station ships with no product list and no packer line. Its made-up
    products stay in `sample/` for the setup to offer. "Works out of the box" becomes: it
    loads clean, opens into the setup, and once that is answered, with the sample
    products or the site's own, every design prints every product. Its test changes to
    match.
  - The setup's pages fit any display from 800 x 552, either way up (D9), and type with
    Gumption's own keyboards (touch first).
  - Gumption opened with `--design` starts with no setup: the Design screen opens as now.
    Its **Set up** button opens the setup there (D45).
  - Settings → Station's note points at Stations, in the menu.
  - A station is changed later on Stations, which took the Design screen's tab's place
    (D14, amended 2026-12-15).
- **Reopen when:** a business needs a step the setup does not have; setups are left half
  done at counters; labels are misprinted after a skipped test label (make it a
  condition); or the menu outgrows one panel.

## D16. Gumption ships its own fonts, and a face is known by what it says it is

*Decided 2026-12-16 by Tyler Vigario: "why dont we provide our own fonts? like noto
sans?", and yes to building it, after the starter was refused on every start at the first
site's two stores, and after research into how label and prepress programs, the OpenType
specification and Windows identify a font.*

- **Gumption's own fonts.** Noto Sans 2.015, Regular and Bold, ship unmodified in
  `fonts\` beside `Gumption.exe`; `third_party/noto-sans` says from where. A face takes
  them with `"source": "gumption"`. They are looked up in that folder alone, never in
  Windows', and the program holds each file's SHA-256: a file that differs is refused, so
  the face measured is the face printed. The starter's designs, the test pattern and a new
  text element on the Design screen use them.
- **Windows' fonts** (`"source": "windows"`, the default) are whatever the computer has.
  A regulated face is printed only when it is the face named, judged by what its font
  says of itself (`FaceIdentity`):
  - the family WPF found is the family written, not a shorter one it reached by reading
    the last words as a style;
  - Windows draws the face as designed, not thickened or slanted to stand in for a bold
    or italic the family lacks;
  - its designed weight, width and style are those set.

  Otherwise the zone is refused, saying what was found and what to write to print in it;
  an unregulated zone is warned.
- **A file's name is no part of a face.** `expectFile`, which every regulated zone had to
  give, is now a note, with `expectVersion`: a computer whose face is another file or
  version is warned, never refused. What holds a label to the law is unchanged: the o is
  measured on the face that resolved, and the label is refused below the floor.
- **Why:**
  - At the first site, each computer's Windows Fonts registry named `Copy of arialbd.ttf`,
    an older Arial Bold copied in from another computer, as Arial Bold. Every program
    there prints Arial Bold from it. The rule that a regulated face resolve to
    `arialbd.ttf` refused the starter's net weight line, so the whole starter, on every
    start. In the same folder, `Copy of arial.ttf` is Arial Narrow Bold: a file's name
    says nothing of what is in it. The OpenType specification has software tell even what
    kind of font a file holds "from the contents of the file", not from its name.
  - What a font says of itself held across every Arial measured, 3.00 to 7.07: its
    family, face, full and PostScript names, and its weight and width classes. So did the
    o: 1110 units of 2048 in Arial, Arial Bold and Arial Narrow alike.
  - The three checks are what WPF does in place of saying no, each seen on .NET 10:
    `"Franklin Gothic Demi Cond"` finds the family Franklin Gothic and its wider face;
    a bold asked of a family with none is the regular face thickened, and its glyph
    typeface then reports the weight asked for, so simulation is checked before weight;
    a width or weight the family lacks takes the nearest.
  - Windows' fonts cannot be shipped (Microsoft: "you may not redistribute the Windows
    fonts"), differ between computers, and change with Windows updates, which have no way
    back. A font that ships with Gumption is the same file everywhere, so the starter
    works for anyone, and its bytes can be checked.
  - Noto Sans: the SIL Open Font License 1.1 lets it ship with any software, and reserves
    no name; it covers the Latin, Greek and Cyrillic alphabets; its o is 2.6% taller than
    Arial's at a size. Its letters are wider, and the starter's designs fit unchanged:
    every sample product has the same preflight result in it as in Arial.
  - The unhinted files: WPF runs a font's hinting even as Gumption draws, and 5 to 22% of
    the dots differed between the hinted and unhinted files at label sizes. The unhinted
    leave nothing between the outline measured and the dots drawn.
- **Ruled out:**
  - **the file-name rule**: it refused the face every program on a computer used, and
    would pass any face saved under the expected name;
  - **refusing a Windows font of another version or hash**: Windows ships builds of one
    face that differ in bytes with every outline the same (Arial Bold 7.03 and 7.07), and
    a refusal after an update could not be undone. A design's note warns instead;
  - **comparing the font's own family names with the family written**: the face WPF
    finds in the family Franklin Gothic names itself "Franklin Gothic Demi Cond", so a
    correct design would be refused. WPF's `FontFamily.FamilyNames` names the family it
    found, and that is compared;
  - **Liberation Sans or Arimo**, which have Arial's widths: an Arial design would not
    reflow, but their heights differ anyway (an o 1.1% taller, capitals 3.9% shorter),
    and no starter design needs Arial's widths;
  - **shipping Arial**: its licence forbids it.
- **What follows:**
  - A design that named a style in its family string, or a width by the family (`"Arial
    Narrow"` with a normal stretch), is refused in a regulated zone until it names the
    family, weight and stretch it means; the message says which.
  - Built after (2026-12-27): a site's own fonts, published with its shared setup (D49).
  - Built after (2026-12-16): the o counted in printer dots. Hinted Windows faces were
    found to draw it a row short of its outline at the floor, and the floor is raised
    until it is not (`DrawnLetter`, and [How the legal type size binds the
    build](designs.md#how-the-legal-type-size-binds-the-build)). Gumption's own unhinted Noto Sans needed no raise at any resolution tried.
- **Reopen when:** a Noto Sans release changes the o (the hash test
  fails first); or WPF gains a way to say it found no such face.

## D17. A station's changes to its list are data, and a value they cannot read holds its product

*Decided 2026-12-16 by Tyler Vigario, who asked for "a way to filter/query the database as
well as a scriptable transforms for data that way things remain universal for other
applications", and said yes to building the steps below as one change, after research
into how label programs, data tools and expression languages do it.*

A register's list is not always the list a label needs. At one shop, every bagged product
was in one department, its names ended in the weight (`Raw Almonds 28oz`), the list had no
weight column, and the register cut names at 30 characters. None of that was going to
change.

- **What a station has** ([Rules and item values](product-data.md#rules-and-item-values)):
  - an `exclude` filter beside `include`, and `includeAny` (added 2026-12-24, below);
  - `rules`: typed steps run in order after `columns`: `quantity`, `extract`, `replace`,
    `trim`, `lookup`, each for every product or for those its `where` matches;
  - `cases`: examples the rules must agree with, run when the configuration loads;
  - `itemValues`: a file of values given item by item.

  Stations sets the filters, the rules and the item values, and shows the whole list as
  they read it, the held first.
- **The weight and the name come from one match.** `quantity` returns the weight, in exact
  ounces, and what is left of the name, so the two cannot disagree. It reads a number and
  a unit the rule names at the end of a field, after a space or run into a letter other
  than x (amended below), and, where the rule names a count's word, a count (D19). It refuses what it could only guess at, such as a pack (`2/8oz`,
  `2 x 8oz`), a fraction (`1 1/2 lb`), two weights (`1 lb 8 oz`), a comma, a volume
  (`fl oz`) or a weight of 0. `#` for pounds is read only where a rule names it: the
  abbreviations in the federal labeling rules and in NIST Handbook 130 do not include it
  (research, read from the sources).
- **A value a rule cannot read holds its product; it is never guessed.** A rule that
  writes a statement the law requires (`fixedWeight`, `uom`, `ingredients`, `allergens`,
  `warnings`) cannot keep what was there when it fails: that is a load error. Measured on
  that shop's list of 328 products, by the rule itself as amended below:
  - it read a weight at the end of 285 names;
  - 284 of those agreed with the weight its earlier label program held, and the last had
    nothing to compare with;
  - 4 names were cut at the register's limit inside the weight (`…Almonds 14`, `…7o`);
  - 3 began with the weight (`7oz …`), which the rule does not read;
  - 36 had no weight in the name at all.

  No rule recovers a number that is not in the data, so those 43 take theirs from the
  item values, once someone who knows them writes them there, and the rule reads the
  rest. The 9 names of exactly 30 characters that ended in a whole weight all agreed, so
  a weight read from a name at the limit prints and is listed to check, rather than held.
  These figures were first given as 288 found, 287 agreeing and 40 held, counted by a
  looser reading than the rule's, which also took a weight at the start of a name;
  corrected 2026-12-17 by running the rule. Where the item values give a regulated value
  that differs from one a rule read, the product is held until one of them is corrected:
  neither is taken over the other.
- **A weight run into the word before it is read, and listed to check** (amended
  2026-12-17, Tyler: "yes"). Short of room at the register's limit, staff drop the space
  before the weight. On that shop's list and a second shop's (313 products), 7 names
  ended so (`…Pistachios14oz`, `…Strawberries6oz`), all at the 30-character limit, and
  each weight agreed with the earlier label program's. The rule had required the space,
  with no reason recorded, and held all 7. Where the word ends and the number starts is
  read rather than given, so each is listed to check, as a name at the limit is.
  - Still refused: a number run into an x (`x8oz`), which may be a pack; a run-in number
    starting with a point (`Nuts.5lb`); and a weight with another just before it
    (`1 lb 8 oz`, `1lb8oz`). Without that last check the run-in reading would take
    `1lb8oz` as 8 oz. The spaced `1 lb 8 oz` already was read as 8 oz, which this
    corrects; neither shop's list has such a name.
  - Ruled out: adding two weights up (`1 lb 8 oz` as 24 oz), which neither shop's
    register writes, so a person gives it in the item values; and any other character
    run into the number, such as `)` or `-`, which no list measured writes.
- **The examples run on every station.** A station following a shared site installs a
  snapshot only once its configuration loads without an error (D8). An example the rules
  read otherwise is an error, so a rule changed at one shop that reads a known name wrongly
  never replaces a working site at another.
- **Stations sets every rule, in the order they run** (built 2026-12-24). The rules are
  cards in one list, the weight rule among them, since a rule reads what the rules before
  it wrote, and moving one past the weight rule changes what it reads.
  - A card says what its rule does, its problems, and what it changed on the list as read:
    how many products, with one product's value before and after, and how many it held.
  - **Edit** opens one card at a time, in place, with its step's fields: the field it
    reads and writes, a pattern, a replacement, a table, which products. An extract or a
    lookup, which can fail, also asks whether failing holds the product; a replace or a
    trim always gives its value.
  - **Move up** and **Move down** move a rule one place, and **Add a rule** has a button
    for each step, adding it at the end. The weight rule's card moves, but its fields
    stay above it, where the weight's source is chosen.

  Research, from each product's own documentation, read on 2026-12-24 unless marked
  *summary*:
  - **One list, run top to bottom:** Power Query's applied steps
    ([Applied steps](https://learn.microsoft.com/en-us/power-query/applied-steps)),
    Tableau Prep's changes, BarTender's Search and Replace actions
    ([Search and Replace](https://help.seagullscientific.com/2022/en/Content/HIDD_SEARCH_REPLACE_TRANSFORM.htm))
    and Zapier's steps.
  - **Moving a step:** BarTender moves an action with up and down buttons, and Power Query
    with Move before and Move after. Power Query, Tableau Prep and Zapier also drag.
  - **Where a step is set:** in a dialog of its own (Power Query, BarTender, Loftware's
    [functions](https://help.loftware.com/cloud/Designer/Dynamic-Data-Sources/Functions.html)),
    or in a side panel (KNIME, Zapier).
  - **What a step did:** the data as it stands at the step chosen (Power Query, KNIME,
    Make), or a test run on demand (BarTender's Test, Zapier's Data in and Data out).
  - **What a failing step does is chosen:** OpenRefine keeps the original, gives the
    error or a blank; Make's Resume puts a value in its place; Zapier's lookup table has a
    fallback.
  - **Not found in any of them:** anything about touch; a switch to turn one step off;
    and examples kept as tests that run when the configuration loads. Alteryx's Test
    tool, named tests that fail a workflow when it runs, comes closest
    ([Test tool](https://help.alteryx.com/designer/current/en/tools/developer/test-tool.html)).
    Loftware's and BarTender's support sites refused the requests for some pages.

  Ruled out:
  - **dragging, and actions behind a hover or a right-click** (Zapier, Tableau Prep,
    Power Query). A finger has no hover, a long press is found by few, and a screen
    reader reaches a button but not a drag. One place at a time is slower over a long
    way, but a station has a handful of rules.
  - **a dialog or a side panel for a rule.** At 800 x 552 there is no room for a panel
    beside the station list, and a dialog hides the cards it would change. The page's
    filters and weight rule were already set in place.
  - **the products as they stand at each rule**, as Power Query shows its data at a step.
    Review shows every product as all the rules read it, and each card counts what its
    own rule changed, which says the same of one rule without a second list.
  - **a switch to turn a rule off**, which none of them has. Removing a rule does the
    same, and a rule kept but not run is one more to read wrongly.
- **Stations sets the examples** (built 2026-12-24). The `cases` are cards below the rules
  they check, each saying the fields it gives, what the rules must do, and whether they
  do.
  - **Keep as an example**, in a product's row in Review once it is opened, keeps the
    fields the rules read, as the list gives them, and what the rules give the product
    now: its values, or that they hold it. Review is where what the rules give is shown,
    so keeping one is approving what was seen. It is not kept while a rule has a problem.
  - A card the rules disagree with says each field that differs, what the example
    expects and what the rules give, and Save refuses the station until they agree, as
    loading it would. **Take what the rules give** puts what they give in the example's
    place, one card at a time, for rules that are right and an example that is not.
  - **Add an example** adds one to set by hand: the fields as the list gives them,
    whether the rules give values or hold the product, and the values.
  - While a rule has a problem, no example is checked, as when the configuration loads.

  Research, from each product's own documentation, read on 2026-12-24:
  - **An input and what it must give, kept together:** dbt's unit tests, given and
    expected rows typed by hand ([Unit tests](https://docs.getdbt.com/docs/build/unit-tests)),
    and SQLMesh's tests ([Testing](https://sqlmesh.readthedocs.io/en/stable/concepts/tests/)).
  - **Made from a real record, with what runs now as what it must give:** SQLMesh's
    `create_test` takes rows and works out the output, since "Creating tests manually can
    be repetitive and error-prone"; Jest's snapshots
    ([Snapshot testing](https://jestjs.io/docs/snapshot-testing)); ApprovalTests'
    approved files ([ApprovalTests.Net](https://github.com/approvals/ApprovalTests.Net))
    and Verify's ([Verify](https://github.com/VerifyTests/Verify)).
  - **Only the fields that matter:** dbt names the columns that matter and no others, and
    SQLMesh has `partial: true`.
  - **What differs, and only that:** dbt shows the rows that differ, SQLMesh what was
    expected and what came for each column, Verify a diff when one fails.
  - **Accepting what runs now, beside fixing it:** Jest's `-u`, or its interactive mode,
    one failure at a time, with the advice to "fix the bug before re-generating
    snapshots". A new expectation never passes unseen: under `--ci` a new snapshot
    fails, and an approval test fails until its first output is approved.
  - **Not found in any of them:** anything about touch; examples run when a configuration
    loads, though SQLMesh runs its tests each time a plan is made; and an example that
    expects a refusal, which dbt has no way to say.

  Ruled out:
  - **accepting every disagreeing example at once**, as ApprovalTests offers a script
    to approve all its failures. A change to the rules that reads examples otherwise is
    the moment the examples are for, and Jest's advice is to "fight against the habit of
    regenerating snapshots". Each card is read and taken alone.
  - **a rule inferred from examples**, as Power Query's Column from examples and Excel's
    Flash Fill infer a transformation. A rule guessed from a few names is a guess at a
    net quantity; the examples check rules a person wrote and can read.
  - **an expected count**, as Alteryx's Test tool tests a stream's records. A station's
    list changes every week, and a new product would fail a count of the held where no
    rule is wrong.
  - **the button on every row of Review**, built first: it doubled each row's height, and
    a list of hundreds is read for its held products, not kept from. A row opens to show
    it instead, as a card opens on Rules.
- **A row may be kept by one filter or another** (built 2026-12-24). Leaving out already
  worked on one column or another; keeping did not, so "the bagged department, or
  anything of the gift kind" could not be said. `includeAny` is a third set of filters: a
  row is read when it matches every `include`, at least one `includeAny` and no
  `exclude`.
  - On Stations each filter is marked **Must match**, **This or another** or **Leave
    out**. A sentence under them says which rows they read together, and how many of the
    list's, since that is hard to see from the filters one at a time. It says so when only
    one is marked This or another, which then must match.
  - A second filter of a kind on the same column says so and is not kept. Before, it took
    the first one's place in the station's file while the screen showed both.

  Research, from each product's own documentation, read on 2026-12-24:
  - **One level of "or", each alternative a set that must all match:** Excel's criteria
    range, the same row for and, a different row for or
    ([Filter by using advanced criteria](https://support.microsoft.com/en-us/office/filter-by-using-advanced-criteria-4c9222fe-8529-4cd7-a898-3f16abdff32b)),
    and Kubernetes' node selector terms
    ([Assigning Pods to Nodes](https://kubernetes.io/docs/concepts/scheduling-eviction/assign-pod-node/)).
  - **One switch, all or any:** Shopify's "Match all conditions" or "Match any condition",
    for each of up to ten sources a collection has. It warns that with any, "a product is
    included if it doesn't match at least one exclusion criterion, which can inadvertently
    include products you want to exclude"
    ([Smart collection conditions](https://help.shopify.com/en/manual/products/collections/smart-collections/conditions)).
  - **Groups within groups, to three levels:** Airtable
    ([Filtering records using conditions](https://support.airtable.com/docs/filtering-records-using-conditions))
    and Notion ([Views, filters, sorts](https://www.notion.com/help/views-filters-and-sorts)).
  - **Not found:** how NiceLabel or ZebraDesigner filter a list, whose help could not be
    read.

  Ruled out:
  - **one switch for every filter**, all or any. A list's status filter must hold whatever
    else is asked, and under "any" it would let in every current row.
  - **leaving out among the alternatives**, for the reason Shopify gives. `exclude` always
    leaves out.
  - **a list of sets**, as Excel's rows are: each set repeats what all of them need, and
    one that forgets the status filter reads the discontinued without a word.
  - **groups within groups**: a second kind of card and its nesting, on a touchscreen, for
    a list a department and a kind divide.
- **Ruled out:**
  - **a site's scripts** (Jint, ClearScript, Roslyn, IronPython, Lua). Several shops may
    publish a shared site, and every station that follows it runs what it downloads. In
    2026, a critical advisory against Jint let a script "call any .NET method in the host
    process, for example reading files or starting processes", under its documented
    hardened setups; it was fixed in 4.18.2 (GHSA-w2w8-h26g-7qx3). Microsoft says
    sandboxing "isn't supported on .NET Framework and therefore is also not supported on
    .NET 6+" ([.NET Framework technologies unavailable on .NET 6+](https://learn.microsoft.com/en-us/dotnet/core/porting/net-framework-tech-unavailable)).
    The label programs that offer scripts (VBScript and IronPython in NiceLabel, VBScript
    in BarTender, JavaScript in Loftware Spectrum) are not portable between programs
    either;
  - **an expression language now** (CEL, NCalc, DynamicExpresso): a department filter
    and a weight from a name need none. DynamicExpresso's reflection block was escaped
    twice in 2026 (GHSA-5jx8-p6q2-455g, GHSA-v37m-7mgv-vwv9), NCalc had a CPU
    denial-of-service advisory (GHSA-3w5p-95mh-gq75), and the .NET ports of CEL are
    young;
  - **a filter written as the database's own query** (a SQL `WHERE`) as the way to
    filter: it serves a database and not a file, and a station's list may be either. A
    station reading a database may still filter in its `query`;
  - **a default for a weight not found**, or printing the name's text as the weight: a
    net quantity is a statement the law requires to be accurate.
- **What follows:**
  - Patterns, here as in `include`, run in linear time ([`product-data.md`](product-data.md)).
  - A filter is one pattern a column. Two columns that must both match, as one of several
    alternatives or to leave a row out, cannot be said; nor can a rule's `where` say one
    column or another.
- **Reopen when:**
  - a site needs a change the steps cannot express. Then a bounded expression language
    (CEL, pinned, its conformance suite in CI), or a script run out of process, with a
    switch each computer sets for itself.
  - a register writes weights in a form `quantity` refuses but a person reads without
    guessing;
  - a site needs two columns together among its alternatives, or to leave a row out.

## D18. Stations shows a station in five sections, each saying its problems

*Decided 2026-12-17 by Tyler Vigario, who said "the station screen is getting lengthy and
convulted. what about page tabs?", and said yes to the five sections below, with their
problems said on each, after research into how platforms, label programs and point-of-sale
systems split a long screen.*

Stations shows the station picked in five sections, chosen from a strip of segments above
its page. Each is a page of its own that scrolls, in the order a product's data goes from
the list to the label:

- **Station**: its name, each other section with what it holds and how it stands, and
  every problem, each opening its section;
- **List**: all that is read: where its products come from, which of the list's rows, the
  item values, and which column gives what;
- **Rules**: what is done to what is read: the weight rule, the other rules and the
  examples they must agree with (D17);
- **Review**: its products as the rules read them, the held first, each one able to be
  kept as an example;
- **Labels**: the values its labels print, such as the packer line, the design for a
  product that names none, and the design for each kind of product.

Amended 2026-12-30 (D72): the rows read and the item values moved from Rules to List, and
the parts of List, Rules and Labels are folded to a line each. The measurements below are of
2026-12-17, before that.

- **Each section says how it stands, in words.** Its segment reads, and a screen reader
  names it, such as "Rules, 1 problem, changed", or "Review, 2 held". It is worked out
  from the whole station whenever it changes, from the configuration's own check and the
  guided setup's (D15), so a section says what the preflight and the setup say. Each
  station in the list says the same of itself.
- **Where the problems are.** A problem is said at the top of its part, and opens it (D72).
  Under the strip, a bar says "There is a problem" with a button for each section that
  has one, and opens it at its top. Station lists every problem instead.
- **Moving between sections asks nothing and loses nothing.** A field still being typed
  in is committed first, and a section put away keeps its edits and where it was
  scrolled to. The section shown stays as the stations change, so one part of each can be
  compared. Ctrl+Tab and Ctrl+PageDown go to the next section; Ctrl+Shift+Tab and
  Ctrl+PageUp, the one before.
- **One Save saves every section**, as before, and moves the focus to the problems when
  any remain.
- **Save refuses a changed station the configuration would refuse to load**, naming the
  error and its section. Before, Save wrote it, and the station screen on that computer
  then said its configuration needs attention; on a shared site the working copy kept it,
  and publishing refused the whole setup until it was put right. A station that only
  lacks what its guided setup asks, such as its list or its packer line, is saved, and
  said: a station half set up is worth keeping.
- **On a narrow window** (below 760 DIPs), the station list is a page of its own, with a
  **‹ Stations** button back to it. A station chosen there opens on the section last
  shown. The window can be as narrow as 560, so a portrait screen 600 wide is served.

- **Why:**
  - **It was too long to scroll by finger.** Measured with UI Automation on 2026-12-17,
    on a test site whose station had a filter, a weight rule and item values, the one
    page was 12.6 screens tall at 800 x 552, 8.3 at 1024 x 720, and 4.8 on a
    1920 x 1032 monitor. The packer line, which the law requires, started at screen 10.8
    at 800 x 552. In NN/g's 2018 eyetracking study, the first three screenfuls of a page
    drew 81% of viewing time ([Scrolling and attention](https://www.nngroup.com/articles/scrolling-and-attention/)).
    With the sections, at 800 x 552 the longest, List, is 5.9 screens, Rules 5.6, Labels
    3.0, Station 1.7 and Review 1.3. At 1024 x 720 they are 3.7, 3.4, 1.9 and 1.0, and
    Review fits.
  - **Five is within every platform's limit for a strip.** Microsoft's NavigationView at
    the top is for "5 or fewer" categories ([NavigationView](https://learn.microsoft.com/en-us/windows/apps/design/controls/navigationview)).
    Apple limits a tab view to six, and a segmented control to about five to seven
    ([Tab views](https://developer.apple.com/design/human-interface-guidelines/tab-views);
    [Segmented controls](https://developer.apple.com/design/human-interface-guidelines/segmented-controls)).
    Material's navigation rail holds three to seven
    ([Navigation rail](https://m3.material.io/components/navigation-rail/guidelines)). At
    800 wide, the page beside the station list has about 530 DIPs: room for five segments
    a finger's size with a word each, not eleven.
  - **What a split hides is the risk, so each section says it.** The one controlled
    comparison found had hospital staff fill in a form as one page and as seven tabbed
    screens. The one page was faster (P<.001), scored 76 on the System Usability Scale
    against the tabs' 67, and drew about 21 use errors against 35; of the tabs,
    participants said "the entire information isn't available"
    ([Iftikhar et al. 2021](https://pmc.ncbi.nlm.nih.gov/articles/PMC8190652/)). That form
    was filled once, top to bottom; Stations is opened to change one thing, which GOV.UK
    says tabs "can work well for" ([Tabs](https://design-system.service.gov.uk/components/tabs/)).
    So Station gives back the view of the whole that the one page had, and no problem is
    in a section unsaid. WCAG asks for an error to be "described to the user in text", and
    its technique G139 for a way to jump to each
    ([Understanding 3.3.1](https://www.w3.org/WAI/WCAG22/Understanding/error-identification.html));
    GOV.UK's error summary is that bar ([Error summary](https://design-system.service.gov.uk/components/error-summary/)).
  - **Moving between parts of one page is not a reason to ask.** Cloudscape keeps its
    unsaved-changes warning for actions that would discard data, and not "for controls
    tied to progressive disclosure" ([Unsaved changes](https://cloudscape.design/patterns/general/unsaved-changes/)).
    Closing with changes unsaved still asks.
  - **Where to cut.** Apple: "Make sure the controls within a pane affect content only in
    the same pane" ([Tab views](https://developer.apple.com/design/human-interface-guidelines/tab-views)).
    Each section is one part of the station's file, as `products`, its rules, `values` and
    `templateCodes` are. The one pair read together that is split, the rules and what
    they read, is split because Rules alone is 5.6 screens at 800 x 552, and what they
    read grows with the list. BarTender
    and Loftware give a database's record preview a page of its own too
    ([BarTender database setup](https://help.seagullscientific.com/2022/en/Content/Managed/DatabaseSetup.html);
    [Loftware ODBC wizard](https://help.loftware.com/cloud/Designer/Dynamic-Data-Sources/Databases/Database-Wizard/ODBC-Data-Sources.html)).
    Rules says what they read, in a line, with a button to Review, and Review has one
    back.
- **Ruled out:**
  - **a tab for each of the eleven headings**: twice every platform's limit, and eleven
    targets a finger's size do not fit across 530 DIPs;
  - **WPF's TabControl**: it shows only the selected tab's content, so its view is rebuilt
    on a switch; a field bound to commit when it loses focus may not be committed when the
    tab changes; its strip wraps into rows rather than staying one; and its Fluent tabs
    are 32 px high ([TabControl.cs](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/TabControl.cs)).
    The sections are built as Settings builds its pages: each built once, and shown by
    visibility;
  - **expanders on the one page**: as long when opened, and what is folded away is not
    seen. Microsoft keeps expanders for secondary content
    ([Expander](https://learn.microsoft.com/en-us/windows/apps/design/controls/expander)).
    Within a section, D72 has them since, and says how it answers this;
  - **an index of links above the one page**, as SAP Fiori's object page has: it does not
    shorten the page, and WPF brings a section below into view at the bottom of the
    window, not the top;
  - **a list of sections down the side, beside the list of stations**: at 800 wide two
    lists and a page do not fit at a finger's size;
  - **a section opened from Station and closed back to it, on every window**: two taps
    for each section where the strip takes one. It is what a narrow window does with the
    station list, which Microsoft keeps beside its details only from 641 wide
    ([List/details](https://learn.microsoft.com/en-us/windows/apps/design/controls/list-details));
  - **the guided setup as the editor**: a wizard answers what is unanswered, once; NN/g
    says wizards are wrong for tasks that are repeated
    ([Wizards](https://www.nngroup.com/articles/wizards/));
  - **a Save for each section**, as Square's device modes have, and **saving as it is
    typed**: a station's sections are one file, a change in one, such as a new list, may
    need another, such as its columns, before it is right, and a shared site publishes on
    each save;
  - **Save refusing a station with any problem**: a station half set up would be lost
    with its work, and the guided setup asks for what it lacks;
  - **swiping between sections**: the pages scroll by finger, and Microsoft's successor to
    Pivot keeps its navigation "minus the touch-swiping experience between content
    sections" ([Pivot](https://learn.microsoft.com/en-us/windows/apps/design/controls/pivot));
  - **a library of controls**: none was needed. One considered, iNKORE.UI.WPF.Modern,
    forbids incorporating it "into commercial products without explicit written
    permission" ([licence](https://github.com/iNKORE-NET/UI.WPF.Modern/blob/HEAD/LICENSE.md)),
    a restriction AGPL-3.0 does not allow to be added;
  - **WPF's Fluent theme in the same change**: it is still experimental in .NET 10
    (WPF0001), and a change of look would hide what this change did.
- **What follows:**
  - A section's problems are listed at the top of its page, not yet beside the field each
    is about.
  - The strip is a list, so UI Automation reads it as list items, not tabs; Settings
    makes the same trade.
- **Reopen when:**
  - a station gains a part that fits none of the five;
  - people miss a problem the strip says a section has, or ask to see the rules beside
    their products on a large monitor, where there is room for both.

## D19. A net quantity may be a count, alone only where the labeler says it is enough

*Decided 2026-12-17 by Tyler Vigario, who said yes to building count statements as
proposed below, with the correction on grams, after research into the law and into how
scales, label programs, product-data standards and registers keep a count.*

Some products are sold by the piece: a register's names end in `6Ct` or `3 Count`, and
the list has no weight for them. 21 CFR 101.7(a) allows a statement of "weight, measure,
numerical count, or a combination of numerical count and weight or measure", and says a
solid food's is in weight. 101.7(c) adds that a count which "does not give adequate
information as to the quantity of food in the package ... shall be combined with such
statement of weight, measure, or size of the individual units" (2025 CFR, read).

- **What a product has:** a `count`, a whole number of pieces, from a column, the item
  values, or the weight rule, which reads `ct`, `cnt`, `count`, `pc` and `pcs` where its
  `units` name them. A product may also have `countAlone`, `yes` or `no`, given in the
  item values.
- **A count with a weight prints both**, as "6 PIECES, NET WT 3 OZ" or
  "NET WT 3 OZ, 6 PIECES". The design names the word, `count` or `pieces`, and the order,
  `count-first` or `count-last`, in its `{netQuantity}` token, as it names how pounds
  are written (D4). Neither has a default, and each is needed only by a product that has
  a count. A design that names no word prints the weight alone, which is a whole
  statement.
- **A count with no weight is refused** unless the product's `countAlone` is `yes`. The
  design then also says whether "NET CONTENTS" goes before it (`net-contents` or
  `no-net`), since 101.7(j)(3) makes "net" with a count optional.
- **A count read from a name** at the register's length limit, or run into the word
  before it, prints and is listed to check, as a weight is (D17). A name ending in both
  a weight and a count is held, as is a count that is not a whole number above 0.
- **Grams.** 101.7(p) says a metric statement "may also appear", but the packaging law
  it implements requires one, "except ... foods that are packaged at the retail store
  level" (15 U.S.C. 1453(a)(2), (a)(6), as amended in 1992; NIST Handbook 130's
  packaging regulation §6.1 and §11.32(a) the same, 2027 edition). The documents said
  grams were optional, and are corrected. Whether grams print stays the design's.

- **Why:**
  - Whether a product's count alone is enough depends on the product: a dozen eggs says
    how much is in the carton, six cookies of no stated size may not. The law leaves
    that judgment to the labeler, so Gumption asks for it product by product and assumes
    nothing.
  - The word and the order are how a label reads, which is the design's (D4). 101.7
    fixes no order for a count with a weight: only 101.7(s), for packs of separately
    labelled units, fixes one.
  - Where count words came from: every scale family whose manual could be read (CAS,
    Mettler Toledo, Hobart, Ishida, Digi) has a by-count item beside by-weight, and
    prints a unit word the site sets, never a fixed one
    ([CAS CL5500 manual](https://argo.webstaurantstore.com/documents/pdf/cl5500_cl5200_cl5500_manual.pdf),
    [Mettler Toledo UC Evo CT](https://www.mt.com/dam/RET_DOCS/64092826_R01_UC_EvoCT_UG_EN.pdf)).
    Of the registers read, none but Shopify, for unit pricing, has a field for the pieces
    in a package: Square, Clover and Lightspeed sell an item by the unit
    ([Square](https://developer.squareup.com/reference/square/objects/CatalogMeasurementUnit)),
    which is likely why names carry `6Ct`.
- **Ruled out:**
  - **printing "ct"** on the label: 101.7(n) lists the abbreviations that may be used
    "and none other", and has none for a count. NIST Handbook 130's packaging
    regulation, which states adopt, allows "ct", "pc" and "ea" (§6.7.1), but a food's
    label must meet FDA's rule too, and the research reads 21 U.S.C. 343-1(a)(2) and
    15 U.S.C. 1461 as making the federal text govern where the two differ (inferred, not
    a ruling). A word written out meets both. A token asking for `ct` or `pcs` is
    refused, saying why. Reading `ct` from a register's name is not printing it, and is
    kept;
  - **GS1's model, a list of any number of quantities** (net content as repeated
    value-and-unit pairs; [GS1 TIIG](https://ref.gs1.org/guidelines/tiig/)): a label
    has one statement, and a weight with a count covers every case 101.7(a) names for a
    solid food. A third quantity would be a statement nobody asked for;
  - **a count alone by default**, or by a site or design setting: it decides 101.7(c)'s
    question for every product at once;
  - **reading `pk` or `pack`** as a count: it is a pack of units each with its own
    quantity, as `2/8oz` is, and is refused like one (D17). Packs of separately
    labelled units are 101.7(s)'s, not built;
  - **"minimum" or "at least" before a weight** for pieces that vary: the packaging law
    bars "any qualifying words or phrases" (15 U.S.C. 1453(b)), and Handbook 130 bars
    "minimum" and "not less than" by name (§6.14). Such a package needs its own weight;
  - **a "packs at retail" station setting**, so that a design without grams is refused
    elsewhere: no site has needed it. Considered, not built.
- **What follows:**
  - The starter design's weight line no longer hides `when` a product has no
    `{fixedWeight}`, since that would hide a count alone. A line with nothing to say
    hides itself anyway. The preflight reports a design whose line hides a product's
    count.
  - A count prints only through `{netQuantity}`; `{fixedWeight}` in a `weightFormats`
    entry has nothing to say for a count alone.
  - For a count of 17 or fewer, NIST Handbook 133, which inspectors test by, allows no
    shortfall: a package labelled 6 must hold 6 (2027 edition, Table A2-7).
- **Reopen when:**
  - a product needs a statement in measure (fluid ounces), or a count with the size of
    each unit, 101.7(c)'s other form;
  - a site packs anywhere but its store and so must print grams;
  - FDA lists a count abbreviation in 101.7(n).

## D20. A store's item codes are its own, and a product with no facts is held

*Decided 2026-12-23 by Tyler Vigario, who asked whether the stores should be separate, and
said yes to taking the fallback out of printing, making it a step that proposes rows for a
person to check, and holding a product with no facts until someone links it, after
research into how point-of-sale, scale, label and master-data products keep one product
at several stores.*

The stores of a site can share a facts table, one row per product, joined to each store's
item list through a keys file of `site,code,product` rows whose `site` names the store.
`fallbackSite` let a store use another store's rows for codes it did not list, flagging
each in the preflight report. At one site, half of one store's products took their facts
that way. Four of them were other products under the same code, with the same vendor in
both registers. A person comparing the names found them; the preflight report had flagged
each, and a flag does not stop a label printing.

- **What a store has:** its own rows in the keys file, and nothing from another store's. A
  code it does not list has no facts. A row of its own with no product says the code is
  no product here. Each says so in the preflight report.
- **What the stores share:** the facts table. A product has one set of statements,
  whichever store sells it.
- **Another store's rows are proposed:** `Gumption.Preflight --propose-keys <store>` writes,
  for each of a station's codes that its own rows do not list, the other store's row for
  it. The rows are in the keys file's own columns, with both stores' names for the item in
  the `note`. A person keeps those that are the same product, as they are, and gives each
  of the rest a row with no product.
- **`fallbackSite`** is still read, but only so that the configuration can warn while it
  is set. A setting the loader skipped without a word would change what a station prints
  and leave no trace why.
- **A product with no facts is held** at a station whose statements come from a facts
  table, unless something else gives it ingredients: the item list, or the item values.
  The hold names the ways out: a row in the keys file naming its product, or ingredients
  in the item values. A food that needs no ingredient statement is linked to a facts row
  with none, so that the labeler says so rather than Gumption assuming it from a gap.
  *Changed 2026-12-30 by D66: the label that prints ingredients is refused, not the product,
  and a facts row with none no longer says that none are needed.*
- **Why:**
  - Every multi-store product the research could document keeps one product master for
    the business, and lets a store set only price, stock, tax and whether it sells the
    item. A store's own code means a product only inside that store:
    - GS1 scopes a company's internal numbers to the company
      ([General Specifications, ch. 2](https://cli.im/knowledge/compliance-labels/coding-systems/coding-systems/standards/group/gs1-general-specifications-standard-release26-chapter-02),
      read through a mirror);
    - IFPS warns that "the same Retailer Assigned code is used for different items by
      different retailers"
      ([PLU Users Guide, 2023](https://www.ifpsglobal.com/s/PLU-Users-Guide-January-2023-ldxr.pdf));
    - master-data tools key each record by its source and that source's key, since "identical
      key values from multiple sources" need not "refer to the same entity"
      ([SAS DataFlux](https://support.sas.com/documentation/onlinedoc/dfdmstudio/2.9/Content/dfDMStd_T_MDM_Over.html)),
      and a person confirms a doubtful match.
  - No product found falls back from one store's codes to a sibling store's. Every fallback
    documented climbs from a store to its region or chain, where both records are the same
    item by construction. This is inferred from its absence in everything read, not stated
    by any source.
  - A label carrying another product's statements is the most common recorded cause of
    undeclared-allergen recalls. Of FDA's major-allergen recalls in fiscal 2013 to 2019 with
    a known cause, 71.1% were labelling errors
    ([PubMed 36940660](https://pubmed.ncbi.nlm.nih.gov/36940660/); seen in its summary, the
    paper not opened). FDA warned a grocer whose regions "had not updated their scale
    ingredient statement"
    ([warning letter 610862, 2020](https://www.fda.gov/inspections-compliance-enforcement-and-criminal-investigations/warning-letters/whole-foods-market-610862-12162020)).
  - A product with no facts printed without its statements, listed only to review. Taking
    the fallback away without holding such products would have printed more labels with no
    ingredients: at that site, 131 of one store's products were to review before, and 262
    after. FDA's draft guidance asks for labels a business prints itself to be held "until
    you compare them to your food allergen label specification"
    ([draft guidance, ch. 11](https://www.fda.gov/media/172318/download)).
- **Ruled out:**
  - **keeping the fallback, flagged:** a line in a report does not stop a label printing;
  - **limiting the fallback by an item-list column**, such as a vendor that differs between
    the stores. It was built, then taken out before it merged: the four had the same vendor
    at both stores;
  - **matching codes by name automatically:** each register writes its names its own way,
    and no product found does it. The proposal shows both names to a person instead;
  - **separate facts tables for each store:** the same product would have two sets of
    statements to keep in step, which is what FDA's letter above was about;
  - **renaming the keys file's `site` column, and the setting, to `store`:** clearer, but
    every keys file and station would change, and what prints would not. The guide says
    what it names;
  - **renumbering the registers to one set of codes:** what the standards assume, but the
    business's to choose, and outside Gumption;
  - **printing a product with no facts, listed to review:** a label without its ingredient
    statement misbrands a packaged food that needs one, and a list does not stop it;
  - **a "needs no statement" mark on the item:** a facts row with no ingredients says the
    same, where the other statements are kept, without a new setting. *It does not: such a
    row is as often one nobody has filled in. D66 adds the mark.*
- **What follows:** a store that took another store's rows has those products held until
  its own rows are added. `--propose-keys` lists them, and the store's rows should be added
  before a station takes this version.
- **Reopen when:** a site's stores take their codes from one register, so that a code is
  one product at every store. One set of rows would then do for all of them.

## D21. Bold is written in the design, and no field's value makes it

*Decided 2026-12-23 by Tyler Vigario, who said yes to bold runs written in a design's
text and a bold face the design names, after research into what California's
Proposition 65 asks of a food label's warning and how label and food-label software
writes bold within text. He added that Gumption will be used with Larder, whose own
design is at its start.*

A food label's Proposition 65 warning opens with its signal word in bold capitals, and
the rest of it need not be bold (27 CCR 25607.2). That needs bold within one wrapped
text, and before this a text element had one face.

- **`<b>` and `</b>` in an element's text** print what is between them in the element's
  **`boldFace`**, such as `<b>CA WARNING:</b> {warning}`. A run opens and closes on one
  line, so a line left out for an empty field never leaves half of one. A run left open,
  closed twice or inside another is an error as the design loads.
- **Only the design's own text is read for runs.** A field's value prints as it is,
  inside a run or outside one. A field inside a run prints bold, so a signal word can be
  the design's text or a value of its own. Larder's file says beside a statement which of its
  first words are bold, and those print in `boldFace` too (D84): still no markup in a value.
- **`boldFace` has no default.** It is named as `face` is, usually the same family at
  weight Bold, with its own file. While a run has none, the configuration warns, and a
  label that prints the run is refused.
- **In a regulated element both faces are held to the floor.** Each face's floor is found
  for its own letters, the "o" where they include lowercase and the "H" where they are
  capitals, and the element is fitted from the higher.
- **Why:**
  - The research found two working ways to bold part of a text: markup written into
    the text, and a rule applied when the label prints, such as an allergen list that
    bolds the words it finds. NiceLabel's allergen functions have a variant with
    exceptions, since plain matching bolds "milk" in "coconut milk"
    ([Loftware help](https://help.loftware.com/cloud/Designer/How-To-and-Reference-Articles/Formatting-Allergens-for-Food-Ingredients.html)).
    BarTender, NiceLabel and TEKLYNX bold a run only in a separate rich-text object, fed
    HTML, RTF or XAML
    ([BarTender help](https://help.seagullscientific.com/11.4/en/Content/Objects_MarkupLanguageContainer.htm)).
    ReciPal and Erudus write HTML `<b>` into their data
    ([ReciPal](https://www.recipal.com/blog/features/bolding);
    [Erudus](https://knowledgebase.erudus.com/article/1429-allergen-emphasis)).
  - Markup kept in the data reaches everything else that reads the data as plain text.
    Whether to bold is also a rule of a place, not of the food: the UK and the EU
    require allergens to be emphasised, the US leaves it open, and ReciPal turns
    bolding off for Canada (its page above). A facts source such as Larder, whose statements a website
    or a report may also read, keeps them as plain text, and the design that prints
    them says what is bold.
  - `<b>` is what ReciPal, Erudus and BarTender's markup take. An asterisk, as Markdown
    uses, is ordinary label text, as in a footnote such as "*Organic".
  - The face is the design's, as fonts are (D4), and the floor is the law's: a bold face
    with a shorter "o" would otherwise set letters under 1/16".
- **Ruled out:**
  - **reading markup in a field's value:** a register's or a facts table's text would
    print bold without anyone designing it, and every value would need escaping;
  - **bolding words a rule finds, such as the three signal words:** more to explain than
    a tag, and it misfires on words inside other words;
  - **`**bold**`, as Markdown writes it:** an asterisk is label text;
  - **a separate element for the signal word:** it cannot wrap with the words after it;
  - **a default bold face, such as the face at weight Bold:** a face the design did not
    name would be printed and, in a regulated element, measured;
  - **sizing the warning against the label's largest other statement:** the rule that a
    short-form warning be no smaller than the largest type of other consumer information
    was struck on 1 January 2025 (27 CCR 25602(a)(4)), and no label program found offers
    a size tied to another element's. The research is in `data-model.md`'s `us-ca-prop65`
    paragraph.
- **Reopen when:** a label needs emphasis the design cannot know, such as allergens
  emphasised within an ingredient statement where a place requires it. That is a rule
  of the place, applied as the label prints, and would come with its rule pack.

## D22. A Nutrition Facts panel is drawn from a finished panel, at the law's sizes or larger

*Decided 2026-12-23 by Tyler Vigario, who said yes to the shape below after research into
what 21 CFR 101.9 asks of how a panel is drawn, how programs pass a finished panel between
them, and how label and scale software fits one to a label.*

- **A `nutritionFacts` element draws the panel a product field holds** (`panel`, such as
  `facts.panel`): the finished panel as JSON, in the format `gumption.nutrition-panel/1`
  (`data-model.md`, *The panel*). Every word and figure comes as it prints. What is bold,
  the type sizes, the rules and the spacing are Gumption's, from 101.9(d) and the design.
- **The display comes with a finished panel.** (For Larder's, which names none, Gumption
  chooses it since 2027-01-01: D85.) Which of FDA's displays a package may use rests on
  its whole surface available for labeling (the 40 and 12 sq in tests of 101.9(j)(13)),
  its claims and its exemptions, none of which a label shows. The panel names its display
  by GS1's code. Gumption draws the displays the `us-fda` pack holds sizes for: the standard
  vertical display and its other samples (side by side, with voluntary provisions, for
  infants and for young children), the simplified format drawn as it is, the two tabular
  displays, the linear display, the three dual-column displays, two vertical and one
  tabular, and the aggregate display (added after the first was merged: the tabular the
  same day, the others the day after): every display GS1 has a code for. It refuses any
  other, and never changes a finished panel's display to make it fit.
- **Each part's type is the larger of 101.9(d)'s size and the 1/16" floor**, in whole
  printer dots. 101.2(b) names 101.9 among what 101.2(c)'s floor covers, and the floor's
  only relief, 101.2(f), is not one a label takes. So the footnote's 6 point prints at
  8.16 point in Noto Sans and 8.51 in Arial at 203 dpi (measured 2026-12-23), and a panel
  is larger than FDA's samples. The heading is no smaller than any other type but the
  calories figure, and set full width unless the panel then does not fit (101.9(d)(2)).
  Bold is 101.9(d)(1)(iv)'s list, "per serving" under "Calories", which the tabular
  samples set bold, and the dual columns' headings, which stand where (d)(4) puts "Amount
  per serving" and which their samples set bold; nothing else. The linear sample sets "Amount per serving" and the
  percent Daily Values regular, and they are bold there too: (d)(1)(iv) says they "shall
  be", and a sample illustrates the layout.
- **In the linear display the words are the panel's and the punctuation is Gumption's**, as
  the sample of 101.9(j)(13)(ii)(A)(2) sets it: a comma after each part, a period after the
  last, a daily value in parentheses after its amount, and Added Sugars inside Total
  Sugars' parentheses. A daily value says "4% DV" itself, and there is no Daily Value
  heading. The commas and parentheses follow from the parts' order and indent, which the
  panel already gives, as the rules between them do in the other displays.
- **A dual-column panel arrives with its columns lined up**, as 101.9(e)'s samples print
  them: the columns listed once, each with its heading and its calories figure, and on each
  line one value, an amount and a daily value, for each column in their order. Two or more
  columns, as (e)(1) allows. Gumption sets the names on the left and the columns to their
  right, as wide as each other, a vertical line before each, drawn as the hairline is, as
  the samples measure (the law gives them no thickness). The tabular dual columns' sample,
  (e)(6)(ii), draws its lines between the two groups of nutrients and between the calories
  figures, none between a group's own columns, and its footnote beneath; Gumption draws them
  so. The line over that footnote is drawn in the sample as its hairlines are, but (d)(9)
  asks for "a bar", so Gumption draws the footnote bar the other displays draw: a heavier
  line than the sample's is still the bar the text asks for, and a hairline there would not
  set the footnote off from the last nutrient as the other displays do.
  - **Why:** a data pool sends each column as a whole set of nutrients keyed by a code
    (GS1's `nutrientHeader`, one for each preparation state or basis; Open Food Facts'
    [nutrition input sets](https://openfoodfacts.github.io/documentation/docs/Product-Opener/schemas/schemas/product_nutrition_v3.5/)
    the same way, as sold or prepared, per serving or per 100 g), and leaves the receiver to join them: its example sends a
    cereal "Cereal Alone" and prepared, in two headers
    ([GS1 TIIG](https://ref.gs1.org/guidelines/tiig/), release 37, read). The one store
    system found that prints dual columns, the scales Rice Lake's guide to the 2020 panel
    covers, gives the second column a form of its own, its title, calories and figures in the
    same fields as the first's ("Form 2 tab - for dual column format",
    [Rice Lake](https://www.ricelake.com/media/ieved5gs/2020_nutrition_details-conversion_procedure_31march20.pdf),
    read). Joining sets is deciding which become columns, in what order, and what a line
    missing from one means: what the panel says, which is Larder's (D3). Larder holds the
    codes a join needs; Gumption holds only the printed names.
- **An aggregate panel is a dual-column panel whose columns are foods** (added
  2026-12-24): one panel for two or more separately packaged foods, or packages used
  interchangeably (101.9(d)(13)), with each food's name over its column, "immediately to
  the right of the "Nutrition Facts" heading", and its amounts and daily values under it.
  Gumption sets it as the sample of (d)(13)(ii) does: the heading, servings, serving size,
  "Amount per serving" and "Calories" on the left, over the names; each food's name set
  right in its column and wrapped to it; its own servings and serving size, where the
  panel gives them, on the panel's lines for them, beside the panel's ("Servings per
  container", "Serving size 1/4 cup"); its calories figure on "Calories"' baseline; a
  vertical line before each column from the panel's top. 101.9 sets the names no size, so
  they print at the 1/16" floor, which in Arial and Noto Sans is above the nutrients' 8
  point; each food's serving size is bold, as (d)(3)(ii) asks of the serving size, though
  the sample sets the weights regular. Where it differs from the sample, it follows (d), "to
  the maximum extent possible" as (d)(13)(ii) asks: a hairline under the heading, where
  the sample draws a bar under each name, and the footnote beneath the vitamins across the
  panel, where the sample sets it beside them in the room the names leave. Ruled out:
  - **each food as a panel of its own, joined by Gumption:** as for the dual columns, the
    join is deciding what the panel says;
  - **the servings and serving size the panel's alone:** a box of three bags holds a
    different number of servings of each, and (d)(3) asks for each food's;
  - **the names at the nutrients' 8 point, or the servings' 10:** a size the law does not
    set is not Gumption's to choose, and no larger one is needed for the floor;
  - **the footnote beside the vitamins, as the sample sets it:** it saves height only
    where the names leave room beside the vitamins, and (d)(9) puts it after them.
- **The side-by-side display sets the vitamins and minerals two to a line** (added
  2026-12-24), as 101.9(d)(8) lists them "horizontally in two columns", vitamin D and
  calcium first, and the side-by-side sample of (d)(12) sets them: each pair's first set left
  and its second set right, a daily value after its amount, a bullet between them at one
  place on every line, halfway across the room the widest items leave, and a hairline
  between the lines. The pairs are the panel's first two, the next two and so on, in the
  order it lists them; one left over goes alone on the last line. The sample's "Vit. D" and
  "Potas." are the panel's to write, as (j)(13)(ii)(B) allows there. Ruled out:
  - **the bullet at the panel's centre:** it fits fewer panels than one set in the room the
    items leave, and the reader sees no difference, the items being set to the edges either
    way;
  - **pairs chosen by Gumption, by name or by width:** (d)(8) names the pairs by their order,
    which is the panel's.
- **The samples with voluntary provisions, for infants and for young children are the
  vertical display** (added 2026-12-24): what sets them apart is what the panel says, its
  voluntary nutrients, the daily values (j)(5)(ii)(A) leaves off for infants, the
  children's "1,000 calories". So Gumption draws them as the vertical display, and refuses
  only a footnote on a panel for infants, which (j)(5)(ii)(A) says it "shall not include",
  as the linear display refuses a Daily Value heading. The calories per gram wrap as that
  sample wraps them, rather than being refused when wider than a line. Ruled out:
  - **refusing a children's panel without its footnote:** (j)(5)(iii) asks for one, but
    (d)(9) lets a food that may be called "calorie free" leave it off, and whether that
    holds for children's foods is not Gumption's to settle;
  - **checking which daily values an infants' panel has:** what a panel says is Larder's
    (D3), as with checking which nutrients appear, below;
  - **the calories per gram broken after their colon and spread across the panel, as the
    sample sets them:** it reads a structure into the panel's one line of text; wrapping
    it as the footnote wraps keeps the words as written.
- **The bars, hairlines and box are the design's** (`panelGraphics`, no default), since the
  law gives none of them a thickness. `fda-appendix-b` takes Appendix B to Part 101's: 7 and
  3 point bars, 1/4 point hairlines, a 1/2 point box within 3 points of the type, and 2
  points between type and rules, 1 in the footnote. Each is drawn in whole dots and at
  least one, so a 1/4 point hairline, 0.7 of a dot at 203 dpi, prints as one dot, not none.
- **A panel that does not fit its element is refused**, saying the height or width it needs.
  A product with no panel is refused on the element; a condition hides it for products
  that need none.
- **Why:**
  - The research found no generator, scale or open-source library documented as checking
    101.9's sizes at the size printed. FDA "has not provided label templates" and does not
    plan to ([FDA](https://www.fda.gov/food/labeling-nutrition/industry-resources-changes-nutrition-facts-label));
    its Appendix B is a recommendation and two pictures
    ([CFR 2025](https://www.govinfo.gov/content/pkg/CFR-2025-title21-vol2/pdf/CFR-2025-title21-vol2-part101-appB.pdf)).
    One scale's manual says it "will simply print the information that is entered ...
    without doing a 'validity check' of any type"
    ([Mettler Toledo](https://www.mt.com/mt_ext_files/Editorial/Generic/1/REM_UG__Editorial-Generic_1170941706983_files/64056470_R03_STM_UG_E.pdf)).
  - **Text, not numbers.** Hobart and Rice Lake each moved their scales' nutrition fields
    from numbers to text, which can hold "<1g", "%" and "Varies"
    ([Rice Lake](https://www.ricelake.com/media/ieved5gs/2020_nutrition_details-conversion_procedure_31march20.pdf)).
    GS1's data pool sends a number with a precision code, and has no code for "not a
    significant source" and no trailing zero.
  - **Gumption never rounds.** 101.9(d)(7)(ii) lets a percent Daily Value come from the
    declared amount or the amount before rounding, so a printer working it out again can
    lawfully disagree with the database that decided it.
- **Ruled out:**
  - **a picture of the panel, scaled to the element**, as generators export and libraries
    draw: scaled down, its type falls under 101.9's sizes with nothing to say so;
  - **choosing the display from the label's size:** the law measures the package, not the
    label;
  - **figures as numbers, rounded and worded by Gumption:** two programs rounding is two
    answers, and the wording ("about", "<", "% DV") is the database's (D3);
  - **101.9's point sizes in place of the 1/16" floor:** the regulation's text applies the
    floor to the panel, and printing larger meets both;
  - **Appendix B as a silent default:** it is a recommendation, and what the law leaves to
    the labeler is the design's to name, as fonts are (D4);
  - **checking which nutrients appear:** what a panel says is Larder's (D3); Gumption checks
    only that each part it draws is there and is one line of readable text;
  - **Gumption adding "DV" to a linear panel's daily values:** it is a word, and the panel's
    maker's (D3);
  - **a dual-column panel as one whole panel for each column, joined by Gumption:** the
    join would match lines by their printed names, and decide what the panel says;
  - **every panel's lines as lists of values, one-long in a single column:** it changes the
    shape every panel so far is written in, for nothing a single column draws;
  - **printing "Amount per serving" over a dual-column panel:** (d)(4) does not ask for it
    there, and its samples have no place for it; a panel that has one is refused rather than
    left to print somewhere a reader would not look for it;
  - **one "per serving" under "Calories" in the tabular dual columns,** as the single
    tabular display has: the sample sets each column's own under its figure, "per serving"
    and "per container", so the basis is the column's, and the panel's is refused there;
  - **the tabular dual columns' footnote to the right, as the single tabular display may
    set it:** the sample sets it beneath, and the panel already needs about 7.4" of width in
    Arial at the 1/16" floor;
  - **the maker writing a linear panel's commas and parentheses into its parts:** they
    depend on what comes before and after a part, and on Added Sugars' place in Total
    Sugars' parentheses, so a part's text would change with its neighbours;
  - **abbreviating a name to make a panel fit**, such as "Total Carbohydrate" to "Total
    Carb.": 101.9(j)(13)(ii)(B) allows it, but a word is the panel's maker's to choose. (Larder
    leaves the short forms to Gumption, so its panels have them where D85 says.) At
    the 1/16" floor a tabular panel in Arial needs about 5.3" of width and with the
    abbreviations in Arial Narrow about 4.4", so a site that needs them writes them in.
- **The Design screen starts a panel with its field and both faces, and no graphics**
  (added 2026-12-24). The field is `facts.panel`, a facts table's `panel` column, and the
  faces Gumption's own, as a new text's face is, for the designer to change. The bold face
  comes with the panel, where a text gets one only when asked (D21): every panel prints
  bold, and one without the face is refused. The graphics stay unchosen, and the screen
  says why, since their thickness is what the law leaves to the design.
- **Ruled out for the screen:**
  - **Appendix B chosen for a new panel:** a default by another name, for what the design
    must name;
  - **a made-up panel in the stand-in product the preview draws while none is chosen:** a
    test print draws the same stand-in, and would carry figures no one wrote.
- **The starter shows a panel** (added 2026-12-24): its made-up foods carry made-up
  panels, rounded as 101.9(c) rounds, in a `panel` column of the sample item list, and its
  `nutrition-4x6` design prints them on a back label, beside the name, ingredients and
  packer line, so anyone trying Gumption sees a panel without data of their own. Ruled out:
  - **a sample facts table:** the guided setup would wire a facts source for the sample
    alone, and the sample's columns are named for the fields the designs read, so they
    need no mapping;
  - **the panel on the 4 x 6 product label:** a vertical panel in Noto Sans needs about
    5.3" of its 6", leaving no room for the net weight, price and barcode.
- **A nutrient's line too wide for the panel wraps, in the vertical display** (added
  2026-12-24), as the sample with voluntary provisions wraps "Folate 200mcg DFE (120mcg
  folic acid)": its daily value on the first line, the rest one indent further in, where
  the sample starts it, with no hairline between, and a parenthesis kept on one line where
  it fits one, as the sample keeps the folic acid. A line with a word too wide for its
  line is refused, and says the width that fits it. Ruled out:
  - **filling each line as full as it goes:** it breaks inside the parenthesis, "(120mcg
    folic" over "acid)", where the sample breaks before it;
  - **refusing the line, as before:** the sample wraps it, and a panel refused for one
    long voluntary nutrient must otherwise be made wider than its other lines need;
  - **wrapping in the other displays:** the tabular and dual-column displays set the
    amounts in columns of their own, and the side-by-side's pairs and the linear paragraph
    have their own refusals; none of their samples wraps a nutrient.
- **The calories per gram may be in columns** (added 2026-12-24), as (d)(10) allows,
  "horizontally" or "vertically in columns": the nutrients' names in one column and their
  figures in the next, a line each, under "Calories per gram:". Which way is the panel's
  to say, by giving the lines (`caloriesPerGramLines`). FDA draws none: all 16 pictures in
  the [1993 rule](https://www.foodrisk.org/resources/sendFile/88) that wrote the words, and
  101.9's samples today, set them horizontally or leave them out, and the rule's text does
  not explain the words. (d)(8) uses them of the vitamins and minerals, which are "arrayed
  vertically", one under another with the figures in a column, "or may be listed
  horizontally", so they are read the same here. Ruled out:
  - **each name over its figure, three columns across:** it is horizontal in (d)(8)'s
    sense;
  - **the figures at the panel's right edge, as the daily values are:** a figure there
    reads as a percent Daily Value, and is far from its name in a wide panel;
  - **taking the one line of text apart into columns:** it reads a structure into words,
    as with breaking it after its colon, above;
  - **the design choosing:** a design prints every product's panel, and could set only
    those that came with lines.
- **Reopen when:** FDA says 101.9's point sizes govern inside the panel in place of 101.2(c);
  or Larder settles the contract differently, which the panel's `format` will say.

## D23. A setting Gumption does not know is said, and kept

*Decided 2026-12-24 by Tyler Vigario, who said to go on with the warning after
`includeAny` (D17) showed that an older Gumption would pass over it unseen. That a save
also took such a setting away was found while building the warning, and shown by a test.*

A site's files outlive the Gumption that reads them. A name in one that Gumption does not
know is a slip, such as `inclde`, or a newer Gumption's setting, on a shared site whose
stations are not all updated yet. Until now either was passed over without a word, and a
save of that station or design, written whole from what was read, took it out of the file:
one older computer renaming a station would have undone a filter for every store.

- **It is said:** a warning wherever the configuration's problems are listed, with the
  file, the place, and the nearest setting Gumption knows, where one is a letter or two
  away.
- **It is kept:** what was read is written back, in every part of a station, a design, a
  label size and a computer's own settings. `gumption.jsonc` is never rewritten whole
  (D14), so it kept them already.
- **`$schema` is passed over:** editors write it to name a file's schema.
- **Why a warning and not an error:** an error stops the station printing, and stops a
  shared site from installing. A slip in a colour's name is no reason for either, nor is a
  new setting that changes nothing at that station; and a file with a stray name in it,
  which loads today, would stop a counter on the day it was updated.

Research, from each project's own documentation, read on 2026-12-24:
- **Warn, and go on:** Cargo warns of an unused key in its manifest "to assist in
  detecting typos and such"
  ([The Manifest Format](https://doc.rust-lang.org/cargo/reference/manifest.html)).
  Kubernetes' API server can ignore an unknown field, warn of it or refuse the request,
  and warns unless asked otherwise
  ([Kubernetes API Concepts](https://kubernetes.io/docs/reference/using-api/api-concepts/)).
- **Keep what is not known:** Protocol Buffers' own example is an old program reading what
  a new one wrote, and its messages "preserve unknown fields and include them during
  parsing and in the serialized output"
  ([Language Guide](https://protobuf.dev/programming-guides/proto3/)).

Ruled out:
- **a list of settings in each class** for what it does not know: one forgotten in a new
  class would lose settings again. It is given to every type in one place
  (`UnknownSettings`), and a test looks at each.
- **taking a slip for what it probably meant:** a guess at a site's intent, in a file
  another person may read differently.
- **a site saying which Gumption it needs**, refused by an older one: not before 1.0 (D33).
- **Reopen when:** 1.0 is made, with D33.

## D24. The words beside a food's date are held to the states a station names

*Built 2026-12-24, picked by research into what to build next. Tyler Vigario had asked
that every change be researched at length first; merging it is his yes.*

Since 2026-07-01 California fixes the words a food label may print beside a quality or
safety date, and forbids "sell by". New York has signed a law like it. A design that
prints "Best by" was right for years, and most food so labeled may no longer be sold in
California, while nothing on the label looks wrong. Gumption prints that date
(`{bestBy}`), so it can tell.

- **The words stay the design's text (D4), and are checked.** Under a state's law a
  label with other words is refused, naming the words to use.
- **Which states is a station's setting with no default** (`dateLabelLaws`). The laws
  follow where food is sold, which a store's address does not settle. While it is unset
  the labels print as before and the configuration warns, since most states have no such
  law known here.
- **Quality or safety is the labeler's judgement.** Gumption cannot tell which a date
  is, and says only whether the words are ones the law has.
- **What a product is, where a law treats it differently, is the labeler's to say**,
  product by product (`dateException`), as with `countAlone` (D19). Neither law says how
  small is "too small", so no size is assumed.
- **A label for several states takes the words all of them have.** California also
  allows "Best if Used by"; New York allows only "BEST if Used by".
- **A law signed and not started is a finding, not a refusal**, by the pack date, which
  Gumption takes for the day the food was made, as the laws count from. That is the day
  of printing unless staff chose another (D25).
- **A date is never left off unsaid.** A `shelfLifeDays` that is not a number dropped
  its line silently; it is refused now, and a product with none is reported.

Read directly on 2026-12-24:
- California Food and Agricultural Code
  [82001](https://leginfo.legislature.ca.gov/faces/codes_displaySection.xhtml?lawCode=FAC&sectionNum=82001),
  as amended in effect 2026-09-18, and 82000, in the state's published code. The
  definition of a beverage it points to, Public Resources Code 14504, was not read.
- New York's section 214-p of the Agriculture and Markets Law, as its bill,
  [S7618-B/A7291-B](https://www.nysenate.gov/legislation/bills/2025/S7618/amendment/B).
  Law firms report that an amendment is agreed, on supplements and the starting day; it
  was not found.
- Federal law: 9 CFR 317.8(b)(32) lets meat carry a "packing", "sell by" or "use before"
  date with a phrase saying which. FDA and USDA
  [recommend](https://www.federalregister.gov/documents/2024/12/04/2024-27810/food-date-labeling)
  "Best if Used By" to every food maker and do not require it. A bill to set one wording
  for every state,
  [H.R. 4987](https://www.govinfo.gov/content/pkg/BILLS-119hr4987ih/html/BILLS-119hr4987ih.htm),
  is not law.
- Searches found no third state with such a law. That is not proof there is none, so the
  setting says which laws Gumption holds, not that other states have none.
- Two scale makers' manuals name the date for the shopkeeper, "Sell By Date" and "best
  before date". No label program found says that it checks the words; the search was not
  exhaustive.

**Not settled: a packing date by itself.** California names "packed on" only to let a
grocery store print it on food prepared or repackaged there, beside a quality or safety
date. Whether "Packed 12/24/2026" alone on other food is a date label at all, the
section does not say. Gumption does not judge it: Stations says what the law names,
where the state is chosen.

Ruled out:
- **a placeholder that writes the words**, such as `{dateLabel:quality}`, as
  `{netQuantity}` writes its statement: a net quantity is worked out from figures, while
  these are fixed words the law gives a choice of. Checking serves designs already made,
  and a caption in an element of its own;
- **every state the food is sold in**, as one setting for all state rules: another law
  may turn on more than the place, as Proposition 65 does on the size of the business;
- **refusing until the setting is made:** an update would stop labels in states with no
  such law;
- **changing the words to the right ones:** "Best by" may have been meant for either
  kind;
- **looking for any date words in any text:** directions such as "use by the spoonful"
  are not dates. "Sell by" is the exception, because the laws forbid the phrase itself.
- **Reopen when:** New York's amendment passes, another state or Congress sets words, or
  California says whether a packing date is a date label.

## D25. A label is dated today, unless the station lets staff choose another day

*Built 2026-12-24, picked by research into what small packers ask label software for.
Tyler Vigario had asked that every change be researched at length first; merging it is
his yes.*

Food is not always labeled the day it is packed: a batch made in the evening is labeled
in the morning, and labels are printed the evening before. Gumption dated every label the
day it printed, so its packing date was wrong for either, and its best-by date with it.

- **A station's setting, and none unless set** (`packDaysBack`, `packDaysAhead`). Whether
  staff may change a date, and how far, is the business's to say. Without it, labels are
  dated today, as before.
- **The day is chosen, not the best-by date.** The best-by date follows from it, and so
  do the laws on that date's words (D24).
- **It lasts for the batch.** It stays from product to product, since a day's packing is
  many products, and goes when the day turns.
- **It is said in two places while it is not today:** the list, and Print, which changes
  colour and names the day. A mode left on unseen is how labels would go out misdated.
- **What prints is what is shown, past midnight too.** The day turning dates labels today
  again and says so. If Print is pressed before the screen has caught up, it prints
  nothing and shows the label first.
- **A best-by date already past is refused**, as it is most likely the wrong day chosen.
- **The print log says the day**, in a column of its own, `packed`.

A station left on past midnight showed yesterday's date in its preview and printed
today's. The preview now follows the day.

Read directly on 2026-12-24:
- A food is misbranded if its labeling is "false or misleading in any particular"
  ([21 U.S.C. 343(a)(1)](https://www.law.cornell.edu/uscode/text/21/343)). Poultry's
  container is marked with "the date of packing"
  ([9 CFR 381.126(a)](https://www.law.cornell.edu/cfr/text/9/381.126)). Which day that is,
  the labeler knows and Gumption does not, so Stations says the day must be the one the
  food is packed on. USDA's own page on dating refused the request and was not read.
- Manuals of label printers and scales. Rice Lake's WPL-3000 scale has a key to
  "temporarily change the current date, allowing labels to be produced ahead of time".
  Avery Dennison's Prep lets staff edit the date where an administrator allows it, keeps
  it as "the new default data", and takes no expiration date in the past. i.Print takes
  an "Original Label Date" no later than today, treats it as today's on the label, and
  turns its title red meanwhile. Neither the scale's nor i.Print's says when a changed
  date goes back.
- On the board where users of Jolt, a food-labeling program, ask for features, the most
  voted is mostly this: the original date on a label made later.
- A US Census Bureau working paper (RSM2026-08), by its abstract: for near dates people
  did better with a calendar than by typing, most of all when the weekday matters.
  Nielsen Norman Group advises at least two signs of which mode a screen is in.

Ruled out:
- **any day, always**: it would let every station misdate a label from the day it updated;
- **back to today after each print, or each product**: a batch of ten products would need
  the day chosen ten times, and one forgotten is misdated the other way;
- **back to today after some minutes**: how many is a guess, and it could change under a
  hand reaching for Print;
- **a calendar**: the days are few, and a list with each one's weekday gives what the
  calendar was better for, in rows a finger can hit;
- **typing the date**: slower by the Bureau's study, and 12/11 reads two ways;
- **the settings PIN for each change**: whoever labels would need the PIN that guards the
  printer. The setting is behind it instead;
- **a warning line over Print**: at 800 x 552 it took the number keys under 48 px. On the
  button, it takes no room.
- **Reopen when:** a business needs a label for food past its best-by date, a hold on
  which day each product may have, or more days than a list is good for.

## D26. A design asks at the counter for what no list can hold

*Built 2026-12-25, picked by the same research as D25. Tyler Vigario had asked that every
change be researched at length first; merging it is his yes.*

A supplier's lot, or the second batch of a day, is known only to whoever is packing.
`{packDate:yyjjj}` makes a code of the day and no more, so such a label was finished by
hand.

- **The question is written in the design's text** (D4), where its answer prints:
  `{ask:Lot code}`. Any words, any number of questions, in a text, a barcode or a `when`.
  A lot code is not a thing of its own: what a business asks is its own to say.
- **An answer is required unless the question says "(optional)".** A label with its lot
  left off looks finished, so that has to be asked for. Staff see the same word.
- **An answer is for one product and one day.** It stays from print to print, is cleared
  with either, and is on screen as long as it stands.
- **The print log keeps it** (`entered`), since a lot is only of use if it can be looked up.
- **The checks run without answers.** They hold the rest of the label to its rules, and an
  answer that does not fit is refused at the counter.

Read directly on 2026-12-25:
- Rules. A dressed poultry container carries "a lot number"
  ([9 CFR 381.126(b)](https://www.law.cornell.edu/cfr/text/9/381.126)), and FDA's recall
  guidance asks for "sufficient coding of regulated products to make possible positive lot
  identification" ([21 CFR 7.59(b)](https://www.law.cornell.edu/cfr/text/21/7.59)). No rule
  was found that every packaged food carry a lot code, nor one on its form, so Gumption
  requires none and checks none. Low-acid canned food's own rules were not read.
  Canada's food agency
  [explains](https://inspection.canada.ca/en/food-safety-industry/traceability/lot-code)
  how a lot drawn narrowly keeps a recall small.
- Label programs. ZebraDesigner 3's manual has a prompt text and "Value required", without
  which "printing cannot start". Avery Dennison's Prep has fields that are operator
  entered, and required ones that "may not be blank". Jolt asks when printing and says a
  label left unanswered "will not print correctly". NCCO's asks for a lot code in the
  print preview.
- A scale. Mettler Toledo's UC Evo shows the lot last used, and staff touch Apply to use
  it or key another.

Ruled out:
- **the last lot offered again**, as that scale does: one tap accepts the wrong one, and
  nothing on the label looks wrong. Typing it again is the cost;
- **one answer for every product until changed**, handy for a shift: the same risk, more
  often. A business's own day code needs no asking (`{packDate:yyjjj}`);
- **a list of questions kept beside the design**, each named in its text: two places to
  keep in step, and a screen to edit the second;
- **a window that asks after Print is pressed**, as ZebraDesigner does: the answer would
  not be in the preview that is checked before printing;
- **checking what is typed**, by length or pattern: no rule gives a form, and a wrong lot of
  the right shape passes anyway.
- **Reopen when:** a business needs one answer to hold for many products, a lot must come
  from a barcode that holds more than the lot, or answers must be chosen from a list.

## D27. A label is printed again by filling the screen from the print log

*Built 2026-12-25, picked by the same research as D25. Tyler Vigario had asked that every
change be researched at length first; merging it is his yes.*

A label is lost, or more of yesterday's batch is packed. With a day to choose (D25) and a
lot to enter (D26), printing it again meant remembering both and typing them alike.

- **The print log is what is read.** It has the product, design, day and what was entered,
  so nothing is kept twice.
- **Choosing a label fills the station screen and prints nothing.** It is looked at, and
  held to every check, as a first print is.
- **It is today's label, not a copy.** The price, the statements and the design are as they
  now are. A corrected allergen statement has to be on a label printed after it was
  corrected, and the preview shows what will print.
- **What cannot be the same is refused, not altered.** Dated today instead, or in another
  design, it would look right and be wrong. So a day the station may not choose stays
  closed here too: this is no way round `packDaysBack`.
- **A best-by date never comes out later than the first.** It is worked out from today's
  shelf life, so the print log now keeps the date printed (`bestby`) to hold it to. An
  earlier one may print.
- **It is in the menu, first, with no PIN.** It is the counter's work, but seldom enough
  not to take room from the products.

Read directly on 2026-12-25:
- Virginia Code 3.2-5127: when dated food is repackaged, "the replacement label shall bear
  the original date by which the food is to be sold or an earlier date". North Carolina's
  G.S. 106-130(15) says the same of meat, poultry and seafood. Both are about food
  relabeled; holding a lost label's replacement to them is Gumption's reading.
- 21 CFR 1.1320(b), for foods on the FDA's traceability list: "you must not establish a new
  traceability lot code" for activities other than those it names. So the lot comes back
  as it was entered.
- On Jolt's public board "Reprinting labels from history" is the most asked for. Its
  comments want the first label's date: without it "either we write it by hand ... or we
  are keeping inaccurate logs, which is dangerous".
- An add-on for Microsoft's Dynamics 365, for damaged labels: a reprint has "the same
  information as the original one", and its layout "cannot be changed". It asks for a
  reason and keeps a log of reprints.
- BarTender's Reprint Console is a program of its own, over a database of what printed.
  NiceLabel 10 dropped reprinting from its local log and has it only with a server.
- DayMark's MenuPilot asks for the earlier date and time. Avery Dennison's Prep prints "the
  original prep and expiration date" again. NCCO's history lists what printed, and its page
  says nothing of printing from it.

Ruled out:
- **printing the picture that was sent**, kept beside the log: an exact copy, of
  statements that may since have been corrected, and a store of pictures to look after;
- **printing at a tap on the list**: no look at the label, and the wrong row is one row away;
- **offering the same number again**: a lost label is one, and forty by mistake is stock
  thrown away. The list says how many there were;
- **asking for a reason:** no rule was found that wants one on a food label's reprint, and
  a question that has to be answered gets any answer. The log has a row for each print.
- **Reopen when:** more than the last 200 need finding, by product or by lot, or a business
  has to tell a reprint from a first print.

## D28. Several products print as a run, built on the station screen

*Built 2026-12-25, picked by the same research as D25. Tyler Vigario had asked that every
change be researched at length first; merging it is his yes.*

A morning's packing is several products. Each was chosen, printed and waited for in turn.

- **Labels are added from the station screen**, once previewed, so what is in a run has
  been looked at, and a day, a design or a lot is chosen as it always is. Shelf tags for
  changed prices are the one exception (D29).
- **Nothing on the station screen prints while a run is made.** One button that sometimes
  printed would be pressed by habit. How a product is put in the run was changed by D52: it
  is ticked in the list, where before a run was begun from the menu and Print became Add to
  run.
- **One roll at a time.** A printer holds one size of label, and Gumption cannot tell which.
- **All are checked first**, so what can be known does not stop a run in the middle.
- **A refusal stops the run and keeps the rest.** Going on past it would leave a gap in the
  strip nobody was told of; starting over would print the first products twice.
- **One product may be printed alone.** The wrong label on a food is how an allergen goes
  undeclared, and a strip of several products makes that easier to do. How a business keeps
  them apart is its own; Gumption gives it both ways.

Read directly on 2026-12-25:
- DateCodeGenie's prep lists print "with the touch of a button", their labels "must use the
  same label size or else the labels won't print", and changes made while printing "will
  change the current print job only".
- DayMark's MenuPilot keeps named batches, each with Print, Stop Print and Add Item.
- Square sellers on doing it one at a time: "When I have 5 labels, it's no biggie but when I
  have 50, 100, or more labels to print, it's a horrible user experience".
- 21 CFR 117.135(c)(2)(ii): food allergen controls include those for "labeling the finished
  food".
- None of the products' pages read says what becomes of a run that stops partway.

Ruled out:
- **a list with a quantity beside every product, to type into**: quicker, but nothing is
  looked at, and it has no place for a lot or a day. D52's ticks show each label as it is
  ticked, and its quantity is entered on the screen that shows it;
- **refusing a second size**, as DateCodeGenie does: it is a second press of Print;
- **a Stop button**: a run goes to the printer faster than it could be pressed. What is then
  waiting is Windows' or the printer's to cancel;
- **a blank label between products:** it costs stock on every run, and nobody has asked.

Runs saved by name came next (D40), and then a run filled from a file (D42).
- **Reopen when:** labels from a run end up on the wrong
  product.

## D29. A changed price is one that differs from the last tag printed

*Built 2026-12-25, picked by the same research as D25. Tyler Vigario had asked that every
change be researched at length first; merging it is his yes.*

Prices change at the register, and the tags that are now wrong have to be found.

- **The price list is compared with the last tag printed**, which the print log now keeps
  (`price`), and not with the list as it was. A price that went up and came back needs no
  tag, and one that changed a month ago with no tag printed still does.
- **The list is read again as the window opens**, and the window says how old its prices are
  (added the same day). The station reads it every ten minutes, which is long enough to print
  the price just replaced for someone who came because it changed. For an exported file it
  says when that was written, since reading an old export again makes it no newer.
- **What is not known is said.** A product with no tag in the log is counted on the window,
  not passed over as right.
- **Staff may say the tags already up are right.** Otherwise a shop would have to print a
  tag for every product before a change could be noticed. It is their word, so it is asked,
  and the log's row says it was counted and not printed.
- **A shelf tag is known by what it prints**: a price, and no day or anything entered. A
  food's own label with a price is for that day's packing, and is not listed.
- **They print as a run**, checked and one roll at a time (D28), without each being previewed
  first. It is a design printed before for that product, and a hundred previews would be
  tapped through and not looked at.

Read directly on 2026-12-25:
- California Business and Professions Code 12024.2(a)(2): it is unlawful to charge more than
  "the lowest price posted on the commodity itself or on a shelf tag". So the tag left up
  after a price rises is the one that costs a store.
- NIST Handbook 130 (2027), Examination Procedure for Price Verification, V-2.14 and V-2.16:
  a price misrepresented is one that differs from "the item, shelf label, or sign".
- A Label Queue module for Odoo keeps "the price that went on the last label printed", and
  on being switched on takes the price list as it stands "rather than asking the shop to
  reprint its whole catalogue".
- Labelmend, for Shopify: "When a price changes, the item lands on a reprint list".
- BarTender's automation has a setting "to reload databases just before the job is printed".
- Microsoft's Retail essentials makes shelf labels "when the price or comparison price of a
  product has changed in a store".

Ruled out:
- **comparing the list with the copy before it**: the list is read every few minutes, so the
  copy before is not what is on the shelf;
- **counting every tag as right from the start**, as the Odoo module does: a wrong tag would
  then be hidden with nobody asked;
- **refusing to compare while the list cannot be read**: the station prints labels from its
  copy then too, for as long as its limit allows, and a tag wrong since last week is still
  worth finding;
- **reading the list again before every print**: with the register away, each label would
  wait for it to time out;
- **printing them by itself when a price changes:** a tag has to be carried to the shelf, and
  the printer may hold another roll;
- **comparing everything a tag prints:** a reworded name would list a tag as wrong, and the
  log would have to keep every tag's text.
- **Reopen when:** a site's tags print a sale or unit price from another field, or two
  stations print tags for one shelf.

## D30. A package's weight is typed from the scale, and the scale is not connected

*Built 2026-12-25, next in the research done for D25. Tyler Vigario had asked that every
change be researched at length first; merging it is his yes.*

A product cut, sliced or filled by eye has a weight only once it is packed, and Gumption
could not label it.

- **Staff type the net weight the scale shows.** The scale stays the weighing instrument,
  approved and tested as one, and shows the final quantity before Gumption has it.
- **A weight has its point and two places, or is refused.** Typed for 1.53, `153` and `15.3`
  are the slips that overcharge most.
- **The number pad types the weight**, its digits from the right, as a register's do: the
  quantity is always one, and with no point to key there is none to leave out.
- **A weight is for one label.** One prints at a time and the weight is then cleared: left
  there, the last package's would go on the next with nothing looking wrong.
- **The product says it is `weighed`, and what its price is for** (`pricePer`), rather than
  either being guessed from a missing weight or a unit of measure.
- **Whether to print "MAN WT" is the design's to say, and has no default.** The rule and its
  reach are not settled (below), so the labeler asks and answers.
- **The total is rounded to the nearest cent, a half cent to the even one**: Handbook 44's
  G-S.5.5, and the general rule for rounding in its Appendix A, 10.2(d). That the general
  rule is meant for money is this decision's reading.

Read directly on 2026-12-25:
- [21 CFR 101.7(j)(2) and (m)(5)](https://www.law.cornell.edu/cfr/text/21/101.7): a random
  package "may" be in pounds and decimals to two places, and at 1 lb or under "in lieu of
  ounces".
- [21 CFR 1.24(a)(2)](https://www.law.cornell.edu/cfr/text/21/1.24): one "bearing labels
  declaring net weight, price per pound ... and total price" is exempt from 101.7's "type
  size, dual declaration, and placement requirements". Gumption's floor for letters holds
  for these labels all the same.
- NIST Handbook 130 (2027), IV-A6.16: such a package bears "the net weight; unit price; and
  the total price". California's guide to labels says the same.
- NIST Handbook 44 (2026, and the same in 2027), 2.20. S.1.12: typed weights "except those on
  labels generated for packages of standard weights, shall identify the weight value as a
  manual weight entry". UR.3.10 permits typing one where "an item is pre-weighed on a legal
  for trade scale and marked with the correct net weight". Both are written for scales and
  what is joined to them. NIST held a
  [session](https://www.nist.gov/news-events/events/2024/06/owm-info-hour-manual-weight-entries)
  in 2024 on the "conflict between the specification and the user requirement" here.
- What needs approval. NTEP evaluates "all equipment to the point of the first indicated or
  recorded representation of the final quantity", as its software sector's 2008 report quotes
  its policy. California's Business and Professions Code 12500(a) counts any "accessory used
  or connected" with a scale, and its
  [notice D-01-5](https://www.cdfa.ca.gov/dms/notices/devices/2001/D-01-5.pdf) requires
  approval of "software and computers interfaced to weighing devices, which compute rates",
  there for parcel scales.
  Section 12500(e) leaves out weighing done in "preparing for market", unless in front of the
  customer. Certificate 26-063 is one such program's, a register's.

Not found: a rule or a ruling on a program that is not connected and prices a weight typed
into it. That it needs no approval is this decision's reading, not a finding.

Ruled out:
- **reading the scale**, as BarTender can: it ends typing mistakes, and makes Gumption part
  of a weighing system that needs approval in some states, version by version;
- **taking 1.5 for 1.50**: a scale shows both places, and the shorter form is also what a
  slipped point leaves;
- **several labels at one weight**, for a lid and a base: also how one package's weight goes
  on another;
- **rounding a weight in more places**: which way is the labeler's (D4), so staff are told to
  leave the rest off, which never overstates;
- **a price per pound worked out for a product priced each**: rounded to the cent, it need
  not give the price back.
- **Reopen when:** a weights and measures office says how it reads a typed weight here, a
  site needs its scale read and will see to the approval. A price for the register to scan
  came next (D31).

## D31. A price in a barcode is written as the register reads it

*Built 2026-12-25, next after D30, whose packages a cashier had to key. Tyler Vigario had
asked that every change be researched at length first; merging it is his yes.*

- **The design writes the digits, and `{barcodePrice}` is only the price.** Data was already
  text with fields in it, so any code, prefix and filler can go around the price.
- **How many digits has no default.** A register set for five digits and given four reads
  the digit before them as part of the price: one maker's guide has a $5.00 item scan as
  $75.00.
- **The data must come to 11 digits, or 12 for an EAN-13.** Twelve digits are otherwise a
  UPC-A with its check digit, which one time in ten a code a digit too long passes for.
- **It begins with 2, or 02 in an EAN-13**: the prefixes GS1 keeps for this. Any other is a
  number some company may own.
- **A price that does not fit is refused**, and so is a real weight that comes to $0.00.
- **`{barcodeDigits}` prints the number**, since the check digit is worked out as it is drawn
  and no design can write it.
- **It is no shelf tag** (D29): it goes on a package, and a new price does not reprint it.

Read directly on 2026-12-25:
- [GS1 General Specifications](https://ref.gs1.org/standards/genspecs/) 26.0. 2.1.12.2: the
  structures, GS1 US's first, "02", item reference, price verifier digit and four price
  digits; a verifier "SHOULD be used"; weight "only if local weights and measures
  regulations permit". 7.9.3 and 7.9.4: that digit, whose worked examples are tests here.
  5.2.5: "All the encoded digits ... SHALL be shown". 5.12.3.1: the sizes.
- Registers' and scales' own guides, which agree on a 2 and mostly on a five-digit code, and
  differ on the rest:
  [Toast](https://support.toasttab.com/en/article/Configure-Embedded-Barcodes) (four and a
  check digit, or five), [Square](https://squareup.com/help/us/en/article/7419) (five only),
  [IT Retail](https://knowledge.itretail.com/article/variable-weight-labels) (five),
  [RetailEdge](https://www.retailedge.com/help/random_weight_type_2_upc_items.htm) (four in a
  UPC-A, five in an EAN-13), and RMH, Store Tender, Ability and PHP Point Of Sale.
  [Rice Lake](https://www.ricelake.com/media/xa0nhect/tb_determining_barcode_formats.pdf), of
  Ishida's scales: four common layouts, and no barcode at all at $100.00 or more with four
  digits. [Vori](https://help.vori.com/manage-type-2-upcs-for-items-over-100): the $75.00.
- NIST Handbook 130 (2027), its price verification procedure: an inspector scans such labels
  to see that "the total price and identity on the label are accurately read".

Ruled out:
- **a list of registers to choose from**: a store sets its own register, so a name would not
  say which layout it reads, and the list would go stale;
- **the weight in the barcode**: each register here whose guide takes a weight takes a price
  too, and from a weight it may work out another total than the label's;
- **printing the label without its barcode over $99.99**, as Ishida's scales do: nothing
  would tell staff it is missing, and a design without one is a tap away;
- **a symbology other than UPC-A and EAN-13**: the standard gives these numbers to no other;
- **checking the bars' size** here: it holds for every UPC-A, not only these (D34).
- **Reopen when:** a register reads a layout this cannot write, a site has to put the weight
  in, or packages over $99.99 are common at one whose register reads four digits.

## D32. A product list can be an Excel workbook, read as it shows and never guessed at

*Built 2026-12-25, next after D31, as the data model had listed. Tyler Vigario had asked that
every change be researched at length first; merging it is his yes.*

A shop with no register export keeps its list in a spreadsheet, and "save it as CSV" is a
step to forget: the label then has last week's price.

- **Values read as the sheet shows them, written plainly.** Someone checks the price they
  see. $7.99 on the screen may be 7.989 in the file, and 001042 is 1042 with a format.
- **A date is always `2026-12-25`.** Excel's short date shows differently on each computer,
  and the file does not say how.
- **What cannot be told is said, cell by cell, and its label refused** (D4): an error, a
  formula with no result, digits Excel has lost. A column the station needs in which nothing
  reads is a list that is not whole.
- **The sheet is never guessed** when more than one has anything on it.
- **It is a kind of its own, `"excel"`**, though the file's name would tell. An earlier
  Gumption refuses a kind it does not know, so a station following a shared site keeps the
  setup it has. Run on a copy, 0.4.2 did refuse it; given only the workbook's path, it loaded
  the site and found no products.
- **Gumption reads the file itself**, with .NET's zip and XML and no new dependency, and
  checks each part's checksum: .NET 10's `ZipArchive` does not, and a workbook with one byte
  changed read $8.99 for $5.99 without an error.

Read directly on 2026-12-25:
- [ECMA-376](https://ecma-international.org/publications-and-standards/standards/ecma-376/),
  Part 1: cell types, a formula's stored result, number formats, the two date systems and
  hidden sheets.
- Microsoft: [CSV](https://support.microsoft.com/excel/excel-formatting-and-features-that-are-not-transferred-to-other-file-formats)
  "saves only the text and values as they are displayed in cells of the active worksheet",
  so a workbook read as shown is the list its CSV would be;
  [leading zeros and large numbers](https://support.microsoft.com/en-us/excel/keeping-leading-zeros-and-large-numbers),
  with 15 digits kept; Excel for the web
  [gives long numbers the Scientific format](https://support.microsoft.com/en-US/Excel/format-numbers-to-keep-leading-zeros-in-excel-for-the-web);
  and [how Excel saves](https://support.microsoft.com/excel/description-of-the-way-that-excel-saves-files):
  a new file, the old one deleted, the new one renamed. So Gumption holds the file only while
  it copies it into memory, and lets it be deleted meanwhile.
- BarTender's support, on what guessing does: a column of mixed values
  [missing or wrong](https://support.seagullsoftware.com/hc/en-us/articles/360055777774-Database-Records-Do-Not-Match-or-Missing-Data-With-Excel-Database),
  and [long numbers in scientific notation](https://support.seagullsoftware.com/hc/en-us/articles/360009044014-My-number-is-being-formatted-into-scientific-notation-How-do-I-fix-it-in-Excel-and-then-BarTender).
- The source of ExcelDataReader 3.9.0 and ExcelNumberFormat 1.1.0, both MIT.

Second-hand: that Excel holds an open workbook for writing, so a reader must allow that,
comes from developers' forums. LibreOffice does, tried here. What was tried, and what was
not, is in [not-proven.md](not-proven.md).

Ruled out:
- **a library**: ExcelDataReader, the likeliest, reads an error newer than it knows, such as
  `#SPILL!`, and a formula with no result as an empty cell, and ExcelNumberFormat shows 2.675
  to two places as 2.67. An empty price is one nobody is told of;
- **Excel itself, or Microsoft's database driver for it**: a station may have neither, and
  the driver guesses each column's type;
- **the values as stored**: 7.989 is a price nobody set;
- **the text exactly as shown**: a currency sign and commas would have to be taken out again
  by a rule in every station;
- **the first sheet, or the one last looked at**: either changes as people work in the file;
- **leaving out hidden rows**: a filter someone left on would take products off the station
  without a word;
- **a setting for the row that names the columns**: the first row with anything in it has
  been enough, and a title above the list shows at once as wrong columns;
- **`.xls`, `.xlsb`, `.ods` and passwords**: saving as `.xlsx` once is less to go wrong than
  four more readers.
- **Reopen when:** a list has a title above its columns that cannot be moved, or a format
  refused here turns up in real use.

## D33. Before 1.0, moving to another version is done by hand

*Decided 2026-12-25 by Tyler Vigario: "prior to 1.0 every migration is completely manual".*

The 0.x releases are test versions, made as such. Whoever runs them updates each computer and
changes its files themselves. So Gumption carries nothing to keep one 0.x working with
another: no check of which version a setup needs, no converting of old files, no test of what
an earlier 0.x does with a new setting. A guide says in a line where an older one differs.

- **A shared site's computers run one version.** An older 0.x passes over a setting it does
  not know, and may print a label without it. Update them all before publishing a setup that
  uses something new.
- **D23 stands:** a setting not known is said and kept. It finds slips too.
- [Semantic Versioning](https://semver.org/) says the same of major version zero: "Anything
  MAY change at any time" (read 2026-12-25).

Ruled out:
- **a published setup naming what it uses that an older Gumption does not know**, so that one
  keeps the setup it has: built in #133 and taken out the same day. It guarded test versions
  that are moved by hand, and asked something of every setting added after.
- **Reopen when:** 1.0 is made, and computers are updated by people who did not plan it.

## D34. A barcode for a register is advised on its size, and never refused for it

*Built 2026-12-25. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

A barcode added on the Design screen started with a narrow bar of 0.0066 in. That is one dot
at 203 dpi, 0.0049 in, and two at 305, 0.0066 in. GS1's least for a register is 0.0098 in,
and one counter scanner's own sheet stops at 0.0078 in. Nothing said so: the label printed,
and a cashier would have found out.

- **A new barcode starts at 0.01 in**, as the starter's designs do: 0.0098 in or more at
  203, 300, 305, 406, 600 and 609 dpi. The test pattern's was the same slip, and is the same
  now.
- **The Design screen says what the bars print**, in dots and inches on the station's
  printer. What is asked and what prints differ by up to half a dot.
- **A UPC-A or an EAN-13 is held to GS1's table for registers**: its bars' width, their
  height for that width, and its width with the clear space.
- **Those two only.** A register may read a Code 39 or a Code 128 as well, but the table has
  no size for them, and scanners read them finer: the DS9208's least for a Code 39 is 4 mil.
- **As advice, to whoever makes the design.** It is a standard and not a law, one under it
  may scan, and a small one on a shelf tag may be meant for a handheld scanner. No product
  is held or marked for it: nobody at the counter can change a design.
- **Height is let fall 2% short, and width 1%** (judgement). The table's own 0.013 in and
  0.9 in come to 0.0131 in and 0.908 in at 305 dpi, and nobody should be sent after that.

Read directly on 2026-12-25:
- [GS1 General Specifications](https://ref.gs1.org/standards/genspecs/) 26.0. Table 5-44:
  bars of 0.0104, 0.0130 and 0.0260 in take heights of 0.720, 0.900 and 1.800 in, "a direct
  relationship"; clear space of 9 bars each side of a UPC-A, and 11 and 7 of an EAN-13.
  Under 0.0104 in, down to 0.0098, "is only applicable to on demand (e.g., thermal, laser)
  print processes". 5.12.6.3: such a symbol keeps an ordinary one's 1.175 in of width. Table
  5-60: 2 dots at 203 dpi are 75.76%, and 3 are over 100%. Truncation "removes the
  omnidirectional scanning capability".
- [GS1 Canada's EAN/UPC
  reference](https://www.gs1ca.org/gs1ca-components/documents/EAN-UPC-Symbol-Reference.pdf):
  bars shorter than their width calls for "will result in a "FAIL" symbol certification".
- [Zebra's DS9208
  sheet](https://www.zebra.com/content/dam/zebra_dam/en/spec-sheets/ds9208-spec-sheet-en-us.pdf),
  a counter scanner: "UPC - 7.8 mil (60%)" as its least, and ranges from 10 mil up.
- [Zebra's ZPL
  guide](https://docs.zebra.com/us/en/printers/software/zpl-pg/c-zpl-zpl-commands/r-zpl-bu.html):
  an 8 dot/mm printhead "produces the UPC/EAN symbologies at a magnification factor of 77
  percent", which is 2 dots.
- [BarTender's help](https://help.seagullscientific.com/2022/en/Content/HIDD_BC_XDIM.htm):
  it shows the actual width beside the target, "calculated from the selected printer and
  printer resolution". Nothing was found, there or for NiceLabel and ZebraDesigner, on
  warning that a barcode is under GS1's size.

Ruled out:
- **refusing the label**: that is for what the law requires (D4), and would stop a store
  whose barcodes scan today;
- **marking every product for review**: a fault of the design would hide each product's own;
- **a setting for whether a register scans it**: a UPC-A or an EAN-13 is made for one;
- **choosing the width for the design**, to fit the element: what the design asks would then
  not be what prints, and BarTender's help warns of its own that it "may cause problems".
- **Reopen when:** a barcode that passes this fails at a register, a site must meet a
  retailer's own rules, or GS1's DataBar or 2-D codes are added, which have rows of their
  own.

## D35. A case's barcode is held to GS1's own list of what may go in one

*Built 2026-12-25. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

A business that sells cases to a distributor is asked for a GS1-128: one barcode with the
item's number, its lot, its date and its weight. Gumption drew a Code 128 of any text, which
is not one: a GS1-128 begins with a character that says GS1's fields follow, and uses it
again to end a field whose length a scanner cannot know. A design could not write either.

- **The data is written as GS1 writes it for people**, `(01){gtin}(10){ask:Lot code}`, and
  Gumption puts in what a scanner needs. The numbers in parentheses are read from the design
  only, so a lot typed as "A(21)B" is a lot.
- **GS1's list is used, not a copy typed in.** GS1 publishes all 541 identifiers in a file
  for programs, under the Apache licence: lengths, characters, checks, and which go
  together. It is built in unmodified, so a kind nobody here thought of works, and a newer
  list replaces it.
- **What GS1 does not allow in a field is refused**, since it would scan as something else
  or not at all: a wrong check digit, a date that is none, a character or a length. So is
  more than 48 characters or 6.5 in, which GS1 allows no GS1-128.
- **A value is never bent to fit.** A weight of 42.155 is not rounded into two decimals, and
  a lot with a space is not closed up. What GS1 itself says to add is added: zeros before an
  item number of 8, 12 or 13 digits, and a weight's in front.
- **A price is always dollars.** "12" as an amount is $12.00, not the 12 cents its digits
  alone would be, because a list keeps prices that way.
- **A field with nothing in it is left out only on a line of its own**, as a line of text
  is, and the item number never is: a lot says nothing without the item it is of.
- **Its size, its words beside it and fields that want each other are advice** (D34): a
  small case may have a smaller one, and the item number may be printed on the carton
  already.
- **The weight is `{packageWeight}`, and only a barcode's.** In words it would be a
  statement of weight that nothing held to the rules for one.
- **Data Matrix codewords are Gumption's own.** ZXing.Net 0.16.11 writes GS1's kind only in
  its compact mode, and that read back "ABC123" as "ABC123GR2u" here, in a reader of other
  code. Its error correction and placing are used; the characters are encoded in the plain
  mode, which is short to write. The one symbol both drew at the same size was the same,
  square for square.

Read directly on 2026-12-25:
- [GS1 General Specifications](https://ref.gs1.org/standards/genspecs/) 26.0. 7.8: the
  separator, and table 7-6 of what needs none. 5.4.4.3: 48 characters and 6.500 in. 4.14:
  the words "SHALL appear except in rare circumstances", with parentheses, and a field
  "SHALL NOT be broken into multiple lines". Table 5-47, a case in distribution: bars of
  0.0195 to 0.0400 in, 1.250 in tall; where the case is too small, 0.0098 and 0.500. Table
  5-46: a 2-D code at a register "SHALL be in addition to a 1D barcode".
- [GS1's Barcode Syntax Dictionary](https://github.com/gs1/gs1-syntax-dictionary), release
  2026-01-27, which says fields that go together are looked for over every barcode on an
  item.
- [A foodservice distributor's
  requirements](https://gfs.ca/wp-content/uploads/2025/11/North-American-Barcode-Requirements.pdf),
  effective 2025-11-02: a GTIN on every case; weight in the barcode of one sold by weight,
  with the example (01)90093901523320(11)200826(3202)004215; "may result in an
  administration fee"; and send samples to be verified.
- [FDA's traceability
  rule](https://www.fda.gov/food/food-safety-modernization-act-fsma/fsma-final-rule-requirements-additional-traceability-records-certain-foods):
  a lot code follows each food on [its
  list](https://www.fda.gov/food/food-safety-modernization-act-fsma/food-traceability-list),
  nut butters and soft cheeses among them. Congress directed that it not be enforced before
  2028-07-20. [Its
  FAQ](https://www.fda.gov/food/food-safety-modernization-act-fsma/frequently-asked-questions-fsma-food-traceability-rule):
  businesses "are not required to rely on barcode scanning". The distributor above asks for
  the lot in a barcode all the same.
- [The Produce Traceability Initiative's case
  label](https://producetraceability.org/wp-content/uploads/2025/03/FINAL_PTI_Harmonized_Traceabilty_Case_Label_November_2024.pdf):
  a GS1-128 of GTIN, date and lot.
- [BarTender's help](https://help.seagullscientific.com/2019/en/Content/mod_bar_ucc.htm): it
  adds the first character and the check digits, and leaves the separator to be typed by
  hand.

Checked on 2026-12-25 against GS1's own Syntax Engine, on 21,640 made-up values: Gumption
refused 17 that it accepts, each an amount too large once read as dollars. It refused some
that Gumption accepts: codes with lists of their own, such as a country's, and the insides
of coupons, bank numbers and the like. On 6,000 sets of fields, the two agreed every time on
which go together.

Ruled out:
- **a form with a box for each field**, as BarTender has: Gumption's data is text with
  placeholders everywhere else, and 541 kinds make a long form;
- **a table of the common dozen**, typed in: the next customer asks for the thirteenth;
- **working out a case's GTIN from the package's**: the digit before it is the business's
  choice, and a wrong one is another case's number;
- **refusing a design below GS1's size**: 0.02 in bars do not fit the usual three fields on
  a 4 in label, GS1 allows smaller on a small case, and what a customer takes is theirs to
  say;
- **GS1 DataBar and GS1's own QR code**: ZXing.Net draws no DataBar, and nothing read here
  asks a small packer for either.
- **Reopen when:** a customer's scanner or verifier fails a label that passes this, a
  customer asks for a DataBar, or registers take a 2-D code alone.

## D36. A "Contains" statement is read against the ingredients, and printed no smaller

*Built 2026-12-26. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

"Contains: Tree Nuts" looks right and is not: the law wants the nut's name. A statement in
smaller type than the ingredients is not right either, and Gumption, which fits each element
to its own box, could print one without a word.

- **The type size is kept, not reported.** How a label prints is Gumption's (D3). Where the
  two are apart, the ingredients are fitted to no more than the statement's size, and refused
  if they cannot be. The sizes compared are point sizes, the plain meaning of "type size".
- **What a statement says is a finding, not a refusal.** Meat and poultry are USDA's and not
  held to this law, and no list says which products those are. Nobody at a counter can
  correct a list either.
- **The words are read as they print**, with the design's own "Contains" before the value.
- **Only FDA's examples stand for an allergen they do not name**: whey, casein, semolina and
  a few more. A longer list made here would look complete, and a wrong one is trusted. The
  guide says what is not known.
- **Doubt is silence for what is often exempt or not the food**: oils, which are exempt when
  highly refined (some are asked about since D47), almond flavor, and "oat milk". A finding
  that is always wrong for a product teaches people to skip them all.
- **A fish is not checked against a list.** There are too many; any word beside "fish" that
  is no other allergen is taken for its name.

Read directly on 2026-12-26:
- [21 U.S.C. 343(w)](https://www.law.cornell.edu/uscode/text/21/343): "Contains", then the
  sources, "immediately after or is adjacent to the list of ingredients (in a type size no
  smaller than the type size used in the list of ingredients)"; or each named in the list;
  and "the name of the specific type of nut or species of fish or Crustacean shellfish".
- [21 U.S.C. 321(qq)](https://www.law.cornell.edu/uscode/text/21/321): the nine, and highly
  refined oils exempt.
- [FDA's guidance on food allergens, edition 5](https://www.fda.gov/media/117410/download),
  January 2025, which is not binding. C.5: neither the list nor the statement "can broadly
  declare" tree nuts, fish or shellfish. Table 1: the twelve nuts. C.8: others "should not be
  included in the "Contains" statement". D.6: a statement names every one. D.7: it begins
  with "Contains", and singular or plural, soy or soya, will do. Its footnote 2: meat,
  poultry and some egg products are USDA's.
- [FDA's questions and
  answers](https://www.fda.gov/food/food-allergensgluten-free-guidance-documents-regulatory-information/frequently-asked-questions-food-allergen-labeling-guidance-industry):
  coconut and eleven more nuts are off the list.
- [Food Label Maker's page](https://foodlabelmaker.com/features/allergen-management-software/):
  it finds allergens in a recipe's ingredients and writes the statement. No label program was
  found that says it checks a statement written elsewhere, or its type size; the search was
  not exhaustive.

Second-hand, from a search's summary: a study of 1,471 FDA allergen and gluten recalls, 2013
to 2019, laid 71% of those with a known cause to labeling.

Ruled out:
- **writing the statement from the ingredients:** a word list would leave out what it does
  not know, and a label would say so with confidence;
- **refusing the label:** above; it can follow once a source says what a product is;
- **enlarging the statement to match:** it may not fit, and its box is the design's;
- **checking that the statement is beside the ingredients:** the law sets no distance;
- **checking "may contain" lines:** the law does not address them.
- **Reopen when:** Larder sends a list of allergens from its recipes, FDA's nut list moves,
  or a product can say it is USDA's.

## D37. A Proposition 65 warning is compared with California's own words, as advice

*Built 2026-12-26. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

California gives exact words for a Proposition 65 warning on food, and the form it takes on
a label. The words changed on 2025-01-01, and the older "Cancer - www.P65Warnings.ca.gov"
is on many products and in many templates. On a food's label it is not one of them.

- **What differs is a finding, never a refusal.** The words are a safe harbor: a warning in
  them is accepted, and one in others is not unlawful for that alone.
- **The warning is read as it prints**, whether its opening is the design's or the data's.
  It is known by its address, by "known to the State of California to cause" and the like,
  so a warning about honey and infants is left alone.
- **More words may follow**, since a warning may say how to avoid the exposure.
- **The box is one the design draws**, outlined, round the warning and nothing else. A
  border round the whole label sets nothing off.
- **The 6 points are the short form's**, and the font's own size, the plain meaning of
  "6-point type". The rule for the long form gives no number.
- **Whether a food needs a warning is never said**, not even that a list has none.
- **A product's warnings that its design leaves off are said**, whatever they warn of.

Read directly on 2026-12-26, in Title 27 of the California Code of Regulations as Cornell
publishes it, since the state's own site refuses programs:
- [25607.2](https://www.law.cornell.edu/regulations/california/27-CCR-25607.2): the words;
  [25607.1](https://www.law.cornell.edu/regulations/california/27-CCR-25607.1): "set off from
  other surrounding information, enclosed in a box", and in the label's other languages too.
- [25602](https://www.law.cornell.edu/regulations/california/27-CCR-25602): "In no case shall
  the warning appear in a type size smaller than 6-point type."
- [25601](https://www.law.cornell.edu/regulations/california/27-CCR-25601): as conspicuous as
  the reader needs, and what may be added.
- [25603](https://www.law.cornell.edu/regulations/california/27-CCR-25603): (c) keeps the old
  short form for products made before 2028-01-01, "Unless otherwise specified in Section
  25607", which is food's. That it so does not reach food is a reading, not a ruling.
- [California Chamber of Commerce v.
  Bonta](https://cases.justia.com/federal/district-courts/california/caedce/2:2019cv02019/362462/301/0.pdf),
  2025-05-02: the warning requirement "is unconstitutional as applied to dietary acrylamide",
  and may not be enforced against the Chamber, its members and those it represents. Whether
  it was appealed was not found. California's acrylamide texts are still in the regulation,
  so they are taken as its words.

Second-hand, from searches' summaries: the state published draft amendments in July 2026 that
would let the short form name "one or more chemicals", which this already takes. Label
programs and sellers offer templates; none was found that says it checks a warning's words.

Ruled out:
- **refusing the label:** above;
- **writing the warning from a chemical and what it causes:** a business that picks the
  wrong one prints a wrong warning in the right words, and Larder's data is the place for it;
- **checking the chemical against California's list:** the list changes, and a name
  spelled another way would be called wrong;
- **a setting for who sells in California:** a design that prints the warning has said so;
- **the warnings for other products,** with their triangle: Gumption's labels are food's.
- **Reopen when:** the draft amendments are adopted, an appeal changes the acrylamide
  ruling, or a business wants the warning in another language checked.

## D38. Bioengineered food and country of origin are explained, and not checked

*Decided 2026-12-26, after research into whether to check a bioengineered food's
disclosure. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

Gumption reads an allergen statement (D36) and a Proposition 65 warning (D37). The same was
looked at for these two, and the guide says what they ask instead.

- **What matters cannot be seen.** Whether a food must say it is bioengineered turns on
  records of its source or its refining. "Corn syrup" may need a disclosure from one supplier
  and none from another. A finding on every product with corn or soy would be ignored, and
  silence on the rest would be believed.
- **The rule is being rewritten.** Two of its ways to disclose and its exception for
  undetectable material end on 2028-01-01, and USDA's proposal is under review.
- **The words alone are not worth a check yet.** They are two short phrases, and nothing
  found shows a store getting them wrong.
- **Nothing is needed to print them:** a column and a line do it.

Read directly on 2026-12-26:
- [7 CFR 66](https://www.ecfr.gov/current/title-7/part-66). 66.100(a)(2): "If a retailer
  packages a food", that retailer is responsible. 66.102: the words. 66.104: the symbol, in
  black and white too. 66.100(d): where it goes. 66.5: who is exempt. 66.6: the list.
- [Natural Grocers v.
  Rollins](https://cdn.ca9.uscourts.gov/datastore/opinions/2025/10/31/22-16770.pdf), Ninth
  Circuit, 2025-10-31, its summary: leaving out highly refined foods was legal error; the
  link and text-message rules are to be vacated; the word "bioengineered" stands.
- [The White House's list of rules under
  review](https://www.reginfo.gov/public/do/eoReviewSearch?rin=0581-AE52): "National
  Bioengineered Food Disclosure Standard--Court Remand", a proposed rule, pending.
- USDA's questions and answers: it cannot fine or recall for this, though a state that adopts
  the same rule may set remedies.
- [7 CFR 65](https://www.ecfr.gov/current/title-7/part-65). 65.135: the foods. 65.220:
  roasting makes a "processed food item". 65.240: the retailers. 65.400: the words.

Second-hand: that the district court set 2028-01-01, in an order of 2026-08-03, is from [a law
firm's account](https://www.haynesboone.com/news/alerts/court-orders-january-2028-deadline-for-bioengineered-food-disclosure-rule-changes).

Ruled out:
- **listing crops to look for in the ingredients:** above;
- **USDA's symbol shipped with Gumption:** it is USDA's to give out, and a business adds it as
  it does any image;
- **asking for an origin on raw nuts:** Gumption cannot tell a grocer under the Act from one
  that is not, and a sign at the shelf serves as well as a label.
- **Reopen when:** USDA's new rule is final, or Larder sends an ingredient's source.

## D39. A facts table can be on a sheet of a workbook, and a doubt never prints an older row

*Built 2026-12-26, which D32 had left until a site needed it. Tyler Vigario had asked that
every change be researched at length first; merging it is his yes.*

A shop that keeps its products in a workbook keeps its ingredients there as well, and had to
save those two sheets as CSV after every change. Larder is for a site that wants its facts
worked out and kept; this is for one that has a spreadsheet.

- **One reader for both.** A sheet fills the same facts copy a CSV file does and Larder will,
  so nothing after it knows which it was, and Larder's contract is unchanged.
- **The file's name says it is a workbook.** A product list has a `kind` because it may also be
  a database; a facts table is a file either way.
- **The sheet is named, never guessed,** as a product list's is.
- **A status that cannot be read takes the product's facts away.** Skipping the row, as was
  done, would print version 1 with version 2 unread beside it: the wrong ingredients, and
  nothing on the label to show it. The same holds for bytes that are not text in a CSV file.
- **Text struck through cannot be told.** A person who crosses out "milk" and leaves it to be
  seen does not mean it to print, and a CSV, or a reader that takes the text alone, prints it.
  This holds for a product list too, where a row crossed out may be a product no longer sold.

Read directly on 2026-12-26: the workbook LibreOffice 26.8 writes for struck words, whole and
in part.

Second-hand, from search results and not opened: [Excel's
limits](https://support.microsoft.com/en-us/excel/excel-specifications-and-limits), 32,767
characters in a cell; [BarTender's
support](https://support.seagullsoftware.com/hc/en-us/articles/360006978073-BarTender-not-reading-all-desired-data-from-an-Excel-cell)
and users, on Microsoft's driver cutting a cell at 255 characters, which Gumption, reading the
file itself, does not; and
[ReciPal](https://www.recipal.com/blog/features/exporting-recipe-data-to-a-spreadsheet), whose
nutrition figures export to a spreadsheet.

Ruled out:
- **a Nutrition Facts panel built from columns of figures:** rounding and daily values are
  Larder's (D3), and a sheet of figures would bring them here by another door. A finished
  panel in a cell reads as it does from CSV;
- **reading a cell's bold:** the design has its own (`<b>`), and a facts source that styled
  text would be a second place to look;
- **the item values in a workbook**, since built (D50);
- **leaving the struck words out:** that is a guess at what was meant.
- **Reopen when:** a site crosses things out and means them to print.

## D40. A run is saved by name, without its day or its lots

*Built 2026-12-26, which D28 had left. Tyler Vigario had asked that every change be
researched at length first; merging it is his yes.*

Many mornings pack the same products, and each had to be found and added again.

- **It keeps products, designs and quantities, and nothing of one day's packing.** A lot saved
  on Monday and printed on Tuesday's food would send a recall to the wrong packages, and
  nothing on the label would show it. What a label still asks for is said on its line.
- **Opening it fills the run and prints nothing.** What D28 settled then holds: one roll at a
  time, all checked first, a refusal stops it and keeps the rest.
- **It gives up part of D28's care.** There, every label is looked at before it is added;
  here it was looked at when the run was made, and the product or design may have changed
  since. Each is still checked before the first prints, and Change shows any one.
- **It is this station's, on its computer.** Staff save them at the counter, and a shared
  site's copy is not theirs to change (D8).
- **A file that cannot be read is left alone.** Writing over it would lose every saved run.

Read directly on 2026-12-26:
- Ecolab's [Prep-n-Print Flex guide](https://pnpflex.ecolab.com/assets/documents/AMWebsiteSupport.pdf):
  foods are kept in a batch "with default quantities indicating the typical number of labels",
  which a location may raise or lower.
- DateCodeGenie's [prep lists](https://support.ncco.com/how-to-use-prep-lists-on-the-app):
  changes made at the printer "will change the current print job only".
- LabelFood's [bulk labels](https://labelfood.co.uk/cloud-app/bulk-labels/): the shelf life is
  "worked out at the moment of printing, not at the moment you built the list", and "Printing
  does not clear a job."
- DayMark's [MenuPilot guide](https://cdn.shopify.com/s/files/1/0607/7179/5105/files/Menu_Pilot_User_Guide.pdf):
  batches with a name, opened, printed, renamed and deleted.
- None of the four, in what was read, says what becomes of a lot or of an item that is gone.

Ruled out:
- **a Print button on the saved run**, as DayMark has: it would print with nothing seen, not
  even which roll it needs;
- **saving the lot and warning that it is old:** a warning seen every morning is not read;
- **keeping a changed quantity by itself:** a holiday's count would be the next day's;
- **leaving a gone product in the run, marked:** the run would not print until somebody
  removed it, every morning;
- **behind the PIN:** it is the counter's work, and nothing prints from it that could not
  anyway.
- **Reopen when:** stores want one list between them, or a saved run is made from a
  spreadsheet or an order.

## D41. A label can say which of its print it is, and remembers nothing

*Built 2026-12-26. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

An order goes out in several boxes, and whoever receives it wants to know that all came.
Every label of a print was the same picture, so "3 of 12" was written by hand.

- **`{labelNumber}` and `{labelCount}` are of one print**, starting at 1 each time. The
  quantity already says how many there are, so nothing new is asked.
- **A label printed again keeps its number.** Printed labels fills in one label (D27), which
  here would have come out as "1 of 1". So the print log keeps which printed, staff say which
  was lost, and Print waits until they do.
- **Every label is tried before the first is sent.** "10 of 40" is wider than "9 of 40", and
  a set that stopped at the tenth would be nine labels to throw away.
- **They go as one job**, so no other print comes between them, each drawn as it is sent. On
  the desk this was built on, trying, drawing and passing on 999 took 40 seconds.
- **They are not serial numbers.** The loader warns where one is a GS1 barcode's serial.

Read directly on 2026-12-26:
- BarTender's [Serialization help](https://help.seagullscientific.com/11.5/en/Content/Managed/Serialization.html)
  opens with 10 boxes whose labels read "1 of 10", "2 of 10", so that all "are received".
- NiceLabel's [2019 guide](https://www.dcp.nl/media/wysiwyg/pdf-files/NiceLabel_2019_Pro_and_PowerForms_User_Guide-en.pdf):
  a counter starts from an initial value, or, where asked to, continues from the last one,
  kept in a file beside the label. It may use the printer's own counter, with its own fonts.
- Zebra's [`^SN`](https://docs.zebra.com/us/en/printers/software/zpl-pg/c-zpl-zpl-commands/r-zpl-sn.html):
  the printer counts, and after running out of paper or ribbon repeats the label it was on.
- GS1 General Specifications 26.0: a serial number, (21), "is assigned to an entity for its
  lifetime" and is not duplicated for a GTIN (3.5.2); a pallet's number, an SSCC, is not used
  again within a year of shipping (4.4.1).
- Nothing read says how to print a lost label of a set again. That part is Gumption's own.

Ruled out:
- **the printer's own counter:** its numbers print in its fonts, not the design's, and each
  language counts in its own way;
- **a number that carries on from the last print, here:** it must never repeat, not after a
  computer is replaced nor between two stations printing one item. That needs a decision on
  where the last number is kept;
- **asking for the number and the count at the counter:** that is `{ask:...}`, one label at a
  time, typed twelve times;
- **filling in the whole set to print again:** twelve labels for one lost.
- **Reopen when:** a business needs serial numbers that never repeat, or a set of more than
  999.

## D42. An order is a file that waits on the screen, and never prints by itself

*Built 2026-12-26. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

What to print today is often in another program already: an order system, a production plan,
a spreadsheet. It had to be read there and typed here.

- **A file in a folder**, since every program can write one, and Gumption then depends on no
  one's API. It is CSV or a workbook, with the readers product lists use (D32).
- **It is opened into a run, and a person presses Print.** D28 has the reason: Gumption
  cannot tell which roll is in the printer. An order printed as it landed would put a shelf
  tag's text on a food's label, or run labels out with nobody there to put them on the right
  food.
- **What has printed is remembered row by row**, beside the station's settings. A run that
  stops halfway, or a computer that is switched off, would otherwise print the first half
  twice or lose the second.
- **An order stays while anything of it has not printed.** Filed away with its run, it would
  take with it a product left out because the list lacks it, and nobody would know that
  those labels were never made.
- **A file that is not whole is not opened,** even for the rows that can be read: part of an
  order looks just like a whole one.
- **The folder is listed every 15 seconds, and not watched.** Windows may lose the notice of
  a new file, and a share may never send one.

Building it showed that a computer that shared its own site would have published its saved
runs (D40) and its offline copy of the items as well. Both are now left out, as this is.

Read directly on 2026-12-26:
- BarTender's [Integration
  Builder](https://help.seagullscientific.com/11.5/en/Subsystems/IntegrationBuilder/Content/IntegrationBuilder_Main.html)
  "monitors the location where the file is regularly saved", then acts by itself, printing
  among other things. A
  [quantity](https://help.seagullscientific.com/11.5/en/Content/file_idfs_serialset.htm) may
  come from a column, where 0 prints none.
- The [NiceWatch
  guide](https://www.manualsdir.com/manuals/784251/quicklabel-nicewatch.html?page=33) has a
  server detect a new file in a shared folder and start printing.
- Neither, in the pages read, says what becomes of an order when the wrong labels are
  loaded.
- CulinarySuite's [label queue](https://help.culinarysuite.com/cds/recipe/labelQueue) is a
  list with a count for each product, printed when somebody presses Print Queue.
- Microsoft's
  [FileSystemWatcher](https://learn.microsoft.com/en-us/dotnet/fundamentals/runtime-libraries/system-io-filesystemwatcher)
  can "lose track of changes in the directory", and an [article of its
  own](https://learn.microsoft.com/en-us/archive/blogs/winsdk/filesystemwatcher-follies)
  says a file server that is not Windows may not support it properly.
- Food Safety Magazine, on [allergen
  recalls](https://www.food-safety.com/articles/7569-anatomy-of-food-allergen-recalls): "use
  of the incorrect package or label" was among the prominent causes FDA found in 2014.

Second-hand, from search results and not opened: NiceLabel's current [file
trigger](https://help.nicelabel.com/hc/articles/360020970477), which may delete a file once
read, and keeps a copy of its data.

Ruled out:
- **printing as a file lands, as a setting:** it would be right for a printer that only ever
  holds one roll, with somebody beside it. Nobody has asked for that yet, and here a wrong
  label can be an undeclared allergen;
- **deleting a file once read:** what was asked for is worth keeping when labels come up
  short;
- **opening it by moving it, so two stations could share a folder:** an order opened and
  then not printed would be gone from the list. Each station has its own folder instead;
- **a day in the file:** labels are dated today, and staff choose another where they may
  (D25);
- **a screen for the setting:** it is made once, by whoever sets up the other program, as
  the print log's is.
- **Reopen when:** a business wants labels printed with nobody at the station, two stations
  must share one folder, or Larder sends orders over its API.

## D43. A change to a design can be undone, even after it is saved

*Built 2026-12-26. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

A person made a copy of a design to change, then changed the design it was made from. One
save sent both to every station. Nothing on the screen could take it back: it had no undo,
and closing without saving was no help once the design was saved.

- **Every change to a design or a stock can be undone,** back to when the designs were
  opened. There is no limit on how many.
- **Saving does not end it.** The mistake above is seen only when a label prints. Undoing it
  changes this screen alone, and the status line says so, until the designs are saved again.
- **The designs are compared, not the commands.** After a change, every design is read as its
  file would be written, and a step is the difference. A new way to change a design is then
  undone, and named, with nothing written for it. One missed would be worse than no undo:
  the next Undo would take back something else.
- **Undo shows what it changed.** It opens that design and selects that element. A change
  undone out of sight looks like nothing happened, and the person presses again.
- **A drag is one step, and so are nudges of one element within a second of each other.** The
  second is a judgement, not from a source.
- **A field's typing is the field's.** Ctrl+Z takes back the words being typed, as in every
  Windows field, and the designs' changes once there are none.
- **The buttons are never disabled,** as Save is not: what is being typed becomes a change
  only when a tap takes the keyboard from the field, and a disabled button does not.
- **A design a station has been given since is not undone from under it.** Delete refuses
  that too.
- **They are over the label, not in the toolbar,** which has no room left in its one row on a
  1024 px screen.

Read directly on 2026-12-26:
- Microsoft's [commanding
  basics](https://learn.microsoft.com/en-us/windows/apps/design/basics/commanding-basics):
  "For actions that can be undone, offering a simple undo command is usually enough", with
  "Modifying content or editing text" among its examples.
- Apple's [Undo and
  redo](https://developer.apple.com/design/human-interface-guidelines/undo-and-redo): "help
  people predict the outcome of undoing and redoing"; "Show the results of an undo or redo";
  "Avoid placing unnecessary limits"; and consider undoing "incremental adjustments to a
  single property" at once.
- BarTender's [Undo](https://help.seagullscientific.com/10.1/en/Content/HID_EDIT_UNDO.htm)
  names the action, as "Undo Create Barcode", and is repeated until the template is as it
  was. Its keys are [Ctrl+Z and
  Ctrl+Y](https://help.seagullscientific.com/11.8/en/Content/Keyboard_Equivalents.htm).

Ruled out:
- **asking before each change to a design a station prints:** it is changed on purpose far
  more often than by mistake, and a question always answered yes stops being read;
- **ending the history at a save:** simpler, and no help with the mistake that asked for
  this;
- **undoing changes to stations:** they are made on another screen, where an Undo pressed
  here would change something out of sight;
- **keeping the history once the screen is closed:** going back further is restoring an
  earlier version of a design, which is a change of its own.
- **Reopen when:** changes to stations need undoing, or a site has so many designs that
  comparing them slows a change.

## D44. One design can be put back as it was published or saved before

*Built 2026-12-26. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

Undo (D43) goes back to when the designs were opened. A mistake found days later, or made at
another computer, is out of its reach. The good version could then only be got by hand, out
of a published file, by somebody who knew it was there.

- **One design, not the whole site.** What was published since for the other designs, the
  products and the stations stays.
- **It comes back as a change on the Design screen,** and prints nowhere until it is saved.
  The label can be looked at first, as it would print now, and Undo takes it back. Nothing
  is taken out of the history: the version it replaced is in it too.
- **A shared site needed nothing new to be kept.** Every publish is kept whole (D8), and
  names the one it replaced. They are followed back from the installed copy, so publishes
  from before this was built are there, and a location that cannot list its files, such as a
  web address, works too.
- **Ten publishes are read at a time,** since each is the whole site and may be a download.
  Each is checked as an installed one is, and its designs are then kept on the computer.
  Ten is a judgement.
- **A version is dated by the publish it began in.** A design published again unchanged is
  not a new version. Where an earlier publish has not been read, it says "or earlier".
- **A computer's own site keeps the file each save replaces,** in a folder whose name begins
  with a dot, so that it is not published. The files are the designs as they were, and can
  be copied back by hand.
- **What was replaced is never cleared out.** A design's file is a few kilobytes.

Read directly on 2026-12-26:
- BarTender Cloud's [Managing File
  Revisions](https://help.seagullscientific.com/BarTenderCloud/Help/en/Content/DocMgmt_ManagingRevisions.htm)
  shows an image of a revision, and one rolled back to becomes "a new current revision". The
  older Librarian's [File History
  pane](https://help.seagullscientific.com/2021/en/Subsystems/Librarian/Content/FileHistoryPane.html)
  has the time, the user and the computer of each.
- Figma's [version
  history](https://help.figma.com/hc/en-us/articles/360038006754-View-a-file-s-version-history)
  shows a version before it is restored, and calls restoring "a non-destructive action".
- Google Docs lists [who updated the
  file](https://support.google.com/docs/answer/190843?hl=en) beside each version, and may
  merge versions.
- Microsoft's [version
  history](https://support.microsoft.com/en-us/office/view-previous-versions-of-office-files-5c1e076f-a9c9-41b8-8ace-f77b9642e2c2)
  works only for files in OneDrive or SharePoint: a file on a computer has none.

Second-hand, from search results and not opened: NiceLabel's [Control
Center](https://help.nicelabel.com/hc/en-001/articles/4402320801169) keeps every revision
once versioning is turned on, and can revert to one.

Ruled out:
- **going back to a whole publish:** it would undo everyone's work since, and a product list
  kept in the site with it;
- **publishing the restored design at once:** a version that was right then may be wrong
  now, for its law or its stock;
- **turning the history on in a setting:** the day it is needed is the day it is found to be
  off;
- **a list of what changed between two versions:** the label is drawn, and shows it. It can
  be added if telling two versions apart proves hard;
- **earlier versions of stocks and stations:** a stock is two lengths and a name, and a
  station holds what is true of a place now.
- **Reopen when:** restoring a stock or a station is asked for, a design must be followed
  across a change of its id, or a site's publishes grow too many or too large to keep.

## D45. A computer is set up to print labels or to design them

*Built 2026-12-26. Tyler Vigario asked for an install for a setup made for designing, and
that every change be researched at length first; merging it is his yes.*

One program serves the counter and the desk (D6), but its install served only the counter.
Its shortcut opened the station screen, whose setup asks for a product list, a packer line
and a printer before anything else. The Design screen alone needed `--design` typed on a
command line. Started that way it could not reach Sharing, was never told of a newer
Gumption, and, on a shared site, opened whatever copy of the designs the computer already
had: only a running station fetched newer ones.

- **The guided setup's first page asks what the computer is for,** to print labels or to
  design them, and neither is chosen beforehand. The answer is kept with the computer's own
  settings (`use`), and decides which screen Gumption opens on.
- **A computer for designing is asked four things, not eight:** that, where its designs come
  from, a printer for test prints, and a PIN. The last two can be passed. It is no station,
  so it takes none of the site's as its own.
- **The first answer is enough.** Leaving the setup there opens the Design screen.
- **The Design screen does there what a station did for it:** it fetches the designs
  published last when it opens and on Reload, says so when it could not, offers a newer
  Gumption, and has a **Set up** button that opens the setup again.
- **It installs no update over unsaved changes,** which was why D11 offered none there.
- **Changing the answer closes Gumption and opens it again.** The station screen holds a
  printer, a scale and its timers for as long as the program runs, and a new start lets go
  of them all.
- **A computer set up before this was asked is a station,** as every one was. `--design`
  still opens the Design screen on any computer, whatever it is for.

Read directly on 2026-12-26:
- Velopack's [installer guide](https://docs.velopack.io/packaging/installer): its Setup is
  "one-click" and "will not show any questions / wizards to the user". Its MSI adds pages to
  read and a choice of who it is installed for; the only property it gives an administrator
  is the folder.
- Microsoft's [first experience](https://learn.microsoft.com/en-us/windows/win32/uxguide/exper-first-exper)
  guidance: ask at first use when "there is no safe default" and when "users are likely to
  make better choices within the context of the program than within setup". Otherwise it says
  to ask as little as possible.
- NiceLabel 10's [installation
  guide](https://www.dcp.nl/media/wysiwyg/pdf-files/NiceLabel_10_Installation_Guide-en.pdf):
  its installer has a step, "Select the modules you wish to install", and Designer and Print
  are separate modules.
- BarTender's [Choosing What to
  Install](https://help.seagullscientific.com/2016/en/Content/GS_Install_WhatToInstall.htm)
  (2016): a typical installation puts both its Designer and its Print Station, separate
  programs, on the computer.
- Square's [device codes](https://squareup.com/help/us/en/article/8339-set-up-device-codes):
  one is made for a "type of device", such as a point of sale, a kitchen display or a kiosk.

Ruled out:
- **an installer of its own for designing:** the same program under two names, with two
  downloads to sign for and check, two updates to publish, and a reinstall to change one's
  mind;
- **a page in the installer:** Velopack's has no place for one, and the MSI's would leave out
  everybody who used Setup or the portable zip;
- **a second shortcut, "Gumption Design":** both would be on every computer, a counter's
  too, and one opened there by mistake is the screen that changes labels. Velopack also calls
  its means of adding shortcuts legacy, and does not promise it is stable;
- **guessing, from there being no label printer:** a new station has none until its printer
  is plugged in;
- **designing alone, with no way to print:** a design is proved by a test print.
- **Reopen when:** a computer needs a third use, such as only looking at what was printed; a
  designer's test prints need aligning, which only a station's setup and Settings offer; or
  a Design screen left open for days misses publishes often enough that it should check as a
  station does.

## D46. A window never waits for another computer

*Built 2026-12-27. Tyler Vigario reported hangs, the worst on choosing a station whose SQL
Server his network could not reach, and had asked that every change be researched at length
first; merging it is his yes.*

Gumption read a station's product list on the thread that draws its window. A list in a file
on the same computer is read before anyone notices. A database on a server that is not there
took 22 s to say so, and Windows calls a window hung after 5. It happened on choosing a
station or pressing Reload on the Design screen, and on starting, reloading, saving Settings
or taking a step of the guided setup at a station. A running station whose database went away
waited twice: its check was off the window's thread, and the load the check led to was not.

- **What may wait on another computer is read away from the window.** On the Design screen
  and Stations that is a database, and a list or facts table on a share, by its name or by a
  mapped drive. At a station it is the whole load.
- **What is on this computer is still read at once there,** so choosing a file shows its
  products with nothing in between.
- **The preview shows a made-up product meanwhile, and says so.** It goes on saying so when
  the list could not be read, with the reason. That was only in the log before.
- **An answer is used only where it is still wanted:** not once another station is chosen,
  everything is loaded again, or Test has read the list since. A list that could not be read
  is waited for once, until Reload or Test.
- **A station keeps what it has until a load is over, then takes the new one whole.** After a
  check finds a change it goes on printing, and a print begun meanwhile keeps the load
  waiting for the next check, as before.
- **Nothing prints during a load somebody asked for.** It may follow a change of printer or
  station, and the label would go where it no longer should. After half a second the screen
  says that it is reading, and for what.
- **The last load asked for is the one shown,** whichever ends first.
- **A computer for designing (D45) does not read a station's products to open its setup,**
  since it prints none, and its window opens on the designs it has before it asks a shared
  site for newer ones. A change made before those come is kept.

Measured on 2026-12-27, with the SQL Server driver that comes with Windows: an address where
nothing answers took 22.1 s to fail, with a timeout of 5 s and of 15 s, with and without a
named instance. A name that does not exist took 5.7 s and 15.8 s. With this change the Design
screen's window answered within 49 ms, and the station's within 186 ms, all the while.

Read directly on 2026-12-27:
- Microsoft's [preventing hangs in Windows
  applications](https://learn.microsoft.com/en-us/windows/win32/win7appqual/preventing-hangs-in-windows-applications):
  a hang is "a UI thread that has not processed messages for at least 5 seconds", and file and
  network calls "can block for many seconds if not minutes". Its example is a window that
  shows at once and fills in a size when a worker thread has it.
- WPF's [threading
  model](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/threading-model): for a
  query on a remote server, "handle the big operation in a separate thread, leaving the UI
  thread free".
- .NET's
  [`DbConnection.OpenAsync`](https://learn.microsoft.com/en-us/dotnet/api/system.data.common.dbconnection.openasync):
  unless a provider overrides it, it "invokes the synchronous Open() call and returns a
  completed task".
- Microsoft's [progress bars](https://learn.microsoft.com/en-us/windows/win32/uxguide/progress-bars)
  guidance: feedback for what takes two seconds or longer. Nielsen's [response
  times](https://www.nngroup.com/articles/response-times-3-important-limits/): none is needed
  below one second.

How BarTender behaves with a database that does not answer was searched for and not found in
its own documentation.

Ruled out:
- **a shorter timeout:** the driver did not keep to it, and a slow register would then never
  be read;
- **ODBC's asynchronous calls:** by the page above, they block unless a provider has its own;
- **asking whether the server is there first, by a ping or its port:** a firewall may drop
  either and let the driver through, and a driver need not use a port at all;
- **reading every list in the background, this computer's own too:** each choice would flash
  a made-up product to save no wait;
- **going on printing during a load somebody asked for:** the last label for the old printer
  is the one nobody finds;
- **a Cancel button on the wait:** there is nothing to cancel to. On the Design screen
  everything goes on, and at a station the copy comes next.
- **Reopen when:** a station's load is waited for often enough that it should start from its
  copy and read the source after; or something else that waits on another computer, such as a
  picture on a share or a printer on a print server, is found holding a window.

## D47. An oil that may be an allergen is asked about

*Built 2026-12-27. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

D36 said nothing of any oil, since the law exempts a highly refined one. The law does not
exempt the rest, so "peanut oil" beside "Contains: Almonds" is either right or an undeclared
allergen, and the label does not show which. Silence hid the second.

- **It is a question, and says how to settle it.** The supplier knows; the finding names the
  oil and both answers. Like D36's others it puts the product to review and prints.
- **The answer is kept in the ingredients**, as "highly refined peanut oil". It is true, a
  shopper with the allergy gains by it, and there is no second list of answers to go stale.
- **"Refined" alone is still asked about.** FDA means refined, bleached and deodorized.
- **An oil the list calls unrefined, cold-pressed, virgin or crude is the allergen**, and is
  said as D36 says a missing one. "Expeller-pressed" is only asked about: it says how the oil
  was got out, and it may have been refined after. This is judgement.
- **Peanut, sesame and tree nut oils are asked about, and soybean oil is not.** Soybean oil is
  in a great many foods and is as a rule highly refined, so asking would teach people to skip
  the question. That is judgement; no figure was found for how much of any oil is refined.
- **Not with no "Contains" statement.** The list then declares the oil by naming its source,
  which FDA says is enough.

Read directly on 2026-12-27:
- [21 U.S.C. 321(qq)(2)(A)](https://www.law.cornell.edu/uscode/text/21/321): "Any highly
  refined oil derived from a food specified in paragraph (1)" is no major food allergen.
- [FDA's guidance on food allergens, edition 5](https://www.fda.gov/media/117410/download),
  D.9, which is not binding: highly refined oils "are intended to signify refined, bleached,
  deodorized oils"; "If an oil that is derived from a major food allergen is not highly
  refined, then the source of the oil must be declared", in the ingredient list, a "Contains"
  statement or both. Its D.6 has a statement name every allergen, so one that is there and
  leaves the oil's out is not enough.
- [21 CFR 101.4(b)(14)](https://www.law.cornell.edu/cfr/text/21/101.4): each oil by its own
  name, or a blend with its oils in parentheses, which may list some "not present". Hence
  "vegetable oil (contains one or more of: peanut, canola)" is asked about too.
- FARE, an allergy charity, on
  [peanut](https://www.foodallergy.org/living-food-allergies/food-allergy-essentials/common-allergens/peanut),
  [sesame](https://www.foodallergy.org/living-food-allergies/food-allergy-essentials/common-allergens/sesame),
  [soy](https://www.foodallergy.org/living-food-allergies/food-allergy-essentials/common-allergens/soy)
  and [tree nuts](https://www.foodallergy.org/living-food-allergies/food-allergy-essentials/common-allergens/tree-nut):
  "sesame oil is not highly refined"; walnut and almond oils "often are not"; cold-pressed,
  expelled or extruded peanut and soy oils are not.
- [Hourihane and others, BMJ 1997](https://pubmed.ncbi.nlm.nih.gov/9133891/), its abstract: of
  60 people allergic to peanuts none reacted to refined peanut oil, and six to crude.

Second-hand, from a search's summary: Canada wants the source of every peanut oil declared,
refined or not.

Ruled out:
- **counting every such oil as the allergen:** wrong for a refined one, and always wrong for
  the product that has it;
- **a setting or a column that says an oil is refined:** the ingredients can say it, where the
  shopper reads it too;
- **taking sesame oil for sesame without asking:** likely right, but a charity's word is not
  the law's, and the question reaches the same answer;
- **refusing the label:** D36's reasons.
- **Since D84,** the answer may come from Larder's file instead, and the ingredients then need
  not say it.
- **Reopen when:** FDA says more of what "highly refined" covers, or soybean oil turns out to
  need the question.

## D48. The facts source knows the food, and Gumption checks the label against it

*Decided 2026-12-27, after Tyler Vigario asked how what Larder validates and what Gumption
validates fit together, and said yes to settling it before another check is added; merging
it is his yes.*

D3 split who decides: Larder what a label says, Gumption how it prints. It did not say who
checks. D36, D37 and D47 then each had Gumption read what a label says, for want of anyone
else who had, and each only noted that Larder might change it. An oil that Larder knew to be
refined would still have been asked about.

There are three questions, and each has one owner:

| The question | Who answers |
|---|---|
| **Is the fact right?** What is in the food, whether an oil is refined, whether a warning is needed | The facts source. Gumption reads the words for a hint only where it has no answer |
| **Does the label say what the facts say?** The wording that prints, beside the facts | Gumption, always, whoever wrote the wording |
| **Did it print, whole, legibly and in the form the law sets?** | Gumption, always |

- **An answer settles a question; saying nothing does not.** A list of allergens that leaves
  out peanuts, beside ingredients with peanut oil, may be right or may have missed it. The
  words may still raise the question, and only an answer to it ends it. So more data never
  makes Gumption quieter by accident.
- **It turns on the data, never on the program that sent it.** No setting says "Larder checks
  this". A site with a spreadsheet may give the same answers in a column and gets the same.
- **"Already checked" is not an answer.** A flag says that someone looked, not at what, and
  stays true when the wording changes under it. The facts themselves can be compared again
  every time a label is checked.
- **The second question is not repeated work.** Larder cannot see the label: a design may
  leave a field out, or put its own words before it, and a station may take its wording from
  an item list.
- **Nothing is taken from a site without Larder.** Where there is no answer the words are read
  as they are now.
- **A new check says which question it asks.** One of the first kind names the answer that
  would end it, and where the facts would carry it.

What that makes of today's checks:

| Check | Question | With an answer from the facts |
|---|---|---|
| Allergens the words give away (D36), oils (D47) | first | words that Larder's file says name no allergen are not asked about (D84); comparing the food's list with the label is not built ([`data-model.md`](data-model.md#product-what-the-food-is)) |
| "Contains" as the law words it, each nut named (D36) | second | no change |
| A Proposition 65 warning's words (D37) | second | no change: it never says whether one is needed |
| Bioengineered food, origin (D38) | first | not checked, and still not: the words come with the facts, and are then refused if the design has no place for them (D84) |
| Statements the design leaves off | second | no change |
| A Nutrition Facts panel is whole and can be drawn (D22) | second and third | no change: its figures are never worked out again |
| Type sizes, the net quantity, date wording (D24), barcodes | third | no change |

Read directly on 2026-12-27:
- [FDA's draft guidance on preventive controls, chapter 11, the food allergen
  program](https://www.fda.gov/media/172318/download), not final and not binding. A maker
  writes a "food allergen label specification" from the recipe and its suppliers'
  information, and checks each label against it: "Reconcile allergen-related label
  information on the product label [...] with the food allergen label specification", for
  labels it prints itself "soon after you print the labels". Its example bakery has on record
  that its suppliers' shortening is made from highly refined soybean oil. That is the first
  question and the second, kept apart, and an answer kept as a fact.
- [21 CFR 117.135(c)(2)(ii)](https://www.law.cornell.edu/cfr/text/21/117.135): allergen
  controls include "ensuring that the finished food is not misbranded under section 403(w)".
  Whether a store that packs its own food is held to this part was not looked into; the
  method is borrowed, not the duty.
- [GS1's web vocabulary](https://ref.gs1.org/voc/), version 1.19: an allergen and its level,
  "Contains", "May Contain" or "Free From", with the statement apart.
- [meez's help](https://intercom.help/getmeez/en/articles/5852804-generating-nutrition-labels-for-recipes):
  a recipe program that keeps allergens on each ingredient, its own or one a user adds.

Second-hand, from a search's summary: CostGuard sends a label program its recipes' wording and
allergens as a CSV file. No program was found that says it compares a label with the
recipe's allergens; the search was short.

Not known: what Larder's own design says. It was not read for this, and may ask for changes.

Ruled out:
- **Gumption leaving content to Larder altogether:** a site without it would lose the checks,
  and one with it would lose the second question, which only Gumption can ask;
- **a list of allergens that silences the words outright:** simpler, and a list someone half
  filled in would then hide what the ingredients plainly say;
- **both programs sharing one list of allergen words:** D3 ruled out shared rules. The words
  decide nothing where there is an answer, so the two need not agree;
- **building the list now:** nothing sends one yet, and Larder should be able to change the
  proposal while that is free. Larder's file has since taken its place (D84).
- **Reopen when:** Larder's design disagrees, or a check is wanted that fits none of the three.

## D49. A site's own fonts go with its setup

*Built 2026-12-27. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

A design in a font a store's computer lacks was refused there, and the way out was to install
the font on each computer by hand. D16 named the remedy: a site's fonts folder.

- **A face takes one with `"source": "site"`**, from `fonts` in the site's folder. It is looked
  up there alone, never in Windows', and is measured, checked and refused as any other face.
- **They go where the site goes.** A shared site's snapshot holds every file of the site, each
  with its hash, so nothing new sends or checks them.
- **The Design screen adds them**, asking first. It says where the file will go, what the font
  says of being copied, how its licence begins, and that Windows' own fonts may not be copied.
- **Gumption asks and does not judge.** What a font's licence allows is between the business and
  whoever sold it. The font's own flag is for fonts inside documents, a business may have
  bought more than it says, and one that says it is free may not be.
- **WPF is given a copy, in a folder named by the fonts' hashes** (`%TEMP%\Gumption\fonts`),
  never the site's folder. Each of these was seen on .NET 10 on 2026-12-27:
  - a folder WPF looked in while it had no fonts has none until the program ends, whatever is
    added, so a font just added would not be found;
  - a font file WPF has used cannot be written over ("a user-mapped section open"), so a site
    could not be changed under a station printing from it.

  A folder made whole before WPF hears of it, and never changed after, has neither fault. A
  file cleared from it, as Windows clears temporary files, is copied again.
- **A question too long for the screen scrolls**, so its answers can always be reached.

Read directly on 2026-12-27:
- [OpenType's OS/2 table, `fsType`](https://learn.microsoft.com/en-us/typography/opentype/spec/os2#fstype):
  "Indicates font embedding licensing rights for the font". Installable: "for use by other
  users"; editable: "temporarily loaded on other systems"; restricted: "must not be modified,
  embedded or exchanged in any manner without first obtaining explicit permission".
- [Microsoft on packaging fonts with
  applications](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/packaging-fonts-with-applications):
  "this type flag only refers to embedded fonts stored in a document", and WPF does "not check
  or enforce any font embedding permission bits".
- [Microsoft's font redistribution
  FAQ](https://learn.microsoft.com/en-us/typography/fonts/font-faq): "the redistribution of
  fonts supplied with Windows is generally not allowed".
- Of the 470 font files of one Windows 11 computer, 171 said installable, 296 editable and 3
  print and preview. So the flag alone would call many of Windows' own fonts free to give.

Second-hand, from a search's summary: NiceLabel has a font installed on each computer that
prints, and puts Arial in its place where it is missing. Its own pages refuse programs.

Ruled out:
- **installing the font in Windows on each computer:** it needs an administrator or changes the
  account, and stays when the setup drops it;
- **refusing a font by its flag:** above, and it would refuse fonts a business has licensed;
- **a note of who holds the licence, kept with the font:** a business keeps its own papers;
- **the font inside each design's file:** a copy for each design, and no designer could tell
  which was current.
- **Reopen when:** a site's fonts are too large to send at every publish, since a snapshot is
  whole; or a business wants to see and remove, on a screen, fonts no design uses.

## D50. Item values can be in a workbook, and none that is in doubt lets a product print

*Built 2026-12-27. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

A shop whose list is a workbook (D32) had to keep its corrections in a CSV file beside it.

- **A sheet of a workbook, by the file's name**, read as a facts table is (D39). With several
  sheets the one is named, on Stations or as `itemValuesSheet`, never guessed.
- **Item values that cannot be read hold every product.** They were reported, and only a
  product whose rule had failed was held. But the file also corrects what the list has wrong:
  with it unread, a product given its allergens there printed the list's statement without
  them, and nothing on the label showed it. A file missing, damaged, with no `itemNumber`
  column or with its sheet not chosen is one that cannot be read. This holds for CSV too.
- **An item number that cannot be read holds every product when its row gives a statement the
  law requires**, since the product it corrects may be any. A row giving only a name or
  a price is reported.
- **A regulated value that cannot be read holds its product**, on every design.
- **An item number that differs from the list's only by the zeros before it holds the product
  it may mean.** `001042` typed in a spreadsheet becomes `1042`, which matched nothing and was
  not reported. A number the list has as written is never doubted, and one it has in no form
  is not reported: it may be another store's, or a product no longer sold.

Read directly on 2026-12-27:
- [Microsoft on leading
  zeros](https://support.microsoft.com/en-us/office/keeping-leading-zeros-and-large-numbers-1bf7b935-36e1-4985-842f-5dfa51f85fe7):
  "Excel automatically removes leading zeros", and formatting as Text "will not restore leading
  zeros that were removed prior to formatting".
- [Power Query on errors](https://learn.microsoft.com/en-us/power-query/dealing-with-errors): a
  source that cannot be read stops the query, and a cell that cannot be read does not.
- A workbook LibreOffice wrote from a CSV, whose values the starter's products took.

Second-hand, from a search's summary: Google Merchant Center, whose supplemental feeds correct
a main one, rejects a row whose ID the main one lacks and reports it.

Ruled out:
- **matching the numbers without their zeros:** a list may have both `1042` and `001042`;
- **printing from a copy of the item values**, as from a list's: the file goes with the site,
  which each computer already holds, and an older correction may be the wrong one;
- **reporting every item the list lacks**, as Google does: a file two stores share would report
  each store's at the other, and the one that matters would be lost among them.
- **Reopen when:** a site keeps its item values on a share that is often out of reach, or a
  number that cannot be read stops a store that would rather print.

## D51. A WebDAV publish waits until the pointer's ETag is its alone

*Built 2026-12-27. Tyler Vigario had asked that every change be researched at length first;
merging it is his yes.*

Over WebDAV the server refuses a stale publish, by the ETag of the pointer it was made from
(D8). Many servers make an ETag of the file's time in whole seconds and its size. Two pointers
of one size written in the same second then share one, and a publish made from the first
replaced the second without a word. `RealServerTests` met it on 2026-12-24.

- **Before replacing the pointer, Gumption lets 2 s pass since it was first read, and reads it
  again.** Found changed, the publish is a conflict. Found the same, the pointer is at least
  2 s old, so nothing written from then on can have its ETag, and the server's own check
  refuses whatever comes between that read and the write.
- **It takes no clock but this computer's own stopwatch**, so a server or a file store whose
  clock is wrong changes nothing. Packing and sending the snapshot count towards the 2 s. The
  first publish to a location, which needs no ETag, does not wait.
- **A publish soon after another is no longer refused for nothing by Apache.** It gives a weak
  ETag for a second after a file is written, which a server may match to no `If-Match`: a
  conflict with nobody. The second read gets the strong one.
- **A server that gives no ETag, or only weak ones, is checked and then written**, and the
  message after a publish says it cannot refuse one made in the same moment, as FTP's does.
  With only weak ones, every publish was a conflict before.

Read directly on 2026-12-27:
- [RFC 9110](https://www.rfc-editor.org/rfc/rfc9110.html#section-8.8.1), 8.8.1: a time "with only
  one-second resolution, might be a weak validator if it is possible for the representation to
  be modified twice during a single second and retrieved between those modifications". 13.1.1:
  a server "MUST use the strong comparison function" for `If-Match`.
- The servers' code: WsgiDAV 4.4.1 and sabre/dav's plain files make the ETag of the file's
  number, size and time in seconds. Apache's marks one weak "if the request was made within a
  second of the last-modified date". Nextcloud's comes from its own database. nginx's WebDAV
  module has no `If-Match`, and its check for one runs on an answer of 200 alone, after a
  file is written, so it seems not to refuse a stale write; nginx was not run.

Ruled out:
- **a WebDAV lock** (`LOCK`): a server "is not required to support locking" (RFC 4918), and one
  left by a computer that lost its connection stops every publish until it runs out;
- **comparing `Date` with `Last-Modified`**, to wait only when the pointer is new: the two may
  come from different clocks, a NAS's and its disk's, and 2 s once a publish is a small price;
- **pointers of different sizes**, padded so that no two match: it helps only by chance.
- **Reopen when:** a server in use refuses no stale write, as nginx seems to, and two people
  publish there.

## D52. Products are ticked in the list, and what is ticked is the run

*Built 2026-12-27. Tyler Vigario asked why several products needed a step of their own
rather than a box in the list, and said yes to this shape once it had been researched.*

A run (D28) was begun from the menu. The station screen was then in another mode, its Print
turned into Add to run, and which products were in the run could be seen only by opening it.

- **Every product has a box, always there.** Ticking it is all that begins a run, and
  unticking the last ends it. Ticking also shows the label, so what is ticked has been
  looked at, as D28 asks.
- **What the screen shows of a ticked product is what will print.** Its quantity, day,
  design and answers are written to the run as they are changed, so nothing is added, taken
  out and added again. Looking at a product that is not ticked changes nothing.
- **Review takes Print's place while anything is ticked.** The label on the screen may not
  be one that is ticked, so a Print there could mean either. What is ticked is listed once
  before it prints, which also shows any the search is hiding.
- **Ticked and on the screen are marked differently**: a tint, a tick and how many for the
  one, a dark outline for the other. Color alone says neither.
- **Clear asks first, and so does unticking a product with several labels or one from an
  order**, since a tap would not put those back.
- **A day belongs to its label.** Looking at one dated yesterday does not date the next
  product yesterday. A day chosen for the batch still stays from product to product (D25).
- **A second lot, day, weighed package or numbered set is Add another**, in Review: a box is
  ticked or not, and cannot say twice.
- **A narrow list puts the price and the status mark under the name**, with the item number
  and, since D74, the size.
  At 800 x 552 a name has more room than it had before the box was there.
- **The first digit typed replaces a quantity the screen put there.** It went after the 1
  that every product starts at, so 1, 2 was 112 labels.

Read directly on 2026-12-27:
- [Nielsen Norman Group on modes](https://www.nngroup.com/articles/modes/) advises "Avoiding
  modes entirely when mode slips can have unsafe outcomes", and [on list
  boxes](https://www.nngroup.com/articles/listbox-dropdown/), that check boxes "make
  multiple selection more obvious".
- [GNOME](https://developer.gnome.org/hig/patterns/containers/selection-mode.html) and
  [Microsoft](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/selection-modes)
  show check boxes while a selection is being made; GNOME says how many are selected beside
  a way to cancel. [Material's first
  edition](https://m1.material.io/patterns/selection.html) recommends check boxes on a
  desktop and a long press on a touchscreen.
- [WCAG 2.2](https://www.w3.org/WAI/WCAG22/Understanding/use-of-color.html): color is not to
  be "the only visual means" of saying something.

Second-hand, from search summaries: Material 2 keeps check boxes off a desktop list unless
selecting is its main task, which here it is. Two studies of web forms (Bargas-Avila, 2011;
Leithe and Sandnes, 2021) found check boxes did better than lists that are selected in.
Square's sellers, who add items to a print one at a time, ask to select several.

Ruled out:
- **a tint alone, with no box**: a tap on a row already means "show me this label", so
  looking at one would ask for it;
- **press and hold to begin ticking**: nothing on the screen says it can be done, and it is
  another mode;
- **Print printing what is ticked at once**: a product ticked earlier and since forgotten,
  or hidden by a search, would come out with the rest.
- **Reopen when:** staff who print one product at a time tick boxes by mistake, or staff who
  print many find Review a step too far.

## D53. Whether a product prints is a shape, and why it needs a look is said

*Built 2026-12-27. Tyler Vigario asked why a product showed red in the list when nothing
stopped its label, and said yes to this shape.*

It was not red. Each product had a dot, green, orange or red, and the orange was so near the
red that it read as one (a CIE76 color difference of 18, where green and red are 99 apart).
Why it was orange was worked out for every product and shown nowhere.

- **Each status has a shape of its own**: a green disc for one that prints, an amber
  triangle for one that prints and needs a look, a red octagon with a cross for one that
  cannot, and a gray ring until it is checked. A row has the same in words for a screen
  reader.
- **The amber is for marks only.** It is lighter than the orange that Gumption writes
  cautions in, 46 from the red, and at least 3:1 on white and on a ticked row's tint.
- **The status bar counts each mark beside the mark**, so the key to the list is always on
  the screen.
- **Why is said under the label**: "Prints, but: no allergens; no net weight or count". In
  brief, each finding is its first clause; a tap shows them in full, with the rule and what
  to do.
- **It is about the label on the screen**: its design, its day and what has been answered,
  which may not be what the list was checked with. So the two can differ. Since D78 the
  mark follows the design, which leaves the day and the answers.
- **A label that cannot print says only what stops it.** That is what to act on first, and
  the rest would bury it. It was plain red text until D63.
- **It never asks to be dismissed.** Print works as it did.

Read directly on 2026-12-27:
- [Carbon](https://carbondesignsystem.com/patterns/status-indicator-pattern/) gives severity
  "through distinct shapes and colors", and wants at least three of symbol, shape, color and
  words. [PatternFly](https://www.patternfly.org/patterns/status-and-severity) pairs an icon
  with text, "if you're not certain that all users will recognize an icon on its own".
- WCAG 2.2: color is not to be [the only visual
  means](https://www.w3.org/WAI/WCAG22/Understanding/use-of-color.html) of saying something,
  and a graphic needed to understand it has [3:1
  contrast](https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html).
- [Microsoft](https://learn.microsoft.com/en-us/windows/win32/uxguide/mess-warn): "if an
  issue blocks the user from proceeding, you should present it as an error; if the user can
  proceed, present it as a warning", and "Don't overwarn".
- [Baysari and others, 2017](https://pmc.ncbi.nlm.nih.gov/articles/PMC7651895), on
  prescribing software, propose that people shown too many alerts come to override them from
  habit, without reading them. A note that needs no answer gives that habit nothing to do.

Ours, and not from a source: the octagon, after a stop sign; the brief form; and leaving the
checks out while something stops the label.

Ruled out:
- **a brighter orange dot alone**: it still says its meaning by color only;
- **changing the orange everywhere**: words in it need 4.5:1, which the amber does not have;
- **the reasons in the list's rows**: a name has little enough room at 800 x 552;
- **asking before a product to review prints**: at a site where most products have a
  finding, that is a question at nearly every print.
- **Reopen when:** staff read the note as a refusal, or a site finds it always there and no
  longer reads it.

## D54. Everything works from a keyboard, and a tap still leaves the field its keyboard

*Built 2026-12-27. Tyler Vigario asked for a review of the whole program against WCAG, and
said yes to starting with the keyboard.*

The style most of Gumption's buttons take was not focusable, so that a tap on one did not
take the keyboard from the field being typed in. That also put them out of the Tab key's
reach: Print, Menu, Save and Close needed a finger or a mouse. The Design screen's toolbar
did not have the fault.

- **The Tab key reaches every button, and a tap does not move the keyboard.** A button
  refuses the keyboard only while it is being pressed by a finger or a mouse.
- **An Enter held down presses once.** WPF's button clicks at every repeat, which on Print
  would be a print each.
- **A button disabled while it works gets the keyboard back** once it is enabled, as Print
  does, unless it has gone elsewhere. WPF puts it on the nearest thing around the button
  meanwhile, which is not always the window (D58).
- **Each screen is gone through as it is read**: what it is about, what is done with it,
  then the header's Save and Close. On the station, Print comes after the quantity.
- **The number pad is one stop.** The arrow keys go from key to key, and a number typed
  there is the quantity. Typed with the keyboard on Print, it is not: a scanner types
  digits and an Enter, and would set a quantity and print it.
- **The open menu holds the keyboard**, and gives it back when it closes. The Tab key used
  to go through the screen behind it.
- **A yes-or-no question starts on the answer that changes nothing**, which is also Esc.
- **What has the keyboard is outlined**, dark within white, on every control alike. It
  shows only when a key moved the keyboard there. The row the arrow keys are on in an open
  drop-down has a line around it, where it had a tint of 1.09:1.
- **A button that shows a sign has a name in words**, such as "Darkness up" for a +. The
  Tab key now stops at each, and Settings had three of each sign.
- **A network printer's address is a field** like any other. It was text that only a
  keyboard drawn under it could change.
- **Two sets of keys stay out of reach**: the on-screen keyboard's and the PIN pad's. A
  keyboard types what they do.

Read directly on 2026-12-27:
- [WCAG 2.1.1](https://www.w3.org/WAI/WCAG22/Understanding/keyboard.html): "All
  functionality of the content is operable through a keyboard interface".
  [W3C's guidance](https://www.w3.org/TR/wcag2ict-22/) applies it to desktop software as
  written, and says an on-screen keyboard does not satisfy it.
- [Microsoft](https://learn.microsoft.com/en-us/windows/apps/design/input/keyboard-interactions):
  "All interactive controls should have tab stops (unless they are in a group)", and "Don't
  set initial focus on an element that exposes a potentially negative, or even disastrous,
  outcome".
- [W3C's dialog pattern](https://www.w3.org/WAI/ARIA/apg/patterns/dialog-modal/), written
  for web pages: Tab stays inside, focus returns to what opened it, and it may be best to
  start on "the least destructive action".
- [WPF's button](https://github.com/dotnet/wpf/blob/release/10.0/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/Primitives/ButtonBase.cs):
  it asks for the keyboard at every press, and clicks at every Enter it is sent.

Ruled out:
- **letting a tap take the keyboard**, as WPF does: the on-screen keyboard types into the
  field that has it, and a tap on Save would leave nothing to type into;
- **a focus scope around the buttons**, as a toolbar has: described second-hand as having
  side effects, and it changes what the window says is being typed in;
- **a letter for each button, such as Alt+P**: not needed to reach anything, and a set to
  choose for every screen. It can be added.
- **Reopen when:** someone who works by keyboard finds the order wrong or the station too
  many Tabs from a product to Print, or a tap is seen to move the keyboard.

## D55. A screen reader says what happened, and reads the label

*Built 2026-12-27. Tyler Vigario asked for a review of the whole program against WCAG; this
is its second part, after D54.*

Six texts were marked as live, and none had ever been said: WPF's mark tells a screen
reader how urgent a change is, and the program has to raise the event for each change.
Someone who could not see the screen pressed Print and heard nothing, whether it printed or
not. No screen had a heading, and the label itself, the one thing to check before printing,
was a picture with no description.

- **What an action did is said**, wherever the keyboard is: a print and why it failed, why
  a label will not print, what is being read, saved or checked, a changed quantity.
- **"NOT PRINTED" interrupts, as do a wrong PIN, a setup page's problem and a station that
  cannot load.** The rest wait for what is being said to finish.
- **It is said once the screen has settled**, and the keyboard is where it is going. Print
  gets the keyboard back as its print ends (D54), and a screen reader drops what it is
  saying when the keyboard moves. Several changes together are said once.
- **It does not nag.** A station printing from its copy rewrites how long ago that was
  confirmed, and is not heard again for the number alone. A value such as the darkness is
  said when it changes, not when Settings opens.
- **The preview's description is the label's own words**, from the top down: each text as it
  prints, a barcode's data, and every line of a Nutrition Facts panel. It is not said
  unasked, since it is long.
- **Each screen's title and parts are headings.** A label beside a field is not one: it is
  said with its field.
- **A test fails** for a message nothing announces, a picture with no description, and a
  screen whose title is not its first heading.

Read directly on 2026-12-27:
- WCAG's [status messages](https://www.w3.org/WAI/WCAG22/Understanding/status-messages.html)
  (4.1.3): the result of an action, waiting, progress and errors are to reach assistive
  technology "without receiving focus". [W3C's guidance](https://www.w3.org/TR/wcag2ict-22/)
  applies it, and 1.3.1 for headings, to desktop software as written.
- [Microsoft on live regions](https://learn.microsoft.com/en-us/archive/blogs/winuiautomation/let-your-customers-know-whats-going-on-by-leveraging-the-xaml-livesetting-property):
  "You must always raise the event yourself", after the new text is set; a keyboard move
  soon after can silence it; and "Be careful not to flood your customer with data".
- [W3C on images](https://www.w3.org/WAI/tutorials/images/decision-tree/): where a picture's
  text "is not present otherwise", its description is to "include the text of the image".
- [WPF's source](https://github.com/dotnet/wpf/blob/release/10.0/src/Microsoft.DotNet.Wpf/src/PresentationCore/System/Windows/Automation/Peers/AutomationPeer.cs):
  the event is raised only when Windows has said something listens for it, and a heading's
  level is passed on.
- [NVDA's source](https://github.com/nvaccess/nvda/tree/master/source/NVDAObjects): it says a
  live text's name, an assertive one next, and drops the same words within half a second.
  In the files read, it looks for headings in documents, not in a program's screens, so the
  headings may serve Narrator alone.

Our own judgement: which messages interrupt, and that a number alone is not news.

Ruled out:
- **the newer notification event**, which says words that need not be on the screen: these
  all are, and an on-screen text can be found again. Corrected by D59: a list or a button
  needs it, since Narrator reads all there is in one that has changed;
- **moving the keyboard to a message**: it takes whoever is typing away from their field;
- **a message box for a failed print**: it has to be closed at every one.
- **Reopen when:** someone who uses a screen reader finds the station too talkative or too
  quiet, or the label's words out of order.

## D56. The screens follow Windows' contrast themes, and any site's accent can be read

*Built 2026-12-27. The third part of the review Tyler Vigario asked for, after D54 and D55.*

Three things were wrong. A text field's edge, all there is to find an empty field by, was
Windows' own pale gray, 2.2:1 against white. A site could set an accent such as yellow, and
the white words on it were 1.6:1. And every color was fixed, so someone who turns on one of
Windows' contrast themes, because they cannot read a screen without it, got the same screen.

- **Every color is in one file,** `Palette.xaml`, and a screen names it there. A test fails
  for a color written into a screen or a fill whose words are not given their own color, and
  holds words to 4.5:1 and edges and marks to 3:1 on what each is drawn on.
- **A text field is drawn as a drop-down is:** the same rounded edge, 3.1:1 or more on every
  background it is on, and thicker in the accent with the keyboard.
- **A site's accent stays the site's.** What is on it changes: its words are white where that
  is 4.5:1, or else black; as an edge or a bar it is darkened until it is 3:1; a chosen row's
  tint is paled until the row's words can be read.
- **With a contrast theme on, the theme's colors are used, and only in its own pairs:** the
  page, buttons, and what is chosen each have a color and the color for words on it. A chosen
  row turns all of its words and marks with it, and a button that is on is filled. Gumption
  follows a theme turned on, off or changed while it runs.
- **In a contrast theme, red, amber and green are gone,** and the shapes and words of D53
  say it alone.
- **The label stays black on white.** It is a picture of what will print.
- **`--contrast <theme file>` shows the screens in a theme's colors without turning it on,**
  since turning one on changes the whole computer. It is for checking a screen (`tools/ui`).

Read directly on 2026-12-27:
- WCAG on [non-text contrast](https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html)
  (1.4.11): 3:1 for what is needed to find a control, against the color beside it. A button
  whose words show it is one needs no edge. An edge that is Windows' own and not changed is
  exempt, so the old fields may have passed by the letter; they were still hard to see.
- [Microsoft on contrast themes](https://learn.microsoft.com/en-us/windows/apps/design/accessibility/high-contrast-themes):
  "Do not mix incompatible foreground/background pairs"; do not use the gray of disabled text
  for secondary text; and a list row whose words set their own color is a common failure,
  since they do not turn with the row.
- [WinUI's styles](https://github.com/microsoft/microsoft-ui-xaml/tree/main/controls/dev/CommonStyles):
  in a contrast theme a chosen row and the main button take the highlight pair.
- [WPF's source](https://github.com/dotnet/wpf/blob/release/10.0/src/Microsoft.DotNet.Wpf/src/PresentationFramework/MS/Win32/UxThemeWrapper.cs):
  in a contrast theme it draws its own controls in its Classic style, which takes Windows'
  colors, so scroll bars and check boxes follow without help.
- The four themes' colors, from the files Windows 11 keeps them in.

Our own judgement: that an accent is adapted rather than refused, and that a disabled button
is dimmed in a contrast theme as it is without one.

Ruled out:
- **refusing or warning of a pale accent**: it is the business's color, and what is on it can
  give way instead;
- **a dark mode or a contrast setting of Gumption's own**: Windows has one that every program
  shares;
- **taking the colors once, at the start**: a theme can be turned on by a key press, mid-day;
- **Windows' text size** in the same change: every screen's layout has to make room for it.
- **Reopen when:** someone who uses a contrast theme finds something that cannot be told
  apart, or a site finds its accent changed too far.

## D57. Text is as large as Windows' text size setting asks

*Built 2026-12-27. The last part of the review Tyler Vigario asked for, after D54 to D56.*

Windows has a setting that makes only text larger, from 100% to 225%. WPF gives it to text
with no size of its own, and nearly all of Gumption's has one, so someone who turned it up
got the same small text here. The screens also had no room for more: a picker 52 px high cut
its second line, and the quantity's keys shrank to slivers to keep Print in view.

- **Every size of text is in one file,** `TextSizes.xaml`, and a screen names it there. A
  test fails for a size written into a screen, and for a height in pixels on anything with
  words, which fits today's text and cuts larger text.
- **Larger text grows by a smaller share.** At 225%, 14 becomes 27.5 and 34 becomes 44.5:
  WinUI's own curve for the same setting. Sizes keep their order, so a heading still looks
  like one.
- **Words wrap rather than being cut:** pickers, buttons, headings and product names. A
  product's name keeps to one line at 100%, for a list that shows more, and takes as many as
  it needs above that. What was limited to a few lines at 100% still holds as many words. The
  station's caution keeps three lines, since a tap opens it in full.
- **A screen arranges itself by how much text fits,** not by its width alone, so the layouts
  for a narrow screen come sooner with larger text.
- **The station scrolls as a last resort.** Its keys keep the height of their numbers, and
  where that no longer fits, as at 225% on an 800x600 screen with products ticked, the
  working area scrolls rather than crushing them.
- **At 100% nothing moved.** Pictures of the screens before and after, at 800 x 552, are the
  same pixel for pixel but for the station's, whose letters are smoothed a little
  differently since it is now in a scroll viewer.
- **It is followed while Gumption runs,** as contrast themes are (D56).
- **The label does not change:** its sizes are the design's, and the law's.
- **`--textSize <percent>` shows the screens at a size without setting it in Windows,** for
  checking a screen (`tools/ui`).

Read directly on 2026-12-27:
- WCAG on [resizing text](https://www.w3.org/WAI/WCAG22/Understanding/resize-text.html)
  (1.4.4): up to 200% without losing content or function. For software that is not a web page,
  [WCAG2ICT](https://www.w3.org/TR/wcag2ict-22/) reads it as up to what the platform's own
  setting does where that falls short of 200%, and accepts headings that grow by less.
- [Microsoft on text scaling](https://learn.microsoft.com/en-us/windows/apps/design/input/text-scaling):
  100% to 225%; wrap text, give controls no absolute size, and do not scale symbols that are
  drawn as letters.
- [Microsoft on the factor](https://learn.microsoft.com/en-us/uwp/api/windows.ui.viewmanagement.uisettings.textscalefactor):
  "the larger text is, the less it's affected by scaling". The curve is from
  [WinUI's source](https://github.com/microsoft/microsoft-ui-xaml), `GetScaledFontSize` in
  `TextFormatting.cpp`.
- [Windows Forms' source](https://github.com/dotnet/winforms/blob/release/10.0/src/System.Windows.Forms.Primitives/src/System/Windows/Forms/Internals/ScaleHelper.cs):
  it reads the setting from the registry, where Gumption reads it too.

Second-hand: that WPF has no way to give a size that follows the setting, and why text with
no size does, from [its open issue](https://github.com/dotnet/wpf/issues/3701).

Our own judgement: that symbols on keys do grow, since here they are the key's only word;
where each layout changes over; and that the station's scrolling is better than smaller keys.

Ruled out:
- **enlarging the whole window**, as display scaling does: at 225% a 1024x768 screen has the
  room of 455 x 341, and Windows offers that separately;
- **one multiplier for every size**: headings and the quantity would take the room the small
  text needs;
- **the documented Windows Runtime class** for the setting: every Gumption would carry the
  Windows SDK's projection to read one number;
- **a text size of Gumption's own**: Windows has one that every program shares.
- **Reopen when:** someone who uses larger text finds something cut or out of reach, or
  Windows moves the setting.

## D58. Checks says what is wrong once, with the products it is wrong of

*Built 2026-12-27. Found in the review Tyler Vigario asked for (D54 to D57): the Design
screen's Checks said "4 to review" and listed nothing.*

It listed only the labels that cannot print, a line for each, with the first thing that
stopped it. What needed a look was counted and never said, though the station says it for a
product at a time (D53). Listed the same way, a design that leaves out one statement would
give the same line for every product.

- **A reason is given once,** with its mark and how many products it is said of. A design is
  changed for a reason, not for a product.
- **What stops a label comes first,** then what is worth a look, each with the most products
  first.
- **Findings are one reason when their first clause is the same,** which is what the station
  shows in brief (D53). So what differs from product to product comes after it: `does not
  fit; 1833 characters need 4.549"` and `does not fit; 1852 characters need 4.706"` are one
  reason, and each product has its own figures beside it.
- **A reason opens to the rule and its products, and a product is shown** in the preview,
  with the element at fault chosen on the label.
- **A label that cannot print is under what stops it alone,** as at the station.
- **A hundred products are listed under a reason, and the rest counted.** A few show what is
  wrong, and the preview's own list has every product.
- **What was found is of the design as it was checked.** Once the design, its stock or the
  station is changed, the list says so; the check is not run again by itself. Another design
  or station chosen clears it, also while a check runs, whose result was shown under
  whichever design was then on the screen.
- **The keyboard is on the button again once the check ends,** so the Tab key goes on to what
  was found. Heard with Narrator on 2026-12-27: it had been left on the tabs, and Tab started
  from the first of them.
- **The tab is one page that scrolls,** as the others are. Its two lists shared what room
  there was, which at 800 x 552 was one row each.

Read directly on 2026-12-27:
- [Google Search Console](https://support.google.com/webmasters/answer/7440203) lists why
  pages are not indexed, a row for each reason, apart from what "didn't prevent page
  indexing, but we recommend that you fix"; a row opens the pages it affects, "limited to
  1,000 rows".
- [Accessibility Insights](https://accessibilityinsights.io/docs/web/getstarted/fastpass/)
  gives the failures of each rule as a number, "a rule can be expanded to show information
  about its failed instances", and choosing one highlights it in the page.
- [Google Merchant Center](https://support.google.com/merchants/answer/12153802), on a shop's
  whole product list: products that need attention are filtered by what needs it, and an
  issue's page has examples of the products and the steps to resolve it.
- [Visual Studio](https://learn.microsoft.com/en-us/visualstudio/ide/reference/error-list-window):
  opening an entry goes to where the error is.
- [W3C's accordion pattern](https://www.w3.org/WAI/ARIA/apg/patterns/accordion/): the heading
  is a button, worked by Enter or Space, that says whether its part is open. WPF's `Expander`
  says it to a screen reader; a button that is pressed or not does not.
- [Microsoft on list views](https://learn.microsoft.com/en-us/windows/win32/uxguide/ctrl-list-views):
  "avoid presenting empty list views". Validation says when it has nothing.

Second-hand, from a search's summary, since Adobe refuses the page: InDesign's Preflight
panel sorts errors by category, and its page number goes to the item.

Our own judgement: the hundred; choosing the element as well as the product; and saying that
a check is old rather than running it again.

Ruled out:
- **a line for each product**, with all that is said of it: the same words down the list, and
  what is wrong of one product only is lost among them;
- **checking again after every change**: at a site with hundreds of products each letter
  typed would start hundreds of labels;
- **three lists, for reasons, products and validation**: there is no room for a third on a
  small screen.
- **Reopen when:** a design has so many reasons that the list needs a filter, or two
  different faults are found under one.

## D59. Each message is said once, and a search says what it found

*Built 2026-12-27. Heard in Windows 11's Narrator, which Tyler Vigario let run on his
computer while he was away from it: the last part of the review he asked for (D54 to D58).*

D55 was built from what the guidance and the sources say, and tried with a program that
listens as a screen reader does. Narrator read most of it as meant. It read three things
wrong: why a label will not print was said three times over, with "list of 1, scroll bar at
0%, disabled"; what is worth a look and the run's button were each said twice; and a search
said nothing, so that whoever typed it had to go and count.

- **Only a text is announced as a change to itself.** Narrator answers that by reading the
  element and all there is in it: for a text its words, for a list each of its rows and its
  scroll bars. A list or a button sends a notification instead, which has the words to say.
- **"Will not print" is said in brief,** as what is worth a look was (D53). The measurements
  and the rule stay on the screen, to be read.
- **A search says how many it found, once the typing has stopped for a second:** `3 of 11
  products for "mix"`. The search is in it, so that a letter which leaves as many is
  answered too. Cleared, it says how many there are.
- **A search that finds nothing says so on the screen as well,** where there was an empty
  list.
- **A search leaves the chosen product as it was.** Clearing the search said again what the
  product needed, and that led to a fault anyone could meet: the list is emptied to be filled
  again, so the product was chosen anew, its quantity back at 1 and its lot gone. Someone who
  chose a product, entered 12 and cleared the search printed one.
- **A button with a sign beside its word is named by the word:** "Designs", not the sign and
  the word. A test had held only those with a sign alone to it.

Left as it was:
- **The run's first line is heard twice as it opens.** Gumption says it once, and Narrator
  reads a window that opens by itself. NVDA's source does so for a window marked as a
  dialog, which the run is not, so without ours it might not be heard there.
- **A key of the number pad is "1, button",** with nothing to say which pad it is of: the
  quantity it makes is said as it is pressed.

Read directly on 2026-12-27:
- WCAG's [status messages](https://www.w3.org/WAI/WCAG22/Understanding/status-messages.html)
  (4.1.3) gives a search's "5 results returned" as an example of what is to be announced; the
  list of results itself is not.
- [Microsoft on the notification event](https://learn.microsoft.com/en-us/archive/blogs/winuiautomation/can-your-desktop-app-leverage-the-new-uia-notification-event-in-order-to-have-narrator-say-exactly-what-your-customers-need):
  it has Narrator say given words, and used too often it is soon "irritating". It is there
  [from Windows 10 1709](https://learn.microsoft.com/en-us/windows/win32/api/uiautomationcoreapi/nf-uiautomationcoreapi-uiaraisenotificationevent);
  before it nothing listens for one, and these messages are not said.
- [Its order](https://learn.microsoft.com/en-us/dotnet/api/system.windows.automation.automationnotificationprocessing?view=windowsdesktop-10.0):
  "Don't interrupt the current notification", and of several from one source keep "the most
  recent".
- [NVDA's source](https://github.com/nvaccess/nvda/blob/master/source/NVDAObjects/UIA/__init__.py):
  it says a notification's words, for the program in front.
- [GOV.UK's autocomplete](https://github.com/alphagov/accessible-autocomplete/blob/main/src/status.js)
  announces its number of results 1.4 seconds after the last letter.

Our own judgement: one second, and what to say.

Ruled out:
- **a hidden text for each message**, announced as a change to itself: a screen reader finds
  it when it reads the screen, beside the same words in what it is a copy of;
- **a count of what is found on the screen**: the list shows it to who can see it, and at
  800 x 552 a line for it is a product fewer;
- **saying the count at each letter**: it is spoken over the letters being typed.
- **Reopen when:** someone who uses a screen reader finds the count too late or too often, or
  NVDA is heard to say one of these otherwise.

## D60. A step of the setup is heard as it opens, and a message heard once is heard again

*Built 2026-12-27. The rest of what D59 left unheard in the review Tyler Vigario asked for:
the guided setup, the PIN, a print that fails, and the windows the menu opens.*

Pressing Next in the guided setup changed the page and said nothing. The keyboard stayed on
Next, which is after everything the page asks, so the Tab key went on to the header and
round again to reach the page's first question.

These were found with a program that listens as a screen reader does. Narrator was then run
again, and said each step as its page opened, "NOT PRINTED" with why, "That is not the PIN"
both times it was refused, and the label's own words, in order.

- **The keyboard goes to the heading of the page that comes up**, forward or back and as the
  setup opens. A screen reader says it, "Step 2 of 8: Where the setup comes from", and the
  Tab key goes on to what the page asks. The Tab key does not stop at the heading itself.
- **Not to the page's first button or field:** an Enter pressed once too often would work it,
  and on one page that prints a label.
- **A line under the heading shows the keyboard is on it,** only when a key moved it there,
  as the outline does (D54). An outline needs room at the heading's left, which would put
  every heading out of line with its page.
- **Next pressed again with the same thing missing says so again.** The words had not
  changed, so nothing was said, as if Next did nothing. The same for OK in the PIN's window
  with nothing entered, and for a test print that ends as the last one did.
- **With everything unticked, or a run printed, the keyboard goes to the search.** Review and
  Clear are gone then, and it was left on nothing.
- **A list that is read at once does not say it is being read,** only what it found. Orders
  and Printed labels each said their line twice.

Read directly on 2026-12-27:
- [Tests with people with disabilities](https://www.gatsbyjs.com/blog/2019-07-11-user-testing-accessible-client-routing/)
  of ways to change a page in place: "Focusing on a heading was found to be the best
  experience, as it would save time and make it clear what happened".
- [W3C on forms of several pages](https://www.w3.org/WAI/tutorials/forms/multi-page/): "Each
  step should inform the user about the progress they are making", and before anything else.
- [Microsoft on wizards](https://learn.microsoft.com/en-us/windows/win32/uxguide/win-wizards):
  "Step X of Y" on each page. It does not say where the keyboard goes.

The first two are about web pages. Nothing read on programs says otherwise. Our own
judgement: the search, for a keyboard left on nothing.

Ruled out:
- **saying the step and leaving the keyboard on Next:** it is heard, and the way back to the
  page is as long as before;
- **Enter for Next anywhere on a page:** it also answers a field, such as a new station's
  name, whose own button is beside it.
- **Reopen when:** someone who sets up a station by keyboard finds the way from a heading to
  Next too long on a page they have nothing to change on.

## D61. A database password is kept at once, never lost without asking, and a refused one is said

*Built 2026-12-27. Tyler Vigario said that the password for the database connection is
forgetful, and asked whether warnings would help. It had never been gone after a Save.*

A password that was saved did stay in the computer's settings. Five things made it look
forgotten, or lost it before it was saved:

- typed, and then lost with no question by closing, by reading again, and by looking at
  another station;
- kept only by the window's Save, which on a computer following a shared setup says
  Publish, as if the password were going to every station;
- once saved, asked for by an empty field, with a small line under it;
- saved, and not used: the station went on with the password it had loaded with, until it
  was reloaded or restarted, unless something else was saved with it;
- refused by the database, and the station said only that its items came from its copy.

So:

- **Keep password, beside the field, keeps it at once,** in this computer's settings and
  nowhere else, whatever else on the window is not saved. Enter in the field does the same.
  Forget password forgets it at once too, after asking, since it cannot be brought back.
  Save, and Next in the guided setup, still keep one that is typed.
- **One that is kept is shown as kept, with no field.** Change password brings the field;
  until another is kept, the station goes on with the one it has.
- **What is typed stays** while another station is looked at and when everything is read
  again. Closing, opening the setup, and installing an update ask or wait, as they do for
  any change not saved. So does a computer's own file dropped with "Use the station's list",
  which was lost in the same way.
- **A Test that reads the list with a password not kept says so.**
- **The station loads again when Stations closes,** if a password was kept there.
- **A sign-in that fails is said on the station, above its status bar, while it lasts:**
  what is wrong, and the time its products and prices are from. Where the password is
  entered was said too; it is a button now (D65). A database that is only out of reach is
  not said there. That passes by itself, and nobody at the counter can do anything about it.
  Nor is a Windows sign-in that is refused, which no password kept here would put right.
  It is short, and the status bar then leaves out that the items are from the copy: at
  Windows' largest text on the smallest window, a longer one left no room for the products.
- **It does not say that the password is wrong.** SQL Server does not tell. It says that
  the user name or password was refused.

Read directly on 2026-12-27:
- [Grafana's field for a secret](https://github.com/grafana/grafana/tree/main/packages/grafana-ui/src/components/SecretInput),
  its source and guide: one that is kept shows "configured" in a field that is switched
  off, with a Reset button beside it.
- [Microsoft on ODBC's SQLDriverConnect](https://learn.microsoft.com/en-us/sql/odbc/reference/syntax/sqldriverconnect-function):
  SQLSTATE 28000 is a user, a password or both that the database refuses.
- [Microsoft on SQL Server's error 18456](https://learn.microsoft.com/en-us/sql/relational-databases/errors-events/mssqlserver-18456-database-engine-error):
  "the error message that is returned to the client deliberately hides the nature of the
  authentication error".
- [PostgreSQL's error codes](https://www.postgresql.org/docs/current/errcodes-appendix.html):
  class 28, with 28P01 for a password. The source of
  [its ODBC driver](https://github.com/postgresql-interfaces/psqlodbc/blob/main/connection.c)
  gives any connection that fails 08001, a server not reached, so with it a refused
  password is not told apart.
- [Microsoft on confirmations](https://learn.microsoft.com/en-us/windows/win32/uxguide/mess-confirm):
  a question before closing is for changes that matter. A password someone went to fetch is
  one.

Our own judgement: the wording, that the station says it above the status bar, and that
Forget does not wait for Save.

Ruled out:
- **a warning alone,** beside a field that still loses what is typed in it;
- **Test keeping a password that works:** a Test changes nothing, and people test one they
  do not mean to keep;
- **dots in the field for one that is kept:** they read as something typed, of that length;
- **reading a driver's words for "password" or "login":** they are in the database's
  language, and change between versions.

- **Reopen when:** a site's database is one whose driver does not give class 28, or a
  computer runs as stations whose databases need different passwords. It keeps one.

## D62. A computer's settings are kept twice, and lost ones are never guessed at

*Built 2026-12-28. Tyler Vigario agreed to it after D61, which had found that Settings,
saved over a file it could not read, dropped the database password without a word.*

It was worse than that. A station whose `settings.json` was damaged became the site's
default station: a second store's computer was ready to print the first store's products and
prices, with its PIN gone. The only sign was "1 warning in the preflight tool". One that
followed a shared setup would have gone back to a setup of its own, however old. And a file
that another program held open stopped the load with an error nothing caught.

- **What Gumption saves is on the disk before it takes the old file's place.** It was
  written beside and renamed, which keeps a program that stops from leaving half a file.
  The power is another matter: Windows holds what is written in memory for a while, so the
  new name can be on the disk before what the file holds. The settings, stations, designs,
  offline copies, saved runs, what has printed of the orders and the copy of a shared setup
  are all written so now. Files only copied from place to place are not: fonts as they are
  added, the starter on a first run, and a design kept for Earlier versions. Nor is a
  publish, whose readers check its hash.
- **A copy of the settings is kept,** written with each save. A damaged or missing file is
  put back from it and the status bar says so, once. It is the last save, not the one
  before: an older one may name another station.
- **A damaged file is put aside, not written over.** It may be one written by hand with a
  comma missing.
- **With neither to read, nothing prints.** The station says what is not known. No save
  takes the place of settings nobody could read, and Set up this computer again begins them
  again, on purpose. Until the setup has asked which station it is, the site's default is
  not taken for it, even if the setup is closed half way.
- **No PIN is asked for that.** Which one it was is lost too, and whoever can use the
  computer can already change the folder the settings are in. A PIN the site sets for all
  its computers still guards the setup itself.
- **The Design screen says what stopped it.** Opened alone, it does not know whose designs
  to open, and Set up there begins the settings again too. What was wrong with any setup
  that would not load had been listed there and wiped a moment later. It stays listed now.
- **A file that only cannot be opened is not damaged.** Its copy is read, and nothing is
  changed. With no copy the station waits for it, and Reload tries again.
- **A missing file is put back too,** though someone may have deleted it to start again. A
  disk check or a virus scanner takes a file the same way, and a wrong store's label costs
  more than deleting a folder as well. The status bar and the guide say which.
- **The copy and the damaged files are in a folder of their own, `settings-kept`.** A
  computer's own setup can be the folder its settings are in, and publishing it leaves the
  machine's files out by name. A copy under a name of its own would have been published to
  every station, with the password in it.

Read directly on 2026-12-28:
- [Chromium's writer for its settings](https://github.com/chromium/chromium/blob/main/base/files/important_file_writer.h):
  "create, flush, rename", and it "is not a valid substitute for file integrity checks and
  recovery codepaths for malformed files".
- [Chromium's reader of them](https://github.com/chromium/chromium/blob/main/components/prefs/json_pref_store.cc):
  a file that cannot be read is moved aside, with `.bad` for its ending.
- [Firefox's](https://github.com/mozilla-firefox/firefox/blob/main/modules/libpref/Preferences.cpp):
  a file that cannot be read is copied to `Invalidprefs.js`; a note there says the person
  should be told.
- [Microsoft on what Windows holds in memory](https://learn.microsoft.com/en-us/windows/win32/fileio/file-caching),
  [on .NET's Flush](https://learn.microsoft.com/en-us/dotnet/api/system.io.filestream.flush),
  which can clear "all intermediate file buffers", and
  [Raymond Chen, 2017](https://devblogs.microsoft.com/oldnewthing/20170510-00/?p=95505):
  "you can rely on FlushFileBuffers committing your changes to physical disk".

Second-hand, from a search: people on Subversion's developers' list found files of zeros
after a power cut, written and renamed with no flush. Both browsers go on with empty
settings. That suits a browser, and not a label printer. Keeping a copy, and refusing to
print with neither, are our own judgement.

Ruled out:
- **going on with the site's settings and a clearer warning:** the labels are wrong all the
  same, and staff at a counter print past a warning;
- **only refusing to save over a damaged file:** it keeps the password from being lost, and
  leaves the station printing as another;
- **several older copies to choose from:** nobody at a station could say which was right;
- **a copy of the settings on the shared site:** they are the computer's own, and its
  secrets are encrypted for it alone.

- **Reopen when:** a station's settings are lost in use, copy and all, or a save is slow
  enough on a store's computer to be noticed.

## D63. What stops something looks the same on every screen, and waiting is not an error

*Built 2026-12-28. Tyler Vigario asked why warnings were in a box and errors were not, and
said yes to this shape.*

There was no reason. What stopped a label was small red text from the first version. The
amber box was made for warnings seven weeks later (D53), and the red text was left as it
was, so the lesser message was the easier one to see. Other screens had red and orange text
too, told from the rest by color alone.

- **One note under the label**, whatever it has to say: in a box, with the mark from the
  product list, starting "Will not print:" or "Prints, but:". In brief, and in full at a tap.
  Four lines of red are now one or two, and the label keeps the room.
- **A label that waits for staff to enter something is not an error.** Its note is plain,
  with the gray ring: "Not ready to print: Lot code is not entered". It had been red as soon
  as the product was picked, before anyone could have typed the lot. The same goes for a
  weight, and for which of a numbered set to print again. An answer the label does not take
  yet, such as "7-" on the way to 7-12, is shown so too, or the note would turn red while
  someone typed. So is a shared setup's address, until Try it or Save finds it wrong.
- **When something is also wrong, that is said first**, in red, and then what is not entered.
- **Every screen marks the same way.** An octagon is beside whatever stops something and a
  triangle beside what needs a look. A message that stands alone is in a box; one beside its
  own field or in its own row is a line. A line that says what an action did has the octagon
  when it did not do it.
- **One part draws them all**, `Notice`, so that a new screen need not remember. Tests refuse
  words in either color with no mark beside them.
- **"Required" beside an empty value is no longer orange.** It is there before and after the
  value is filled in, so it is help. The value left empty is said at the top, in red.
- **A product list this computer cannot read is amber in Stations**, which can be saved all
  the same: the station's own computer may read it. The guided setup, which needs the list,
  says in red that it will not go on.

Read directly on 2026-12-28:
- Microsoft, on [icons](https://learn.microsoft.com/en-us/windows/win32/uxguide/vis-std-icons):
  "in-place errors always need error icons. Otherwise, such non-modal feedback would be too
  easy to overlook", and "In-place warnings always need warning icons to distinguish them
  from regular text". It tells the two apart as D53 does: an issue that "blocks the user from
  proceeding" is an error.
- Microsoft's [InfoBar](https://learn.microsoft.com/en-us/windows/apps/design/controls/infobar)
  is one control, whose severity sets its color and its icon.
- Nielsen Norman Group, on [hostile
  patterns](https://www.nngroup.com/articles/hostile-error-messages/): "Display error
  messages only after the error has been made", and keep red text and warning symbols "for
  critical system-status messages". Its
  [guidelines](https://www.nngroup.com/articles/error-message-guidelines/) ask for
  "noticeable, redundant, and accessible indicators".
- W3C's [F81](https://www.w3.org/WAI/WCAG22/Techniques/failures/F81): it fails WCAG 1.4.1 to
  identify "required or error fields using color differences only".
- [Carbon](https://carbondesignsystem.com/patterns/notification-pattern/),
  [USWDS](https://designsystem.digital.gov/components/alert/) and
  [GOV.UK](https://design-system.service.gov.uk/components/error-message/): the first two
  have one component for every status, and the last a red message right by the field.

Ours, and not from a source: the gray ring for waiting, the three openings, and boxes only
for what stands alone.

Ruled out:
- **plain text for warnings as well**: neither would be seen;
- **red for a missing lot**: a design that asks for one would show an error at every product,
  and staff would learn to pass over the red that matters;
- **a box around every message**: beside a field or in a row, the place already says what it
  is about, and a page of boxes has nothing that stands out;
- **a dialog for what stops a label**: Print is already off, and there would be one more
  thing to dismiss at every such product.
- **Reopen when:** staff take the plain note for a fault, or miss a red one.

## D64. A station looks for newer designs as it is used, and keeps what staff have begun

*Built 2026-12-28. Tyler Vigario expected what one computer publishes to reach the others
promptly. He judged ten minutes between checks reasonable, thought being told of a publish
better still, and doubted that every kind of location could do it. He said yes to this
instead.*

A station looked every ten minutes (D8). One left alone need not be current; the next label
must be. A correction could miss ten minutes of labels at a busy counter. An open Design
screen never looked, so someone could work for an hour on designs replaced meanwhile, and
learn of it at Save.

- **Picking a product looks**, if nothing has looked for a minute. That is the shortest time
  a site can set `checkMinutes` to, so a busy counter asks no more often than a site could
  have it ask. `checkMinutes` stays, at ten, for a station nobody is using.
- **Nobody waits for it.** The label is shown, and prints, from the copy here. A location
  that is slow or away costs the counter nothing. So a label printed at once may still be
  the old one, and the next is not.
- **A load nobody asked for undoes nothing.** Every load had emptied the screen, which with
  one each ten minutes at most was seldom met, though a price changed in the list did it
  too. Now the rows of the list are renewed where they are, so the list, the field being
  typed in and the keyboard keep their places. The product, how many, the answers (D26),
  the day and a ticked label's tie to the run all stay.
- **What cannot stay as it was is let go, not altered**, as in D27: a product no longer in
  the list, a design chosen by hand that has gone, a day no longer allowed. A product on its
  own design goes to whichever design is now its own.
- **If the label on the screen changed, the status bar says so**, and only then: not when
  another product's price did. It is judged by the label's words and by its dots, allowing
  16, since on some computers two drawings of one label differ by one or two.
- **What a check finds during a print is loaded as the print ends**, not at the next check,
  and does not talk over what became of the print.
- **The Design screen looks as often as a station, and when someone comes back to it.** With
  nothing unsaved there it opens the newer designs, on the same design and element. With
  something unsaved, it says who published and when, and Publish adds it to theirs (D73).
  The screen's other messages called that button Save, which it is not on a shared site.
  Words half typed, an element held, or a window open over it are not changes yet, but
  opening other designs would lose them, so it only says so then too.
- **The working copy is replaced whole or not at all.** It was emptied and then filled, so
  one file in use could leave part of it, which passed for changes made here that Save would
  publish. That matters more now that it happens unasked.

Read directly on 2026-12-28:
- Loftware's label software [checks the label file "for changes for each Open Label
  action"](https://help.loftware.com/cloud/Automation/Performance-and-Feedback/Caching-Files.html),
  and loads a newer one by itself. For files on a share it has an interval, "the time interval
  that you allow the system to use the old version of the file".
- [RFC 5861](https://www.rfc-editor.org/rfc/rfc5861.html), on web caches: a stale copy is
  served while a newer one is asked for, "without blocking".
- Visual Studio has [a
  setting](https://learn.microsoft.com/en-us/visualstudio/ide/reference/documents-environment-options-dialog-box)
  for files changed under it: "Reload modified files unless there are unsaved changes".
- Amazon S3 [sends its events](https://docs.aws.amazon.com/AmazonS3/latest/userguide/EventNotifications.html)
  to a topic, a queue, a function or an event bus, each of which a site would have to set up.
- Microsoft's
  [FileSystemWatcher](https://learn.microsoft.com/en-us/dotnet/fundamentals/runtime-libraries/system-io-filesystemwatcher)
  can "lose track of changes in the directory".

Ours, and not from a source: the minute, keeping what was begun, and the 16 dots, which are
those a test already allowed. That SFTP, FTP and WebDAV have no way to announce a change was
not looked up.

Ruled out:
- **being told of each publish**: only some locations can, each its own way and with more to
  set up, and a station would still have to check in case a message was lost;
- **checking every minute by default**: ten times the requests all day, for stations nobody
  is using, and still up to a minute late;
- **looking before each print, and waiting for the answer**: the one moment when staff cannot
  wait, and a location that is away would stop the counter;
- **leaving the newer designs until staff finish**: they would print the very label that was
  corrected;
- **asking on the Design screen before opening newer designs**, with nothing there to lose;
- **a setting for the minute**: nobody has needed another.
- **Reopen when:** a location charges for or limits requests so that one a minute matters, a
  label is printed wrong in the second or two before the check answers, or staff are put out
  by a label changing under them.

## D65. What stops a station is shown with the screen that can put it right

*Built 2026-12-28. Tyler Vigario reported that with its SQL Server out of reach, a station
offered Sharing, and not Stations, where the item list's connection is.*

When nothing can print, the station's screen gives way to what is wrong. Under it were always
the same two buttons, Reload and Sharing, whatever it was. Sharing says where the setup comes
from. It cannot put right a list that does not answer. Stations could be opened from the
menu, and nothing said so. The heading said that the configuration had errors, when it had
none.

- **The buttons are the screens that can put it right**, opened on it:
  - the product list or the facts table cannot be read: **Stations**, on this station's List,
    where the connection and the file's path are;
  - signing in to the database is what failed: **Password**, the same place with the password
    in view and the keyboard on it. The notice of a refused password (D61), above the status
    bar while the station prints from its copy, has the same button in place of directions;
  - an error in a station: **Stations**, on that station and that part. An error in any
    station stops them all, so it can be another one;
  - an error in a design or a stock: **Design**, on that design;
  - the station this computer was is gone: **Settings**, where another is chosen.
- **Sharing is offered while no configuration has loaded**, after anything likelier. Settings,
  which has Sharing in it, cannot open then. Once one has loaded, it can.
- **What no screen can open gets no button**, such as a file that is not JSON. The message
  names the file.
- **Reload stays, first.** A server that was off for a minute needs only that, and no PIN.
- **The heading says what could not be read**: the product list, or the facts table.

Read directly on 2026-12-28:
- [Microsoft on error messages](https://learn.microsoft.com/en-us/windows/win32/uxguide/mess-error):
  "make sure the proposed solution is likely to solve the problem. Don't waste users' time by
  suggesting possible, but improbable, solutions."
- [Nielsen Norman Group's guidelines for them](https://www.nngroup.com/articles/error-message-guidelines/):
  "guess the correct action and let users pick it from a small list of fixes".
- [Word, when a mail merge's list is gone](https://support.microsoft.com/en-us/office/recover-merge-document-from-disconnected-data-source-6a1b0119-7637-4a73-a718-9cca9df2e96d):
  Find Data Source is a button on the message itself.
- [BarTender's error 6241](https://support.seagullsoftware.com/hc/en-us/articles/360007805294-Error-6241-A-Connection-to-the-Database-Could-Not-Be-Made),
  a database that could not be connected to: its help says which toolbar icon to look for.

Our own judgement: the order, that Reload stays first, and that a button has its screen's
name in the menu, so that it can be found there another day. Password is the exception: it
is the one thing to enter, and Stations does not say so.

Ruled out:
- **every screen's button, always:** most would be wrong turns, which is what Sharing was;
- **the connection edited on the message itself:** it would be a second place for what
  Stations has, with Test, the query and the columns;
- **a button for a list that is only out of reach while the station prints from its copy.**
  The status bar says so. That passes by itself, and nobody at the counter can do anything
  about it (D61).

- **Reopen when:** a station is stopped by something with no button that a screen could put
  right.

## D66. A label with no ingredients recorded is refused, and "none needed" is said

*Built 2026-12-30. Tyler Vigario asked why missing ingredients were only to review, and said
yes to refusing the label and having "none needed" said, after research.*

A product with blank ingredients printed, and was listed to review. D20 held one with no
facts, and took a facts row with blank ingredients to mean that none were needed. That was an
assumption, and it was wrong. At one site, 67 products were linked to a row whose
ingredients were blank. Every one had several ingredients on its earlier label, and nobody
had put them in the table yet. All 67 would have printed as if they had none.

- **An element that prints the ingredients is refused** for a product with none recorded, at
  every station, with a facts table or not. What refuses it says what is missing and where it
  goes: a link to the facts, the facts themselves, the product list or the item values.
- **`noIngredientList`, `yes` or `no`, says that a product needs none.** It is a field like any
  other, so the list, the facts, the item values or a rule can give it. Stations offers it
  where a design prints ingredients. Anything but yes or no is refused, where it is needed.
- **It is the label that is refused, not the product.** A shelf tag prints no ingredients and
  lacks none. D20's hold stopped the tags of every product with no facts.
- **A condition does not hide the gap.** An element there only `when` there are ingredients is
  refused as one that is always there. One whose condition is about something else, and leaves
  it off, is not.
- **Stations shows such products as held**, in Review, each on its own design.
- **A blank `allergens` stays to review.** Many foods have none to say. The allergen list
  proposed in [data-model.md](data-model.md) is where "none" and "not known" part for them.

Read directly on 2026-12-30:
- [21 U.S.C. 343(i)](https://www.law.cornell.edu/uscode/text/21/343): a food is misbranded
  unless its label bears, "in case it is fabricated from two or more ingredients, the common
  or usual name of each such ingredient". So a food of one ingredient is not asked for a
  list, and Gumption cannot tell which those are. Its allergens are still to say: FDA's
  [labeling guide](https://www.fda.gov/media/81606/download), F14.
- [21 CFR 101.4(a)(1)](https://www.law.cornell.edu/cfr/text/21/101.4): how they are listed.
  [101.100(a)(2)](https://www.law.cornell.edu/cfr/text/21/101.100) lets a sign say them for food
  sold from a bulk container, not for a package.
- [FDA's draft guidance, ch. 11](https://www.fda.gov/media/172318/download): "we recommend that
  you put a hold on product labels/packages that you receive, or the product labels that you
  generate yourself, until you compare them to your food allergen label specification".
- [FDA's letter to a peanut packer, 2017](https://www.fda.gov/inspections-compliance-enforcement-and-criminal-investigations/warning-letters/coleman-peanut-company-520807-08022017):
  labels that "fail to bear a complete list of all the ingredients", as misbranded.
- [GS1 in Europe's guideline for food data](https://gs1.eu/wp-content/uploads/2024/01/GS1iEU_1169_Guideline_2.8.pdf),
  4.3: a field of its own says that all the allergen information on the label was given, so
  that what is absent reads as not there, "and the data provider has not forgotten to enter
  the allergen data". A blank is not made to mean it.
- [Loftware's label design program](https://help.loftware.com/cloud/Designer/Dynamic-Data-Sources/Variables/Prompting.html):
  a value can be marked required, and where it is empty "printing cannot start. An error
  message appears."

Found only in a search's summary: that BarTender has no required field of its own, and its
users write a script that cancels the print. Not found: what grocery scale programs do.

Our own judgement: the mark's name; that ingredients which are there print whatever it says;
and that a rule may give it, since which kinds of product need none is a site's to know.

Ruled out:
- **leaving it to review:** a list of what to look at does not stop a label (D20), and with
  no ingredients the check of their words against the allergen statement (D36) reads nothing;
- **a word in the ingredients themselves,** such as "none": it would print, and one site's
  "none" is another's "N/A";
- **taking one ingredient from the name:** "Raw Almonds" may be salted;
- **a setting that turns the check off for a station:** a design without ingredients and a
  rule both say it more exactly, and neither lets a forgotten one through;
- **refusing a product that has ingredients and says it needs none:** a food of one ingredient
  may list it, and the label is right.

- **What follows:** products with blank ingredients stop printing on designs that print them.
  The preflight, and the station's list, show which.
- **Reopen when:** the allergen list is built, since it can say the same for allergens.

## D67. Checks says how much room an element needs to fit the products

*Built 2026-12-30. Tyler Vigario asked for the space on a label to be sized for all the
products, and not to move from one to the next. So whoever draws a design has to know, before
stock is ordered, how tall that space must be.*

A refusal has always said what its one product needs. Checks counted the refusals (D58), and
the height that would do for most of them, or for all, had to be worked out from the report.

- **For each element that is too small for some product,** Checks says its size, how many
  products fit it, and the size that would fit 90%, 95% and all of them. A size that does for
  two of the three is said once, for the larger share.
- **It is measured, for each product, by what prints it:** its own text, in the element's
  face, at the smallest type the element may use. For regulated text that is its floor for
  that product. For the rest it is the size the design gives, or the least it gives. Room for
  larger type is the design's to add.
- **The size is given in the unit the design has it in, rounded up,** so that typed in as it
  reads it is enough. A test does that and checks every label again.
- **An element that fits everything says the most that any product needs,** which is what
  could be spared to another. One whose text is the same on every label has nothing to say.
  Nor has a line that does not wrap and fits: its width is chosen for how large it prints.
- **A line that does not wrap runs out of width,** and text turned on its side stacks across
  the label, so those say how wide. A Nutrition Facts panel says how tall, at its width.
- **What could not be measured is counted,** such as a product with no ingredients recorded
  (D66), since those will need room too.
- **Choosing an element shows it with the product that needs the most.** A few products often
  need far more than the rest, and theirs may be a design of their own.
- **Each element is measured alone.** One that fits 95% and another that fits 95% can leave
  out different products, so the count at the top is the one of labels that print.
- **`tools/Gumption.Preflight` says the same** in its summary, as `room:`.

It changes nothing on the label: an element stays where the design puts it, and text that
does not fit is refused as before.

Read directly on 2026-12-30:
- [DesignMerge](https://meadowsps.hesk.com/knowledgebase.php?article=69), which merges data
  into InDesign: a record whose text does not fit is left out and listed, and one remedy is to
  change "the size of the text frame to accommodate the variable text from any record in your
  data file". It has a [test of the longest lines](https://meadowsps.hesk.com/knowledgebase.php?article=79)
  to find such frames first, and warns that hyphenation and justification "may cause an
  overset for a particular record's data but not for the Longest Lines".
- [A question to Adobe's users](https://community.adobe.com/questions-671/cc-data-merge-check-longest-variable-strings-catch-overset-before-export-828100):
  how to ask InDesign "What is the longest string in this column", to "catch errors before I
  export". The answers are a spreadsheet macro and trying widths by hand.
- [BarTender](https://help.seagullscientific.com/2021/en/Content/HIDD_FITPAGE.htm) and
  [Loftware](https://help.loftware.com/cloud/Designer/Label/Label-Objects/Text-Box.html) resize
  text to its box between limits. Loftware's then shows an error, and "the label is not
  printed". Neither page says what size of box would do for all the data.
- [NIST](https://www.itl.nist.gov/div898/handbook/prc/section2/prc262.htm) on percentiles: a
  value that at most that share of the measurements are less than. Gumption takes the need of
  an actual product, the nearest rank, and does not work out one between two.
- [Garneau and Parkinson, 2007](https://cdl.engr.uconn.edu/asmeda/DAC2007.BestPaper.pdf), on
  designing for people's sizes: the share to fit is chosen "to minimize the amount of
  adjustability or material (and therefore cost) required", and no one has "all dimensions
  belonging to the same percentile". So a few shares are given, and each element's is its own.
- [21 CFR 101.2(d)(1)](https://www.law.cornell.edu/cfr/text/21/101.2): whether a panel has
  space enough is judged without its "vignettes, designs, and other nonmandatory label
  information". Room for the ingredients is to be found there, and not in their type.

Our own judgement: 90%, 95% and all as the shares; that what fits is said too; and leaving
out a line that fits.

Ruled out:
- **going by the most characters:** "MOMMA" is wider than a longer "filli lilli", and lines
  break at words. A test has such a pair;
- **a button that makes the element that tall:** it would lie over whatever is below it. Where
  the room comes from is for whoever draws the label;
- **an average:** about half the labels would not print;
- **one size for the whole label:** it would hide which element is short.

- **Reopen when:** elements can be laid out from each other's size, or a site asks for other
  shares.

## D68. A design no station would load is not shown as one that prints

*Built 2026-12-30. Seen on a design edited by hand: an element with no font took the whole
preview away, and the screen said "Value cannot be null. (Parameter 'key')". Tyler Vigario
asked for it to be put right.*

It was not only a hand-edited file. Clearing the size of a text, or a barcode's narrow bar, on
the Design screen did the same. And the other way about, the screen said in green that a label
prints when no station would load its design: a barcode with no data, text turned 45 degrees,
an element with no width or one that runs off the label.

- **An element that lacks what it is drawn with is refused by itself,** as one that does not
  fit is: named in the element list, with what to give it. The rest of the label is drawn.
- **An element with an error a station would refuse the design for is refused too,** in the
  words Validation has for it. What is wrong with the design or its stock, and with no
  element, is counted in the line over the label, which points to Checks. In full it could
  cover the label.
- **A test print is refused for the same,** and says which element. A label from a design that
  cannot be used proves nothing.
- **It is green only when a station would load the design and print the label.**

Read directly on 2026-12-30:
- [WCAG 3.3.1](https://www.w3.org/WAI/WCAG22/Understanding/error-identification.html): "the
  item that is in error is identified and the error is described to the user in text"; and
  [3.3.3](https://www.w3.org/WAI/WCAG22/Understanding/error-suggestion.html): where a correction
  is known, it is suggested.
- [Microsoft on error messages](https://learn.microsoft.com/en-us/windows/win32/uxguide/mess-error):
  a common fault is "explaining the problem from the code's point of view instead of the
  user's", and a good one gives "specific names, locations, and values of the objects
  involved".
- [Nielsen Norman Group](https://www.nngroup.com/articles/error-message-guidelines/): say
  precisely what is wrong, without jargon, and offer a remedy.

Our own judgement: that the rest of the label is still shown, and that a test print is refused.

Ruled out:
- **a kinder sentence in place of the program's own,** such as "the preview could not be
  drawn": it would name neither the element nor what to do;
- **filling in what is missing,** such as Gumption's own font: the label would look finished
  on this screen and be refused at every station.

- **Reopen when:** an element can want something else that it is drawn with.

## D69. Save refuses a design no station could load, where a station would read it

*Built 2026-12-30. Found while building D68. Tyler Vigario agreed to it that day.*

On a computer with a setup of its own, Save wrote a design with an error, such as a text whose
size had been cleared, and said it was saved. The station there reads that file, and refuses a
setup with an error in it whole, so it would print nothing at all, whatever the product.
A shared site was protected: publishing refuses such a setup.

- **On a computer's own setup, Save refuses it** and writes nothing. It names the design and
  the element, with what to give it, and brings both up. A stock is refused the same way, and
  so is one made too small for a design on it.
- **On a shared site the change is kept on this computer, and not published,** with the same
  words. No station reads the working copy, so unfinished work can wait there. Publishing
  named the fault by its place in the file, such as `templates[a].zones[b]`.
- **One that was broken before stops no other.** A design broken by hand, or by an earlier
  Gumption's Save, does not stop a different one being saved. Save then says that this
  computer's station still cannot load the setup, and why.

Read directly on 2026-12-30:
- [visudo](https://manpages.debian.org/trixie/sudo/visudo.8.en.html), which edits a file read
  live, "will not save the changes if there is a syntax error", and puts the cursor on the
  line where it is. It does let a person save it all the same, "with extreme caution".
- [nginx](https://nginx.org/en/docs/control.html) checks a changed configuration, and if it
  fails "rolls back changes and continues to work with old configuration".
- Label programs that keep drafts let unfinished work be saved, and stations print what was
  published: [Cleverence Label](https://www.cleverence.com/label/docs/management/publishing)
  ("Everyone else keeps the last published version until you publish again") and
  [Loftware](https://help.loftware.com/cloud/ControlCenter/Documents-and-Workflows/Workflows/Label-Production-Approval-Process.html)
  ("Operators can only see published documents").

Our own judgement: that a shared site's working copy is such a draft and a computer's own setup
is not; and that there is no way to save it all the same, which would only stop the station.

Ruled out:
- **refusing on a shared site too,** as Save does a station with an error (D18): a label takes
  longer to draw than a station's fields to fill, and its unfinished work would be lost when
  the screen is closed;
- **saving it with a warning:** the next thing the station did would be to stop;
- **having the station leave out a design it cannot load:** a product that prints on it would
  then print on another, or not at all, and nobody at the counter would know why.

- **Reopen when:** a computer's own setup gets drafts, or people lose unfinished work there.

## D70. Item values can be read from a list kept for something else, as it is

*Built 2026-12-30. A shop moving from a list of its own to its register's database wanted that
list kept up until the move is done. Tyler Vigario said so, and merging this is his yes.*

A register's names are cut short and carry the weight, and it may have no weight of its own,
where the shop's list has both. Item values (D17) are the place for that, but the file had to
use Gumption's names for its columns, and every column in it counted. So the list could not
be used: its item number was `code`, and its price would have replaced the register's. A second
file had to be made from it, and made again with each change.

- **`itemValuesColumns` says which column gives each field,** the item number's among them,
  written as the product list's `columns` are, `a|b` included.
- **With it, no other column is read.** Without it, every column is still the field of its own
  name, so files made for the purpose are read as they were.
- **Stations asks when it must.** A file with no `itemNumber` column brings up the choices
  empty, and nothing is guessed from what a column is called. A newer export of the same list
  keeps the columns chosen.
- **It says which products the station reads are not in the list,** where columns are chosen:
  such a list is meant to have them all. A file of corrections is not, and is not asked to.
- **A chosen column that is gone is said, and holds every product where it gave a statement the
  law requires,** as a file that cannot be read does (D50). So does an item number's column not
  yet chosen.

Read directly on 2026-12-30:
- [Google Merchant Center](https://support.google.com/merchants/answer/15000309?hl=en), of a
  file that adds to a main one: "If a column in your supplemental data source contains ID
  values but has a different attribute header (for example, "SKU"), you may want to map the
  SKU column to the ID". Such a source
  [cannot add or remove products](https://support.google.com/merchants/answer/14990942?hl=en).
- [Power Query](https://learn.microsoft.com/en-us/power-query/merge-queries-overview) joins two
  tables on columns a person picks: "matching column names isn't a requirement". Then the
  person [picks which columns come
  across](https://learn.microsoft.com/en-us/power-query/merge-queries-left-outer).

Second-hand, from a search's summary: programs that keep master data choose the source that
wins field by field, as a customer's name from one system and an address from another.

Our own judgement: that choosing columns leaves out all the rest, and what holds a product.

Ruled out:
- **leaving out only the columns named,** such as the price: a column added to the list later
  would start to print;
- **taking `code` or `SKU` for the item number by itself:** a list may have a supplier's code
  beside the shop's, and the wrong one would give a product another's weight;
- **the shop's list as a second product list:** which of the two says a product is sold, and at
  what price, would have to be settled for every row.

- **Reopen when:** a list must be matched on more than the item number, or a shop wants the
  products missing from it held.

## D71. The item number's column is suggested by the numbers in it

*Built 2026-12-30. Tyler Vigario asked of D70, "shouldnt it match by product number/sku?", and
said yes to this.*

Item values are matched to products by item number alone, but which column of a shop's own list
holds it was asked with an empty box. Gumption has the station's item numbers, so it can look.

- **Stations suggests the column, with its count:** "code" has 326 of the station's 328 item
  numbers. A person presses **Use code**. Until then nothing is read from it.
- **It goes by the values, never by what a column is called.**
- **A column is suggested when:**
  - it holds at least half as many of the station's item numbers as it has filled rows, or as
    the station has, whichever is fewer. So a list that also has items not sold here is found,
    and so is one of a few corrections;
  - at least nine in ten of its values differ from each other, as item numbers do. A count or a
    weight that is also some item's number repeats;
  - it holds at least half as many as the best one does. In one shop's list, a column of
    supplier's part numbers had 52 of the station's 377 item numbers, and the right one all.
- **It is suggested again when the column chosen holds none of them,** as when the supplier's
  number was picked.
- **It waits for the station's list.** A database is read only when Test is pressed, and until
  then the page says what the suggestion waits for.

Read directly on 2026-12-30:
- Microsoft's
  [semantic link](https://learn.microsoft.com/en-us/python/api/semantic-link-sempy/sempy.relationships?view=semantic-link-python)
  suggests how tables join by coverage, "a ratio of unique values in the "from" column that are
  found (covered by) the value in the "to" (key) column".
- [Power Query](https://learn.microsoft.com/en-us/power-query/merge-queries-overview) shows,
  once a person has picked the columns to join on, "an estimated number of matches".
- [Tableau Prep](https://help.tableau.com/current/prep/en-us/prep_combine.htm) lists recommended
  joins, each added by a click.
- [Power BI](https://learn.microsoft.com/en-us/power-bi/transform-model/desktop-create-and-manage-relationships)
  goes by column names, and joins by itself where it is confident.

Our own judgement: the three limits above, tried on real lists of 377 and 565 products and
their makers' files.

Ruled out:
- **choosing it without asking,** as Power BI does: a wrong one would give a product another's
  weight, and the person who knows is there;
- **counting numbers that match but for the zeros they begin with:** they are held as doubtful
  (D50), and a suggestion would say they are sound;
- **suggesting the other fields' columns too:** a name or a weight in the shop's list is there
  because the register's differs, so there is nothing to compare it with.

- **Reopen when:** a list's right column is not suggested, or a wrong one is.

## D72. The parts of a station fold to a line, and all that is read of it is on List

*Built 2026-12-30. Tyler Vigario asked for "better sectioning and orginization in station
editor", and said "continue" to the shape below.*

Stations' sections (D18) had grown as settings were added. On a made-up site with a filter, a
rule and item values, Rules was 9.7 screens tall at 800 x 552 and List 6.5. What a product's
name comes from was asked in both: List had the product list's columns, and Rules the item
values'.

- **Each part of List, Rules and Labels is folded to a line** that says its name, what is set
  in it, and whether it needs a look: "Rows read. Reads the rows where Dept is Bagged: 212
  rows". It opens in place, by a target the width of the page.
- **List has all that is read:** the product list, which of its rows, the item values, and
  which column gives what. **Rules** has what is done to it: the weight, the rules and their
  examples. **Labels** has what is printed, with the two choices of design in one part.
- **One table says which column gives each field:** the product list's, and the item values'
  beside it while only chosen columns of those are read (D70). With little room, or large
  text, the two are one above the other.
- **A part with something to do in it is open when its station is shown:** a problem, a choice
  not made. So is one a person opened, from station to station. Nothing opens or folds by itself
  while a person works, but for the columns, once a list of the shop's own is chosen to read
  them from.
- **A problem is said in its part, and opens it,** with the keyboard on its line. The bar under
  the sections opens the first part with one, and so does an error the station screen leads
  here from (D65).
- **Folding loses nothing:** a field still being typed in is taken.
- **The guided setup shows the product list and the columns unfolded,** in the same panels: it
  asks each once.

Measured on that site with UI Automation, in screens, before and after:

| | 800 x 552 | 1024 x 720 |
|---|---|---|
| List | 6.5, now 1.0 | 4.1, now 1.0 |
| Rules | 9.7, now 1.2 | 5.5, now 1.0 |
| Labels | 3.7, now 1.0 | 2.1, now 1.0 |
| The longest with one part open, the columns | 4.2 | 2.6 |

D18 ruled out expanders on one page, "as long when opened, and what is folded away is not seen".
The first holds only if every part is open, and one is opened to change one thing. The second is
why each line says what is set and whether it needs a look, and why a part that does is open.

Read directly on 2026-12-30:
- [Microsoft, app settings](https://learn.microsoft.com/en-us/windows/apps/design/app-settings/guidelines-for-app-settings):
  an expander for sub-options "keeps the page compact while still surfacing advanced options.
  Avoid nesting expanders deeper than one level".
- [NN/g, accordions on desktop](https://www.nngroup.com/articles/accordions-on-desktop/): they
  suit people who "need only a few pieces of information on the page", and not where the
  audience "requires the majority or all the content on the page". One that hides too well
  suggests "there is no valuable information".
- [NN/g, progressive disclosure](https://www.nngroup.com/articles/progressive-disclosure/):
  "beyond 2 disclosure levels typically have low usability". A part is one, and a rule's card
  within it the second, which is as deep as Stations goes.
- [GOV.UK, accordion](https://design-system.service.gov.uk/components/accordion/): "Accordions
  hide content from the user. Not all users will notice them". Its
  [task list](https://design-system.service.gov.uk/components/task-list/) gives each row a
  status, as each line here has.

Our own judgement: which parts go together, and that a product missing from the item values is
said in the line and does not open the part, since a list may never have them all.

Ruled out:
- **more sections:** five is what fits a strip at 800 wide (D18);
- **a page for each part, opened from its line and closed back:** two moves where one does, and
  the parts beside it out of sight;
- **opening one part folds the others:** the rows read and the columns are looked at together;
- **remembering what was open from one day to the next:** what needs a look is a better guide.

- **Reopen when:** someone cannot find a setting that is folded, or a part grows past what a
  person will scroll.

## D73. A publish sends what it pertains to, added to what is published

*Built 2026-12-30. Told that publishing a design would also send a product list waiting on the
same computer, Tyler Vigario asked: "shouldnt each publish only edit what it pertains to
though?" He said yes to the shape below.*

Publishing sent everything changed in the working copy (D8), whichever screen it was pressed
on. A product list half put right went out with a design, unsaid. And when two people had
published, one of them lost all they had changed, though they had changed different things.

- **Publish on the Design screen sends the designs** and stocks changed, with their pictures and
  fonts. **Publish on Stations sends the stations** changed, with their lists, and the rest of
  the setup.
- **What the other screen has waiting stays,** saved in the working copy. Each screen names,
  under its header and after it publishes, what it sends and what it leaves: "Still to
  publish on Stations: the station "North" (Item values)." Where large text leaves a small
  screen little room, its header counts them instead.
- **It is added to what is published by then.** What others published since stays, and is opened
  here once the publish is done. If someone publishes in the same moment, it is tried again on
  top of theirs.
- **Only what both changed is asked about,** each design or station by itself: publish mine, or
  keep theirs. What waits is not asked about until it is published.
- **What needs something that waits says so, and offers to send both:** a station put on a
  design not published yet, or a design renamed that a station still names. It is found by
  loading the setup as a station would, with what waits and without, so it holds for
  whatever the loader checks. Where a station could not load the setup without it, it is
  both or neither. Where it is only a warning, such as a line of a design the station has no
  words for, it can go alone.
- **Stations still get one whole, checked setup** (D8), so none prints from half a change, and
  each publish still names the one it replaced, which Earlier versions reads (D44).
- **Which files are changed is told by content,** each against its own as it was published.
  A file edited by hand in the working copy counts, and is sent from the screen it belongs
  to. A screen left open keeps to what it opened: a design replaced under it by another
  Gumption on the computer is asked about, not written over.
- **A design with an error no longer stops a station from being published** (D69). It waits.

Read directly on 2026-12-30:
- [Google Tag Manager](https://support.google.com/tagmanager/answer/7059647) has a workspace for a
  set of changes, which "helps prevent teammates from inadvertently publishing someone else's
  unfinished changes". When someone published meanwhile, it [updates "all unmodified workspace
  entities"](https://developers.google.com/tag-platform/tag-manager/api/reference/rest/v2/accounts.containers.workspaces/sync)
  and shows conflicts "for modified entities".
- [Microsoft Fabric's deployment
  pipelines](https://learn.microsoft.com/en-us/fabric/cicd/deployment-pipelines/understand-the-deployment-process)
  send chosen items. An item without what it depends on fails, and a button "automatically
  selects all the related items that provide dependencies to the items you're about to deploy".
- [Webflow](https://webflow.com/updates/single-page-publishing) publishes one page "without
  affecting any other pages, global styles or components", with "a clear summary in the publish
  panel of the changes you made".
- [Figma](https://help.figma.com/hc/en-us/articles/360025508373) lists what changed in a
  library: "uncheck any assets you don't want to publish".

Second-hand: that Adobe Experience Manager's Quick Publish sends unpublished pages the chosen
one refers to, to the surprise of those publishing. The [page that says
so](https://experienceleague.adobe.com/en/docs/experience-cloud-kcs/kbarticles/ka-50736) says it
was written by a program. It is why what is needed is asked about and not added unasked. What
other label programs do was not found out: their guides could not be read.

Our own judgement: that the screen says what a publish pertains to; that a picture is a design's
unless it is the logo; and asking about a warning as well as an error.

Ruled out:
- **listing everything changed, to tick what goes,** as Figma does: a question at every publish,
  when the screen it was pressed on has answered it;
- **sending only the design or station on the screen:** a design renamed, and its stock changed
  with it, are one piece of work, and each would have to be found and sent;
- **listing what is sent and still sending all of it:** it says so, and still sends what nobody
  meant to;
- **merging two people's changes to one design:** a label put together from two would be one
  that nobody had looked at;
- **a publish for each file, without a whole setup:** a station could fetch one between two
  (D8).

- **Reopen when:** one station's changes are to go without another's, someone wants to
  choose what goes, or people often change the same design at once.

## D74. A product's weight or count is on every row of the list, and in what is said of it

*Built 2026-12-30. Tyler Vigario found that the list no longer told one weight of a product
from another, asked for the weight back in it or a choice of columns, and said yes to the
weight on every row first.*

A till's names often carry the weight, such as `SMOKED ALMONDS 14OZ`. A label states it as its
net quantity (D4), so a list kept for labels leaves it out of the name. The product list showed
the name, the item number and the price, so the 14 oz and the 7 oz were then two rows alike.
In two real lists, 137 of 313 products and 175 of 327 had the name of another, up to three to
a name. The weight told every one of them apart.

- **The size is on every row**, always: the count and the weight Gumption already has, as
  `6 count, 3 oz`, or `by weight` for a package weighed as it is packed (D30). There is nothing
  to set up.
- **It is right after the name.** It was built beside the price at first; Tyler Vigario said
  that closer to the name would be easier to scan. A name too long for both is the one cut
  short, so the size is shown even where the name ends with it. On a narrow list the size
  begins the line under the name: of 274 names measured, 800 x 552 cuts 46 short that way, and
  would cut 139 with the size beside them.
- **It is ounces, as recorded.** How pounds are written is the design's choice (D4), and one
  product may be on two designs. The row tells products apart; the label states the weight.
- **It goes with the name** wherever a product is named: Review, saved runs, orders, printed
  labels, changed prices, Checks, a message, the box to tick and what a screen reader says. It
  is left out there when the name says it already.
- **A search finds it.** Every word is looked for in the name and the size, so `almonds 14`,
  `almonds 14oz` and `bars 6ct` each find one. A number alone is an item number, or in the
  name, as before: everything of 14 oz would crowd out item 14.
- **The print log keeps it**, in a `size` column, so a label printed before a weight was
  corrected is still called what it was.
- **Products that still look the same are said**, with the rest of the list's problems: those
  with the name and the size of another, which only an item number and a price tell apart.
- **A row is as wide as the list.** At large text, making the window smaller had left rows
  679 px wide in a list of 292, their ends cut off, since before this. The price would have
  gone.

Read directly on 2026-12-30:
- [ISMP's guidelines for medication
  names on screens](https://online.ecri.org/hubfs/ISMP/Resources/ISMP_Electronic_Guidelines.pdf),
  where picking the wrong strength does harm: "In drop-down menus and search results, the drug
  name, dose/strength, and dosage form are all visible together, without having to scroll left
  to right, or hover to see more details."
- [GS1 Australia](https://www.gs1au.org/services/data-and-content/national-product-catalogue/npc-data-dictionary/data-attribute/trade-item-description):
  in a product's description "suppliers must include the base unit Net Content / UOM".
- [Airtable's users](https://community.airtable.com/interface-designer-12/please-upvote-make-record-picker-in-interface-forms-more-informative-46058)
  of a picker that shows one field find it "very difficult to select the correct record when
  there are similar names", and that fields shown beside it "are not searchable".
- [Baymard](https://baymard.com/blog/ecommerce-search-query-types): people search with a
  product's attributes, size among them, and a search should match an abbreviation with the
  word by "mapping together the different terms".
- [Nielsen Norman Group on proximity](https://www.nngroup.com/articles/gestalt-proximity/):
  "Items close together are likely to be perceived as part of the same group", and "far-away
  items can be easily overlooked by task-focused users".
- [BarTender](https://support.seagullsoftware.com/hc/en-us/articles/360009418094-How-do-you-hide-columns-in-the-Record-Picker)
  has whoever designs the form choose the columns of its record picker, not whoever prints.
- Nielsen Norman Group: users ["rarely utilize fancy customization
  features"](https://www.nngroup.com/articles/the-power-of-defaults/).

Not found: how deli scales lay out their product lists, or a study of how often the wrong
size is picked from a list.

Our own judgement: ounces and not the label's own words; the size before the item number on a
narrow list; that a number alone does not look for a size.

Ruled out:
- **putting the weight back in the name:** the label would state it twice, and in whatever way
  the name was typed;
- **letting the size be hidden:** one person hides it, and the next picks between two rows
  alike. What else a list shows, such as a color or a brand, is chosen for the station (D75),
  and added to at each computer (D76);
- **showing the size only where names repeat:** a row whose weight is missing would look like
  one that needs none, and rows would change as products come and go;
- **a column of sizes beside the price:** they line up with each other, and on a large monitor
  are most of the list's width from the names they belong to;
- **leaving the price to tell them apart:** it changes, and two sizes can cost the same.
- **Reopen when:** a site sells by something other than a weight or a count, such as fluid
  ounces or a length, or sizes that differ by neither.

## D75. A station can have its lists always show more than a product's size

*Built 2026-12-30. Tyler Vigario asked for the weight back in the list or a choice of columns
(D74), and said yes to the weight first and this after it.*

A size tells most products apart, and not all: two shirts differ by color, two sauces by
brand. Which column says so differs from one list to the next, so Gumption cannot know it.

- **`alsoShow` names up to three columns**, or any other fields a product has, in the order
  they are shown. None is chosen to begin with, and nothing asks for one: the name, the size,
  the item number and the price are always shown (D74).
- **It is chosen on Stations**, under List, in **What else the list shows**. Each column is
  offered with a value from it, since a heading such as `CAT2` says little alone. One that
  every row shows already, that holds mostly long text or that is in the facts table is not
  offered (D76).
- **Products that look the same are said there,** with the first column that would tell all of
  them apart, if one does. The list's own problems now point to this choice too.
- **It is a line of its own under the name** on a wide list, so that the size stays right after
  the name. On a narrow one it follows the size, before the item number and the price, which
  go on to another line rather than be cut short.
- **It goes where the size goes** (D74): wherever a product is named, in a search, in what
  counts as looking the same, and in the print log's `size` column. A name that says all of it
  already is left alone. A word must be the name's own word to count: Red is in RED SHIRT, and
  not in SHREDDED WHEAT.
- **A column that is not in the list is a problem said, and stops nothing.** It changes no label.

Read directly on 2026-12-30:
- [Quickbase](https://help.quickbase.com/docs/setting-record-picker-display-fields): its record
  picker can "show fields that help users identify records more easily", and whoever sets it up
  can "select up to three fields that you want to display as columns in the record picker".
- [BarTender](https://help.seagullscientific.com/2016/en/content/Columns_PropertyPage.htm):
  whoever designs the form can "customize the columns that appear in a Record Picker", and is
  warned of "clipping of column data if the control width is narrow".
- [Microsoft's Power Apps](https://learn.microsoft.com/en-us/power-apps/maker/model-Driven-apps/special-field-properties-legacy):
  the columns shown in a lookup of one table "are set to be the first two columns included in the
  default view".
- [Shopify's register](https://changelog.shopify.com/posts/improved-variant-display): fields set
  up for a variant are shown "to provide additional information about the variant such as size,
  color or material".

Our own judgement: three, for the line there is room for at 800 x 552; one line of values with
no headings, since a color or a brand is known on sight; that a column is suggested only where
products look the same.

Ruled out:
- **leaving it all to a choice at each computer** (D76): products that look the same do so for
  everyone, and Stations can only warn of it knowing what every list shows;
- **choosing the columns for the shop:** the first ones in a list are as likely to be a
  department or a tax code;
- **a column on the screen for each, with a heading:** there is no room for one on the smallest
  screen, and on the largest it is far from the name;
- **asking in the guided setup:** most lists need nothing here, and one that does says so.

- **Reopen when:** a list needs more than three to tell its products apart, or people ask what a
  value in the line is.

## D76. Each computer's list shows more columns when someone there asks it to

*Built 2026-12-30. Of D75, Tyler Vigario asked "why as a station setup procedure? shouldnt it
be a view concern?", then what research shows, and said yes to a button on the list.*

D75 put the choice behind the PIN, on Stations, and on a shared site behind Publish. That is
right for what every list must show, and a heavy way for someone to see a department or a
vendor in the list in front of them. D74 and D75 had ruled out a choice at the station because
one person could hide what the next needs. Nobody can hide anything if it only adds.

- **Columns, beside the search, offers the list's columns** to whoever is there, with no PIN and
  nothing to publish. Up to three show, the station's own (D75) counted.
- **It only adds.** The name, the size, the item number, the price and what the station has
  every list show are always there. **Clear** goes back to that.
- **It opens in the place of the label and the keys**, not over the list, so the list is seen to
  change at each tap. It stays open for as many as are tapped, until Done, Esc or a product.
- **The computer remembers it**, for that station, in `columns-shown` beside its settings. The
  counter is shared and nobody signs in, so there is no person to keep it for. A file that
  cannot be read shows the station's columns alone, and stops nothing.
- **A search looks in it**, as in all a row shows. Nothing else changes: messages, Review, the
  print log and the warning of products that look the same have the station's columns only. What
  tells products apart is for the station to say; this is what one list shows.
- **The facts table's columns are not offered**, here or on Stations. Two real lists came to 46
  columns and 41. In each, 31 were the facts table's, half of them nutrients. One worth showing
  can be mapped to a field of the station's own, and is then offered.
- **The search's ✕ moved into its box**, and is there only while there is something to clear.
  At 800 x 552 a third button beside the search would have left it some 120 px of the list's 310.

Read directly on 2026-12-30:
- [Microsoft's guidelines for list
  views](https://learn.microsoft.com/en-us/windows/win32/uxguide/ctrl-list-views): show the most
  useful columns and "allow users to add or remove columns as needed", and "make those settings
  persist so they take effect the next time the list view is displayed".
- Nielsen Norman Group: hiding columns ["must be easy to
  accomplish"](https://www.nngroup.com/articles/data-tables/), and ["many users don't avail
  themselves of customization
  features"](https://www.nngroup.com/articles/customization-of-uis-and-products/), so what shows
  to begin with has to be good.
- [A library system's guide to the program at its
  desks](https://it.westchesterlibraries.org/wp-content/uploads/2025/06/Evergreen-Column-Configuration-Essentials-Guide.pdf),
  the closest use found: "Columns in list displays are configurable in each registered
  workstation. They should be customized and saved for the most common use."
- [That program's own fault list](https://bugs.launchpad.net/bugs/2057692): its menu closed at
  each tap, so "the user has to re-open the dropdown for each column".
- [Odoo](https://www.odoo.com/documentation/18.0/developer/reference/user_interface/view_architectures.html):
  whoever builds a list marks which columns are optional, and those are shown or hidden
  "through a button on the view's header".
- [Visa's design system](https://design.visa.com/patterns/dynamic-table/usage/): "Ensure that users
  cannot hide columns that are essential to the function of the table".
- [Nielsen Norman Group on switches](https://www.nngroup.com/articles/toggle-switch-guidelines/):
  they "should take immediate effect and should not require the user to click Save or Submit".
- [Microsoft's register](https://learn.microsoft.com/en-us/dynamics365/commerce/pos-screen-layouts)
  points the other way: layouts are assigned "at the store, register, or user level", from the
  office. Its staff sign in.

Not found: a study of wrong picks from a list whose columns someone had changed.

Our own judgement: that it only adds; three in all, for the line there is room for; that
messages and the log keep to the station's columns.

Ruled out:
- **a View menu, or an entry in the menu:** two taps away from the list, and it covers it;
- **asking for the PIN:** it changes no label, and Clear undoes it;
- **going back by itself after a while:** a computer at one counter wants the same every day;
- **keeping it in the site:** one computer's choice would be published to the others.
- **Reopen when:** staff sign in to Gumption, or someone needs a column hidden.

## D77. Null in a site's files is refused where it has no meaning

*Built 2026-12-30. Found while building D75: a station's file with `"rules": null`, written by
hand, stopped the preflight with .NET's "Object reference not set to an instance of an
object". Tyler Vigario said yes to fixing it.*

With `null` put in each of 154 places in a made-up site in turn, 51 stopped Gumption with an
error that named neither the file nor the setting. Others loaded without a word: with null for
the facts table's `currentStatus`, labels were refused for having no facts, and the message
pointed at the keys file.

- **It is refused as the file is read,** with the file and the place, and what to do: give the
  setting a value, or take it out to have its default. Null for an entry of a list or a map is
  refused the same way, naming the entry.
- **Where it has a meaning it keeps it.** An offline copy's `refuseAfterDays` is never when it is
  null, and a facts table's `statusColumn` is none. A setting's type says which may be null.
- **One rule covers every setting** (`NullSettings`), as D23's does, and a test tries null in
  each. Designs and a computer's own settings are read by it too. A computer's settings with a
  null in them count as damaged, so the copy kept of them is read (D62).
- **A number or a choice was refused already,** in words such as "Cannot get the value of a token
  type 'Null' as a number". It is said the same way now.
- **A station's file with only `null` in it** is said to have nothing in it. It was passed over.

Read directly on 2026-12-30. Programs do not agree:
- **As if left out:** [Terraform](https://developer.hashicorp.com/terraform/language/expressions/types)
  uses "the argument's default value if it has one", or raises "an error if the argument is
  mandatory". [Kubernetes](https://kubernetes.io/docs/tasks/extend-kubernetes/custom-resources/custom-resource-definitions/)
  prunes a null "before defaulting happens", unless the field says it may be null.
- **As a value:** [.NET 10's own settings
  reader](https://learn.microsoft.com/en-us/dotnet/core/compatibility/extensions/10.0/configuration-null-values-preserved)
  puts null in the property, and 0 or no in one that cannot hold it. Before, it "didn't
  distinguish between null values and missing values", which "led to user complaints".
- **Refused:** [TOML](https://toml.io/en/v1.0.0), a format made for settings, has no null:
  "Unspecified values are invalid."
- [JSON Schema's guide](https://json-schema.org/understanding-json-schema/reference/null): "null
  isn't equivalent to something being absent."
- [Apache Karaf's fault list](https://issues.apache.org/jira/browse/KARAF-7435) has the same
  fault, a null in a settings file ending in a NullPointerException, and asks for a message
  naming the setting instead.
- [System.Text.Json](https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/nullable-annotations)
  can refuse null by itself, but not in a list's entries or a map's.

Our own judgement: to refuse. Null already differs from left out in Gumption, where it turns
something off. Beside such a setting, nobody could tell which of the two a null meant.

Ruled out:
- **taking null as left out,** as Terraform does: null for `currentStatus` may be meant as "any",
  as it is for `statusColumn` beside it, and the difference is what a label says is in the food;
- **a warning, as for a setting Gumption does not know** (D23): that one does nothing, and
  something reads this one;
- **`RespectNullableAnnotations` alone:** it passes over lists' and maps' entries, and what it
  says is for a programmer.
- **Reopen when:** a program that writes sites' files for others writes null for "none".

## D78. A product's mark is for the label that picking it brings up

*Built 2026-12-30. Tyler Vigario asked whether choosing another design in the picker checks the
products again. It did not, and he said yes to putting that right.*

The list was checked once, each product on its usual design (D53). Another design chosen for a
product changed its label, the note under it and whether it printed, and left its mark as it
was. So one screen could say "Will not print" of a product beside a mark that said it prints.

- **The mark is for the label that picking the product brings up.** That is on its usual design,
  or on another chosen for it while that label is on the screen or ticked, since picking a
  ticked product brings its ticked label back (D52). Once neither is so, the mark goes back.
- **Only that product is checked again.** The next one picked starts on its own usual design, so
  no other mark was wrong.
- **The counts are of the marks in the list.** They change with it, and a screen reader does not
  say all three again at each choice. It says the note, as before.
- **The usual design is named.** The open list marks it "Usual". While the label is on another,
  a line under the picker says "Usual: Product label 4 x 6".
- **What is found of a design is kept until the list is read again,** so going back to one costs
  nothing. Until it is found, the mark stays as it was.
- **The day and what is entered are not in the mark,** as before: they are the batch's, and the
  note has them.

Checking all of two real lists, of 313 and 328 products, took 2.7 and 2.5 seconds on this
development machine, starting and reading included. A store's computer has not been timed.

Read directly on 2026-12-30:
- Label programs give the choice of design to the data. In BarTender, "the specified data
  condition [determines which template is
  printed](https://help.seagullscientific.com/2019/en/Content/Conditional_Templates.htm)", and
  its Print Portal goes back "[to the label selection
  screen](https://support.seagullsoftware.com/hc/en-us/articles/360024791734-Enable-option-to-stay-on-the-same-template-after-print-in-Print-Portal)
  after each print job".
- Programs with a default that can be changed in one place show where it was. Visual Studio Code
  has a "[colored bar](https://code.visualstudio.com/docs/configure/settings)" beside a changed
  setting. Adobe Commerce puts "Use Default Value" by an overridden field, to "[recover the
  original inherited
  value](https://developer.adobe.com/commerce/admin-developer/pattern-library/getting-user-input/use-default-config)".
- [Nielsen Norman Group](https://www.nngroup.com/articles/modes/): "Mode slips happen because the
  system doesn’t clearly indicate its status to the user".

Not found: a label program that marks each product for whether it prints, or what one does with
its marks when the design changes.

Our own judgement: whose mark changes, and the word "usual".

Ruled out:
- **checking the whole list on the design chosen:** the marks would say that labels cannot print
  which would, since each product picked goes back to its usual design. **Checks**, on the Design
  screen, does that for whoever is judging a design (D58);
- **leaving the design chosen on for the next product:** products have different designs for what
  they must say, such as a warning, and the next would print without it;
- **only saying that the marks are for the usual design:** the mark and the note would still
  disagree about the product being looked at;
- **marking, in the open list, which designs the product prints on:** it would have a design
  chosen because it prints, when what makes it fit may be the statement it leaves out;
- **an amber picker, as for a day that is not today** (D25): amber is for what needs a look, and
  the label on the design chosen may be the better one;
- **"Usual" in the picker itself:** at 800 x 552 with text at 225% it broke the design's name
  into five lines, and the label had no room left.
- **Reopen when:** a business prints a batch of products on a design that is not their usual one,
  or staff take the mark of a chosen design for the usual one's.

## D79. The net weight's height is worked out from the front of its package

*Built 2026-12-31. Tyler Vigario had asked why no product showed "Ok". Nothing said how tall
its net weight had to be, and he said yes to having Gumption work that out.*

A net quantity's letters grow with the front of its package (21 CFR 101.7(i)). Gumption had the
law's five heights and used none of them. Someone had to look one up, and type it in a design or
in every product's `netQuantityMinHeight`, a height that says nothing of where it came from.

- **What is given is what a person can measure: the package's front.** It is the design's
  `packageFront`, and a product whose package is another has its own. Gumption works out the
  area and the height.
- **A front is flat, round, or an area.** Width times height would be wrong for a jar: across
  and up makes about 80% of what the law counts, 40% of the height times the distance around.
- **A design that goes on several packages gives the largest.** Taller letters than a smaller
  one needs are allowed.
- **A product's own front takes the place of the design's**, larger or smaller, being the same
  fact about its own package. A letter height given beside a front may only raise what it asks.
- **A front nobody has given is said of every net quantity held to 1/16"**, on any design.
  Before, a design that named no product field was held to it in silence.
- **Only a regulated element that prints a net quantity reads it.** On a design with none, the
  configuration warns that it does nothing.
- **It is written one way, in a design and in a list:** `6in x 9in`, `10in around x 4in`,
  `54 sq in`. A length still needs its unit; one unit at the end does for both.
- **The starter's product label no longer names `netQuantityMinHeight`.** Its site measures a
  package instead.

Compared on two real lists, of 313 and 328 products. On their designs as they are, every
product's status is what it was. On two trial designs, a front of `5in x 5in` gave each product
the status that 1/8" typed by hand gave it.

Read directly on 2026-12-31:
- [21 CFR 101.1](https://www.ecfr.gov/current/title-21/section-101.1), of a rectangular package
  "where one entire side properly can be considered to be the principal display panel side, the
  product of the height times the width of that side"; of a cylindrical one, "40 percent of the
  product of the height of the container times the circumference"; of any other, "40 percent of
  the total surface of the container", or an obvious panel's "entire top surface".
- [21 CFR 101.7(i)](https://www.ecfr.gov/current/title-21/section-101.7): the size "shall be
  uniform for all packages of substantially the same size".
- The label's own size does not count.
  [NIST Handbook 130, 2027](https://doi.org/10.6028/NIST.HB.130-2027), IV-A8.2(d): "it is not
  the size of the label that is used to determine the minimum type size of the quantity
  statement, but the size of the surface of the package exposed (panel) viewable to the
  customer".
- [NIST SP 1020](https://doi.org/10.6028/NIST.SP.1020) measures a bottle by its body, without
  shoulder, neck, cap or heel, and says "Use of higher type size permitted".
- FDA's [guide for its own enforcement](https://www.fda.gov/regulatory-information/search-fda-guidance-documents/cpg-sec-562200-foods-fpla-compliance)
  lists, among the reasons for legal action, a declaration that "fails to meet the minimum
  height requirements by l/32 inch or more". 1/16" where 1/8" is due falls short by twice that.
- GS1's [rules for measuring packages](https://ref.gs1.org/standards/ppm/), release 3.3, 4.5.2,
  measure a sealed bag without gussets "edge to edge including the sealed seams". They are for
  shipping and shelves, not for the law's front.
- [Canada](https://inspection.canada.ca/en/food-labels/labelling/industry/legibility-and-location)
  counts a bag as "the total area of one of the surfaces", and has other heights: 1/4" over 40
  sq in.

Not found: what FDA or NIST says of a bag's seals; or a label program that works out the net
quantity's height from the package.

Our own judgement: a bag is measured as a rectangular package, its seals included. The front
with them is the larger, so the letters are never shorter than the front without them needs.
Which of two sizes is a package's front is the labeler's, as is measuring it.

Ruled out:
- **taking the label's size for the package's:** the handbook says not to, and the letters would
  be too small on a larger bag;
- **asking for the letter height in clearer words:** it leaves the looking up to a person;
- **refusing every label until a front is given:** a label that prints today would stop for want
  of a measurement, where a mark asks for it (D53);
- **letting a typed height lower what the front asks:** the two would disagree, and the law's is
  the higher;
- **warning of a front smaller than its label:** a label may go round a jar or over an edge;
- **the smaller type that random weight packages are allowed** (21 CFR 1.24(a)(2)): Gumption
  takes no exemption from type size.
- **Reopen when:** a rule pack for another country
  is added; or FDA or NIST says how a bag's seals count.

## D80. A station can refuse facts nobody has approved

*Built 2026-12-31. Tyler Vigario said yes to a setting, off unless a site turns it on, that
refuses a label whose facts are not approved and says why. Corrected 2027-01-01, before any
release had it: where the approval is read from, and whose words it covers, are D81's.*

A facts table says what a product's ingredients are, and not whether anybody has checked them.
A row copied from an old label looks the same as one read against the maker's sheet. The most a
station could do was `expect` a value, which marks the product to check and prints it.

- **Whoever keeps the words says it, in a column the station names** (D81).
- **Only what the site says is approved passes.** A blank, a rejection and a word nobody
  planned stop the label alike.
- **It is the label that is refused, not the product,** as for missing ingredients (D66): one
  that prints a statement, or something the station takes from the facts, or that turns on one.
  One that is blank counts, since that there is nothing to say is part of what was approved.
- **Nothing stands in for it.** Ingredients from anywhere else need an approval of their own
  (D81), and a product with no facts has none approved.
- **It is asked as products are read, not as the facts are copied.** A station that is cut off
  asks it of the copy it has, though that was made before the station was told to.
- **It is said once for a label,** and not for each element that prints a fact. Checks gathers
  the products under one reason, which is the list of what is left to approve.
- **It answers no check of Gumption's.** D48 says that "already checked" is not an answer,
  since a flag stays true when the wording changes under it. That holds here. An approval can
  only stop a label: every check of its words is made as before, and finds what it found.
- **So an approved row is not to be changed.** Gumption cannot tell that one was. The guide has
  a change made as a new row, which starts blank. A new recipe's waits under another status
  while the old one prints; a correction's takes its place at once, and stops the label until
  it is approved.
- **It is for rows.** A row is one version of a product, so one approval says it. Larder
  approves each part of a label by itself, which a column cannot say, and its file does (D84).
- **The Design screen's preview now says when a product is held.** It said that such a product
  prints, whatever held it, and the counter refused it.

Tried on two real lists, of 313 and 328 products, with approvals made up. With the setting off,
nothing changed. A product whose row was approved kept the result it had. With no row approved,
no label printed on the lists' usual designs. The 88 and 73 products with no facts are refused
whatever the rows say.

Read directly on 2026-12-31:
- [FDA's draft guidance, ch. 11](https://www.fda.gov/media/172318/download), on allergens, has
  a maker keep "the approved food allergen label specification, dated and signed", and check
  labels against it before use (11.12.4.4.1, 11.7.2.2.1). It is a draft, and binds nobody.
- [21 CFR 111.160(d)](https://www.ecfr.gov/current/title-21/section-111.160), for supplements:
  each lot of labels has a status, "e.g., quarantined, approved, or rejected".
  [211.122(b)](https://www.ecfr.gov/current/title-21/section-211.122), for drugs: those that do
  not meet their specification "shall be rejected to prevent their use". Neither is a rule for
  ordinary food.
- [Recalls for allergens, 2013 to 2019](https://pubmed.ncbi.nlm.nih.gov/36940660/), by FDA's
  staff (the abstract): labeling errors were 71.1% of those with a known cause, 914 of 1286.
- [Loftware Cloud](https://help.loftware.com/cloud/ControlCenter/Documents-and-Workflows/Workflows/Label-Production-Approval-Process.html):
  "Operators can only see published documents."
  [NiceLabel](https://help.nicelabel.com/hc/en-001/articles/4402326120721-Workflows): "You
  cannot use labels in production until they are approved and published."
  [BarTender](https://help.seagullscientific.com/2022/en/Subsystems/Print%20Station/Content/Using_Workflows.htm):
  "Only documents that are in a Production workflow state are visible" to its print station.
- [Oracle's food specifications](https://docs.oracle.com/en/industries/retail/retail-brand-compliance-cloud/20.1/rbcpd/specifications.htm):
  one signed off "is locked and cannot be returned back to a previous status". A change of
  recipe is a new version, and the old one is superseded when the new one is made active. In
  [JD Edwards](https://docs.oracle.com/en/applications/jd-edwards/supply-chain-manufacturing/9.2/eoaqm/understanding-approval-processing.html)
  too, a change waits: "If you approve a revision, the system applies the changes".
- [A GS1 data pool's manual](https://gs1.se/guider/dokumentation/validoo-operations-manual/): a
  buyer answers a product's data with a status of its own, "REVIEW" or "REJECTED" where it is
  not taken.

All three label programs approve the label's file. Not found: one whose own pages say how a
product's data, read from a table as it prints, is approved.

Our own judgement: that blank stops the label; that a product with no facts is stopped with
them; that the approval is the table's to keep; and that a correction stops the label while a
new recipe does not.

Ruled out:
- **approving in Gumption:** the approval would be kept apart from the facts it is of, on one
  station or in a file of its own, and a changed row would keep it;
- **one setting for a table and for Larder:** a server that approves each fact would have to be
  squeezed into one word for a product, and a label would stop for a fact it does not print;
- **printing the last approved row when the current one is not:** right for a new recipe and
  wrong for a correction, and only whoever keeps the table knows which it is. The rows'
  statuses let them say so already;
- **on unless turned off:** every site with a facts table would stop printing on the day it
  updated;
- **marking such labels to check and printing them:** `expect` does that, and a list to look at
  stops no label (D20);
- **leaving unapproved rows out with `include`:** the product then reads as one with no facts,
  and why is lost;
- **reading any column as a hold,** such as a website's own: what it means there may not be
  that a label must not print. A site whose column does mean that can name it;
- **showing it on every element that prints a fact:** a label with three of them would give the
  same reason three times.

- **Reopen when:** approved rows are found changed in place, which a station could notice
  against the copy it keeps.

## D81. An approval is a field like the others, and is of the row it is in

*Built 2027-01-01. Tyler Vigario asked why approval alone needed a setting of its own, and what
happens when a site keeps its facts in another shape. Tyler then said yes to making it a mapped
field, and to letting the keys file's columns have any name.*

D80 first had three settings, all about a facts table: the column, the one word for approved,
and a column for why not. Trying the same two made-up stores in other shapes showed what that
left out. A site that writes a person's name when it approves could not use it. Nor could one
whose products and ingredients are in one spreadsheet, which is the simplest shape there is.
And where the facts table's columns could have any name, the keys file's could not.

- **`approval` is mapped as `ingredients` is,** to a column of the list, the facts table or the
  item values, and so is `approvalNote`, for why not. Mapping it is what turns the question on.
  A column that only has that name asks nothing, since a register may mean something else by
  it.
- **`approved` says what approved looks like.** It is a pattern, `approved` unless the site
  says otherwise: another word, two people's initials, a date, or `.+` for anything written.
  **The whole of the cell must match it.** A filter's pattern may match anywhere, and that
  would take "not approved" for "approved". Blank never counts, whatever the pattern.
- **An approval is of the row it is in.** Ingredients may come from the facts, the list or the
  item values. Each needs the approval of its own row, and no other row's will do: approving
  the facts says nothing of words typed in a spreadsheet afterwards.
- **What a rule writes is of the rows it reads,** since it may copy words from any of them. A
  rule cannot write `approval`.
- **Anywhere, a statement is for approving:** `ingredients`, `allergens`, `warnings`,
  `noIngredientList` and a panel. Of the facts table, so is everything else a station takes
  from it. A name, a price or a weight from the list is the register's, and is not asked about.
- **A blank is approved by any row that could have filled it.** One that no column could have
  filled is not asked about, since nobody said anything.
- **The keys file's columns can have any name.** `keysColumns` says what the file calls its
  `site`, `code`, `product` and `note`.
- **A facts column that is mapped and is not there is a fault,** as a list's is, so the station
  keeps the copy it has. D80 did this for the approval alone. Without it, a table that lost its
  allergens column gave labels that said nothing of allergens.
- **Stations offers it beside the other fields,** saying what choosing a column does, and then
  asks what counts as approved: the word "approved", anything written, or words typed with a
  comma between them. Without that, a column of names chosen on the screen would stop every
  label until somebody edited a file. Until other words are typed, only "approved" counts.
- **A pattern in the station's file is shown there as one,** and kept until another choice is
  made. Nothing asks for a regular expression on the screen.
- **`keysColumns` is set on Stations,** with the rest of the facts' setup (D82).

Tried on the made-up stores. With renamed facts columns, and with a renamed keys file, every
product came out as with the files unchanged. With a name for an approval, and with one
spreadsheet and no facts table, the products approved printed and the others were refused. On
two real lists, of 313 and 328 products, nothing changed with no approval mapped. The fault for
a missing facts column did not arise on them.

**One row for each statement is still not read.** Gumption takes the first row of a product and
says that there are several. That shape is for a file made to be read by programs, which is a
decision of its own.

Read directly on 2027-01-01:
- [Akeneo's import](https://help.akeneo.com/pim/serenity/articles/tailored-import.html), a
  product database's, maps each supplier's own columns to its fields. In its example one
  supplier's file has "Product ID" and another's has "Gencod".
- [Smartsheet](https://help.smartsheet.com/articles/2479276-request-approval-from-stakeholders)
  lets a site choose the column an approval is recorded in, and "the value that appears in the
  approval status column" when approved. Its own name for the column has the approver's in it:
  "John Doe approval".
- Importers that read a tick box from a file fix the words that count.
  [GravityKit](https://www.gravitykit.com/docs/gravityimport/allow-for-non-standard-imported-values-for-checkbox-fields/)
  takes "1", "true" or "yes", and leaves a box unticked for anything else, or nothing.
  [NetSuite](https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/section_N453857.html)
  takes TRUE, YES, T or Y, in English only. Neither fits a column of names.
- [GOV.UK's design system](https://design-system.service.gov.uk/components/radios/) shows a
  related question when the choice it belongs to is made, and asks that it be kept simple.
- [Google Sheets](https://support.google.com/docs/answer/7684717) has tick boxes that hold any
  two values a person types.
- [SharePoint](https://learn.microsoft.com/en-us/openspecs/sharepoint_protocols/ms-wssfo3/4342322d-6fab-4dc5-8ccd-b808a5e25acf)
  keeps a number: "0 The list item is approved", "2 The list item is pending approval".
- [21 CFR 117.305(f)(3)](https://www.law.cornell.edu/cfr/text/21/117.305), for a food plant's
  safety records and not its labels: "The signature or initials of the person performing the
  activity".
- [Frictionless Table Schema](https://specs.frictionlessdata.io/table-schema/), a public format
  for describing tables, has a table name which of its columns refer to which of another's.
- [BarTender](https://help.seagullscientific.com/2019/en/Content/DatabaseJoinsReference.htm)
  joins tables on fields a person picks.
  [Loftware](https://help.loftware.com/cloud/Designer/Dynamic-Data-Sources/Databases/Manual/Database-Table-Configuration.html)
  lets one write the query: "This option is for experienced users only."

Not found: a label program whose pages say how approval of a product's data, read from a table
as it prints, is mapped.

Our own judgement: that each row answers for its own words; which fields are statements; that
the whole cell must match; and that a blank needs only one row's approval.

Ruled out:
- **a setting for the approval alone, with more kinds added:** each shape would have needed
  another, where a field that is mapped already reaches all of them;
- **one approval for a product, wherever its words come from:** it would vouch for words that
  whoever approved it never saw;
- **a list of words that are never approved,** such as `no` or `rejected`, for a site that
  takes anything written: no list is complete, and one would be trusted as if it were. The
  guide says which columns `.+` is for;
- **a fixed list of words that mean yes,** as the importers have: it is in one language, and
  leaves out names and dates;
- **letting a rule work the approval out:** it could give one that nobody gave, and the pattern
  does what such a rule would be for;
- **a converter for every layout of facts:** there is no end to them.

- **Reopen when:** a station can read its facts from a database's query or a server; or a site
  has words of its own in a list, such as storage, that are for approving.

## D82. A station's product facts are set up on Stations

*Built 2027-01-01. Tyler Vigario saw that parts of the facts' setup were set in the station's
file and not on a screen, asked why, since a list's columns are matched on one, and said yes to
building the rest of it on Stations.*

A station's product list, its columns and its item values were chosen on Stations. Its facts
were not: which file, which rows of it are in use, which column names the product, the file
that links each store's item numbers to products, and which store the station is at. Whoever
set a station up wrote all of that by hand. Its columns could then be chosen on the screen, but
were offered only once some product had found its row.

- **Product facts is a part of List,** between the rows read and the item values, which is
  where the facts come in on the way to a label. Folded, it says the file and how many of the
  station's products have facts. It asks for the file, and shows the rest once there is one.
- **A product finds its facts by a column of the list or by a linking file.** The column may be
  the item number's own, so a shop with one spreadsheet of products and one of ingredients
  needs nothing more. *Linking file* is what the screen calls `keys`, which says what it is
  for.
- **Columns that match are suggested by what is in them,** as the item values' are (D71), and
  not by their names. The facts' column has a value of its own in nearly every row in use. The
  list's has at least half as many of those products as there are of either, so a department's
  few numbers are not taken for products. Item numbers are compared as text: 0071 is not 71.
  Nothing is matched until somebody presses it.
- **How many products have facts is said where the link is made,** with the first five that
  have none, and why. Some have none on purpose, so this is worth a look and no more.
- **Several rows in use for one product are said there too.** A label reads the first of them.
  A person who leaves *Column that says a row is in use* empty, over a file that keeps old
  recipes, would otherwise print an old one, and only the preflight's report said so.
- **A file just chosen that has no `status` column has every row in use.** That is asked once
  of each file. If a column set goes missing later, the part says so and changes nothing, since
  a station that took every row then would print old ones.
- **The store is chosen from the ones in the linking file.** It is the file's word for the
  store, and a name typed a little differently finds nothing.
- **Fields that nothing gives, and the facts have a column named for, can be read with one
  press.** The approval is left out: choosing a column for it stops every label not approved
  (D81). The part that shows which column gives what then opens.
- **Taking the file out, or changing how the facts are linked, forgets nothing** until the
  station is opened again: what was set comes back with the file.
- **A list with a `product` column of its own can use a linking file.** `productColumn` goes
  before the linking file, and a register may head its names `product`. `productColumn` can be
  null, which reads none, and Stations sets that when a linking file is chosen.
- **`include` and `expect` stay in the station's file,** and the part says what they are set
  to. They are patterns, for a table that holds rows meant for something else.
- **A file on another computer is not looked for by the window.** Stations checks a station
  after each change, and the check looked for each of its files. On a computer that is off that
  took 21 s here, for a list as for facts. The list and the facts are read away from the window
  (D46), and say what came of it.

The guided setup does not ask for facts. It asks what a station cannot print without, and a
list can have its ingredients itself.

Tried on the made-up stores and on a real list of 313 products, with its facts and its links on
another computer's share: 225 had facts, and the first of the others were named.

Read directly on 2027-01-01:
- [Power Query](https://learn.microsoft.com/en-us/power-query/merge-queries-overview), which
  links tables for Excel, says after the columns are chosen "an estimated number of matches at
  the bottom of the dialog box". It has suggestions for "column-pair-mapping between both
  tables", which a person selects. "Column headers don't need to match between tables."
  [Excel's page](https://support.microsoft.com/en-us/office/merge-queries-power-query-fd157620-5470-4c0f-b132-7ca2616d17f9)
  says what the number is for: "whether the Merge operation was correct or whether you need to
  make changes".
- [Tableau](https://help.tableau.com/current/pro/desktop/en-us/relate_tables.htm) relates
  tables by itself from "existing key constraints and matching fields", and "if it can't
  determine the matching fields or multiple fields match between the tables, you’ll need to
  define the relationship manually".
- [AppSheet](https://support.google.com/appsheet/answer/10106510) infers a reference from
  names, as from a Customers table to a column called Customer Name.
- [Access](https://support.microsoft.com/en-us/office/create-edit-or-delete-a-relationship-dfa453a7-0b6d-4c34-a128-fdebc7e686af):
  "the common fields are not required to have the same names, although it is often the case
  that they do."
- [Excel](https://support.microsoft.com/en-us/office/keeping-leading-zeros-and-large-numbers-1bf7b935-36e1-4985-842f-5dfa51f85fe7)
  "automatically removes leading zeros", product codes' among them.
- [Dynamics 365](https://learn.microsoft.com/en-us/dynamics365/supply-chain/production-control/bill-of-material-bom)
  gives an error when a version of a formula is made active while another is, "to prevent an
  ambiguous activation".
- [BarTender](https://help.seagullscientific.com/2021/en/Content/Managed/DatabaseSetup.html)
  picks the records to print with a filter that "compares a database field to a value", and has
  a person join a second database by hand.
  [Loftware](https://help.loftware.com/cloud/Designer/Dynamic-Data-Sources/Databases/Database-Wizard/Excel-Files.html)
  ends its wizard with "a preview of the data retrieved from the database".

Not found: a label program whose pages say how many of its products another table matches.

Our own judgement: that a match is suggested and not made; the half that a match must reach;
that several rows in use are said and not refused, as they always have been; and the words on
the screen.

Ruled out:
- **suggesting columns by their names,** as AppSheet does: a register's `product` is often the
  name of the product, and the facts' is its id;
- **linking by itself when only one pair matches,** as Tableau does: the wrong link prints
  another product's allergens;
- **refusing a product with several rows in use:** it may be right, and would be a change to
  what prints, which is a decision of its own;
- **asking for `include` and `expect` on the screen:** the rows read of the list have filters,
  but few sites share a table with another use, and a part that asks everything is harder to
  finish;
- **a plain field for the store's name:** it is a choice of the few in the file;
- **one more step in the guided setup:** see above.

- **Reopen when:** facts come from a database's query or from a server; or a site needs
  `include` or `expect` and has nobody to edit a file.

## D83. A "Contains" statement ends at its sentence, and an ingredient is not an advisory

*Built 2027-01-01. Found while checking a site's list against the rules for its statements.
Tyler Vigario had asked that every change be researched at length first; merging it is his
yes.*

D36 reads a label's words in two parts: what it declares, and advisory words such as "may
contain", which declare nothing. It told them apart by a list of words, and was wrong both
ways.

- **Peanuts could be declared by a sentence that only warns of them.** With peanuts in the
  ingredients, "Contains: Almonds. Bagged in a store that also packs peanuts." passed as a
  statement that names them. The list knew "packed in" and not "bagged in".
- **Ingredients could be skipped as if they only warned.** "Processed with" was on the list, so
  after "cocoa processed with alkali" the rest of the sentence was not read: peanuts later in
  the ingredients, and not in the statement, were never said. "Cheese made with skim milk" and
  "tuna packed in water" did the same.

So:

- **A statement ends at its sentence,** or at a semicolon or the end of a line. What follows is
  no part of it, however it is worded. A store writes its own words, and no list would have
  them all.
- **It goes on where there are only more names,** as in "Contains: Milk. Soy.", and in a
  sentence that begins with "Contains". Labels have both.
- **What ends a sentence is read off real labels.** "Soy, Wheat.This product" ends one with no
  space. "Yellow No. 5" does not, nor a full stop in parentheses, nor a line that breaks off
  after a comma.
- **"Made in", "packed on" and the like begin an advisory only before a place or a machine:** a
  facility, a store, a line, shared equipment. "That also packs" and "where" begin one too.
- **The same words are used for the ingredients,** where some sites write their advisory.
- **What is still missed is an advisory inside the statement's own sentence** in words that are
  not known, as in "Contains: Almonds, peanuts are packed here too." It cannot be told from a
  list of names, and the guide says to give an advisory a sentence of its own.

This is D48's first question, so a facts source's list of allergens will answer it where there
is one. The words are for a site that has none.

Measured on the ingredients of USDA's branded foods: 2,010,212 foods, of whose texts 120,752
that differ have words like these.

- Of 5,858 statements 11 are read differently. Ten wrong findings went and none came.
- Of 40,250 lists, every third one, 153 have a new finding, each for whey or caseinate with
  nothing on the label that says milk, and 49 lost one that was wrong, since the label does.
- In every second text, 16,033 passages are read again. The 34 of them with any word an
  advisory might have were read one by one: two are, and neither names an allergen.
- 12 sentences a store might write were put after 552 of the statements, with peanuts added to
  the ingredients. As a sentence of its own, or after a semicolon, the peanuts were said for
  98%, from 24%. The rest are statements like "Contains sulfites", with which naming peanuts in
  the ingredients is enough. After a comma or in parentheses it is 57%.

That file has makers' words and hardly any store's. The 12 sentences are made up.

Read directly on 2027-01-01:
- [21 U.S.C. 343(w)(1)](https://www.law.cornell.edu/uscode/text/21/343): "the word “Contains”,
  followed by the name of the food source from which the major food allergen is derived".
- [FDA's guidance on food allergens, edition 5](https://www.fda.gov/media/117410/download),
  which is not binding. D.12: the law "does not address the use of allergen advisory
  statements", among them those about "the preparation and packaging of the food in a retail or
  food service establishment". D.14: an advisory "implies that the product is not intended to
  contain the major food allergen".
- [FDA's questions and
  answers](https://www.fda.gov/food/food-allergensgluten-free-guidance-documents-regulatory-information/frequently-asked-questions-food-allergen-labeling-guidance-industry):
  a "Contains" statement "signals the use of major food allergen ingredients in a food", and
  both kinds for one allergen give "inconsistent allergen information".
- [Pieretti and others, 2009](https://pubmed.ncbi.nlm.nih.gov/19596145/), its abstract: of
  20,241 products 17% had an advisory, and 744 looked at closely had "25 different types of
  advisory terminology".
- [USDA FoodData Central](https://fdc.nal.usda.gov/download-datasets/), its branded foods of
  2026-10-29.

Ruled out:
- **only adding words to the list:** it knew nearly all that makers write, and 3 of the 12
  sentences above;
- **cutting a statement at any word that is no allergen's:** "enriched", "lecithin" and every
  fish are such words, and what follows them may be an allergen;
- **cutting at "that", "which", "we" and "our" wherever they are:** ingredient lists have them,
  as in "nitrates except that naturally occurring in celery";
- **refusing the label:** D36's reasons.
- **Reopen when:** a site's own advisory is read as part of its statement, or Larder sends a
  list of allergens.

## D84. A station can print from Larder's file

*Built 2027-01-01. Tyler Vigario said yes to reading the format Larder now has for a label
program, and to keeping a copy of it here. The two programs had agreed it question by question
before it was read.*

A facts table gives one set of words for a product, and somebody's approval of a whole row.
Larder makes each store a file that says more: which product each item number is, and from
which day; each recipe of it, and how its stock is told from another's; the finished words of
its label, part by part, approved or with what they wait for; where each must print, and in
what form; and which products must not be sold.

- **The file is a station's facts,** chosen under Product facts as a table is (D82), and told
  from one by its name, which ends in `.json`. The station says which store it is at, and no
  file for another store is read, since one item number can be two products.
- **Its words are the label's alone.** What the list or the item values have of the same kind
  is put aside, so nothing that nobody approved prints beside what somebody did. The price,
  the size and the barcode are still the list's. So is the name on the screens, which staff
  know a product by.
- **The file is taken whole, or the station prints from its copy.** One cut short, in another
  format, or with an item twice is not read. A product that is not as the format has it is held
  by itself, since one bad product is no reason to stop a store.
- **A file older than the one the station has is not taken.** What was stopped since would
  print again. A copy dated in the future was made by a wrong clock and bars nothing. How old a
  file may be before its labels stop is D86.
- **A label waits for the parts it prints.** The front and the statements are approved apart,
  and a shelf tag with the register's name waits for neither.
- **A stop stops for as long as the file has it.** Its date is for staff to read. A shelf tag
  is stopped only where the file says so, and while no recipe that may be on the shelf can be
  sold.
- **Staff say which recipe is in hand,** wherever stock of two may be. None is taken unasked:
  the newest is wrong for a shelf of older stock, and the two may differ by an allergen. It is
  a question like a lot code (D26), so a label printed again, a saved run and the print log
  have it too.
- **Every statement has one place, and a label without it is refused.** `{ingredients}`,
  `{allergens}` and `{warnings}` print theirs, `{statement:storage}` any other by its kind, and
  `{statements}` whatever has no place of its own. A kind that Larder adds later still prints,
  or still refuses.
- **What must be right beside the name or a claim prints on the line under it,** in the same
  element, so no design can put something between.
- **A statement that must be in a box by itself is refused in an element it shares.** That its
  box is drawn, and that a statement is where the law puts it, are findings: Gumption sees one
  label, and not the package.
- **An answer ends a question, as D48 has it.** Words the file says name no allergen, such as a
  highly refined oil, are not asked about (D47). A rule that nobody has answered is said, and
  the label prints. Where the answer is one a label must wait for, Larder does not call the
  statements ready.
- **The recipe is a drop-down at the counter.** Buttons for two recipes were tried. On the
  smallest screen they left the label no room, and it is what staff check the choice by.
- **The format is Larder's.** `third_party/larder-snapshot` has it, and its example is what the
  tests read.
- **It stays one document for the whole store once Larder has an API.** Tyler asked on
  2027-01-01 whether a file is the best shape. The shape is: a station has all it prints from,
  checks it whole, and goes on printing with no network. What an API improves is how the
  document gets there. Asked with what the station has, Larder can answer that nothing changed,
  and no one copies a file. So that becomes the usual way once Larder has it, and the file
  stays for a store whose stations cannot reach Larder. Nothing is built for it yet.

The Nutrition Facts panel came after the rest, in D85.

Read directly on 2027-01-01:
- [21 CFR 101.22(i)](https://www.ecfr.gov/current/title-21/section-101.22): the words on a
  flavor go beside the name "without any intervening written, printed, or graphic matter".
- [21 CFR 101.13(h)(4)(ii)](https://www.ecfr.gov/current/title-21/section-101.13): what a claim
  must disclose is "immediately adjacent to the nutrient content claim and may have no
  intervening material", with a few exceptions.
- [21 U.S.C. 343(w)(1)(A)](https://www.law.cornell.edu/uscode/text/21/343): the "Contains"
  statement is "printed immediately after or is adjacent to the list of ingredients".
- [7 CFR 66.100(d)](https://www.ecfr.gov/current/title-7/section-66.100): the bioengineered
  disclosure goes "directly adjacent to the statement identifying the name and location" of the
  company, or on the principal display panel, or on another panel where neither has room.
- [9 CFR 317.2(l)](https://www.ecfr.gov/current/title-9/section-317.2): raw meat's safe
  handling information "shall be set off by a border", a box that is not California's.
- [FDA staff on allergen
  recalls](https://www.food-safety.com/articles/4312-learning-from-fda-food-allergen-recalls-and-reportable-foods),
  2014: "use of the wrong package or the incorrect label for a product was the most common
  problem", often where packages "for similar products made with different allergens" look
  alike; and a check that the label matches the product "can be carried out in seconds". Two
  recipes of one food are as alike as packages get.
- [A later count of recalls](https://pubmed.ncbi.nlm.nih.gov/36940660/), its abstract: errors
  in labeling were 71.1% of recalls for a major allergen whose cause is known, 914 of 1,286.
- [RFC 8259](https://www.rfc-editor.org/rfc/rfc8259#section-4): the names in a JSON object
  "SHOULD be unique", and readers differ over ones that are not. So a name given twice is a
  fault here, and not the last of the two.
- On a file or an API: - [Open Policy
  Agent](https://www.openpolicyagent.org/docs/external-data), which decides from data that
  others keep, has a whole bundle for "Static, Medium-sized data". Of asking for each decision
  it says: "If that service or the network connection is slow or unavailable, OPA may not be
  able to return a decision". - [Microsoft's store
  database](https://learn.microsoft.com/en-us/dynamics365/commerce/dev-itpro/implementation-considerations-cdx)
  is sent packages of "either all previously selected data or, typically, a selected delta". -
  [JamBase's feed of changes](https://data.jambase.com/api/docs/deleted-items) keeps what was
  deleted for 90 days, and a reader away for longer must "rebuild your cache". - [RFC
  9110](https://www.rfc-editor.org/rfc/rfc9110#section-15.4.5): a 304 answer says that the
  reader, "which made the request conditional, already has a valid representation".

Measured the same day: two stores' files in this format, with 233 and 265 panels, were 266,000
and 295,000 bytes, and under 10,000 each when compressed.

Not found: a label program or a scale's whose own pages say how it prints the older of two
recipes while stock of it lasts, or keeps a recalled item's label from printing. The search was
short. Nor was one found that says why it takes its data as a file or from an API.

Our own judgement: that the newest recipe is shown while none is chosen; that a tag is stopped
only when no recipe can be sold; that an older file is refused; that the front is told by the
net quantity, which belongs on it; that a place is a finding and a missing statement a refusal;
and that words the file clears of one allergen are then read for none.

Ruled out:
- **taking the newest recipe, or the one in date:** the day a recipe began does not say what is
  on the shelf;
- **two item numbers for two recipes:** a store's register has one, and its shelf has both;
- **mapping the file's parts to fields, as a table's columns are:** the parts are fixed, and a
  part left unmapped would print nothing and say nothing;
- **falling back on the list's words where Larder's are not ready:** they are what nobody
  approved;
- **a setting that says the facts are Larder's:** the file's name does, and a setting could
  disagree with it;
- **leaving a stopped product out of the list:** staff would look for it, and not know why it
  is gone;
- **refusing a label over a statement's place:** the back label of a package may be right
  beside a front that Gumption never sees;
- **drawing the box by itself:** where it goes is the design's, and a box that moves with its
  words would cover something else;
- **reading the format before telling Larder:** it may still change, and a station in a store
  would then refuse its file;
- **asking an API for each label:** the counter would stop with the network, and a label would
  be printed from an answer that nobody could look at whole;
- **sending only what changed:** a change that is missed stays missed, and a missed stop is a
  product sold. The whole document is small.

- **Reopen when:** Larder can make the file, or serve it; its format changes; a store's file is
  too large to send whole; or staff choose the wrong recipe.

## D85. A panel from Larder prints in the layout its package may have

*Built 2027-01-01. Tyler Vigario said yes to drawing Larder's panels as the step after its
statements (D84). The two programs had agreed that the layout is Gumption's to choose, and
settled the questions this raised before it was finished.*

Larder's file has what a Nutrition Facts panel says, and for which size of package. It does not
say which of FDA's displays to print it in, since Larder knows the food, and of its package no
more than the size (D87).
The law lets any package have an upright panel, and lets only some have another. So the package
has to be measured, and Gumption chooses.

- **Upright first, and everything in full.** Gumption tries the displays in the law's order,
  and takes the first that the package may have and the element has room for: the standard
  vertical display or the dual columns, then the side-by-side. Short forms, such as "Total
  Carb.", are tried only where the full words do not fit, and only those the law lists for that
  display.
- **On its side only where the package has no room for an upright one.** A design gives the
  package's largest unbroken space (`panelSpace`), and Gumption lays the panel out in it, in
  the design's own faces. Where no upright panel fits it up to potassium, the tabular display
  may print.
- **The small displays only on a small package.** A design gives the surface that can carry
  labeling (`packageSurface`). Under 12 sq in, the small tabular and linear displays may print.
  At 40 sq in or less they may where neither an upright nor a tabular panel fits the space.
- **What nobody has measured allows nothing.** The panel is then upright or refused, and the
  refusal says what to measure. Any package may have an upright panel, so a site that measures
  nothing is never wrong.
- **A product's own package takes the design's place,** in fields of the same names, since one
  design goes on several sizes. Since D87 the surface that Larder has for the item comes first.
- **The panel has to be for the package in hand.** Larder's file has one panel for each size a
  food is packed in, and the servings differ. Where the list's weight or count is another, the
  label is refused. Ounces and grams are compared as weights, rounded or cut off as the finer
  of the two is written. Where the list does not say how much a package holds, the product is
  marked to check.
- **A food that needs no panel prints without one,** where Larder says so and why. If the
  reason is a small package, and the package is not known to have less than 12 sq in, the label
  is refused (D87). The refusal is the product's and not the element's, or a
  design that hides the element of a product with no panel would hide it too.
- **A small package without its panel says where to ask,** in Larder's words, as the law has
  it. They print with the other statements. A label with no place for them is refused if it
  prints statements or has a panel's element, and otherwise marked to check.
- **A small package's panel may leave off the whole container's column,** and the column for
  one unit. No other column is ever left off: such a panel is upright or on its side, or
  refused.
- **The station shows the choice.** On the Design screen the element says which display the
  product's panel prints in. A linear panel on a label that has room for a tabular one is
  marked to check.
- **A site's own finished panel still names its display** (D22), and nothing about it is
  chosen. One in a small package's display is marked to check where the design says the package
  is larger.

Found on the way, and mended: on the Design screen a list on another computer could show its
products twice, when the answer came back before the screen had finished asking.

Read directly on 2027-01-01:
- [21 CFR 101.9](https://www.ecfr.gov/current/title-21/section-101.9): (d)(11)(iii), "If there
  is not sufficient continuous vertical space (i.e., approximately 3 in) to accommodate the
  required components of the nutrition label up to and including the mandatory declaration of
  potassium, the nutrition label may be presented in a tabular display"; (j)(13)(i) and (ii),
  the 12 and 40 sq in of "total surface area available to bear labeling"; (j)(13)(ii)(A),
  linear "only if the label will not accommodate a tabular display"; (j)(13)(ii)(B), the short
  forms, and which of them other displays may have; (b)(12)(i)(A) and (b)(2)(i)(D), the columns
  a small package need not have.
- [58 FR 44063, August 18,
  1993](https://www.govinfo.gov/content/pkg/FR-1993-08-18/pdf/FR-1993-08-18.pdf), on the pages
  themselves, where FDA says what counts. At 44075: an area counts "if it is technologically
  feasible and practicable to apply a label to the surface area, and it is an area likely to be
  seen by the consumer under normal handling conditions". Left out are "crimps, seals, and
  folds of flexible plastic packages", "shoulders, necks, and caps of bottles and jars", the
  bottoms of cans and jars, and clear windows. At 44067: the packages with too little height
  were "pie boxes", bags with a seam down the middle, and plastic milk jugs. At 44068: an
  upright panel may also be turned "at a right angle to the base of the package".
- [21 CFR 101.2(d)(1)](https://www.ecfr.gov/current/title-21/section-101.2): in judging whether
  there is space, "any vignettes, designs, and other nonmandatory label information shall not
  be considered".
- [NIST Handbook 130, 2025](https://nvlpubs.nist.gov/nistpubs/hb/2025/NIST.HB.130-2025.pdf),
  packaging regulation, 6.13: "the packer may round the converted values down to avoid
  overstating the net contents". So 8 oz may say 226 g or 227 g.
- [ESHA's guide to
  Genesis](https://esharesearch.atlassian.net/wiki/display/GENFOOD/Choosing+a+Format), a
  program that makes panels: a person chooses the format, by rules it lists for them.

Second-hand:
[Datacor](https://www.datacor.com/resources/navigating-the-2019-fda-label-formatting-rules)
says of its LabelCalc that it "ensures that the correct Nutrition Facts label is used for the
corresponding package size", and not how. Not found: a scale or a label program whose own pages
say how it chooses the display.

Our own judgement:
- that "sufficient space" is what the panel needs as Gumption prints it. Its type is raised to
  1/16 inch (D22), and today's panel has larger calories than the one FDA measured in 1993. So
  an upright panel up to potassium needs about 4.1 inches in Arial, and a package with between
  3 and 4 may have a tabular one. Somebody who reads "approximately 3 in" as the limit gives no
  space;
- that an element too small for the display its package has room for is refused, and not given
  a smaller one, unless less than 12 sq in of the package can carry labeling;
- that the space is judged with the panel upright in it. A panel turned on its side is allowed
  and never asked for, and Gumption does not turn one.

Ruled out:
- **choosing by the label's size:** the law measures the package, and a small label on a large
  bag would get a small package's panel;
- **asking whether the package has 3 inches, yes or no:** the answer depends on the panel, and
  a panel with two columns or a longer list needs more;
- **asking for the surface in bands, such as "12 to 40 sq in":** a measured figure stays true
  when a law's limits change;
- **working the surface out from the front** (D79): a front of more than 40 sq in would change
  nothing, since a package nobody has measured is treated as a large one, and a smaller front
  says nothing of the back;
- **Larder naming the display:** it does not know the design, its faces or the package's shape;
- **printing the small display wherever it fits:** it is the harder to read, and the law lets
  few packages have it;
- **a mark on every label whose package needs a panel elsewhere:** the front of a package would
  always be marked, for something nobody could clear.

- **Reopen when:** FDA changes the displays or the limits; or a store's package has a space
  that the panel's layout here judges wrongly.

## D86. A file from Larder is as old as it says, and old files stop

*Built 2027-01-01. Tyler Vigario decided the same day that Larder dates the file anew each time
it is made, and that a station goes by the file's age, one copied by hand included.*

A station reads its product list and its facts again every few minutes, and the age of each
counted from its last read (*Sources and snapshots* in the data model). For a file that is the
wrong question. One that nobody makes any more reads as well as ever, and its age would start
again at each read, for years. A product stopped the day after it was made would go on
printing.

- **A file from Larder is as old as it says.** Larder dates it when it reads the facts, anew
  each time, whether or not anything in them changed. Reading it again makes it no newer.
- **First the counter says so, then no label prints.** Past `warnAfterHours` (24) a line at the
  foot of the station says how old the file is, what that means, and when labels will be held.
  Past `refuseAfterDays` (7) every label is held, even while the file can be read.
- **A file dated ahead is taken, and ages from its first read here.** By its own date it would
  not age until that day came. The counter says that it is ahead of this computer's clock, and
  to check that clock first, since it dates the labels too. Up to five minutes is nothing.
- **A new date alone is no change.** The products are not loaded again for it, and what staff
  have picked stays. The age starts again. A file held for its age prints again with the next
  one, whatever is in it.
- **The list and a facts table are as old as their last read, as before.** Neither says when it
  was so. The counter's line says their age too. Until now only the status line did, until the
  next print, and the data's problems.
- **The times are set on Stations,** in a part of the List section: minutes between reads,
  hours before a warning, and days before labels are held, either of the last two *Never*.
  Until now they were set in the station's file by hand. One set of times is for the list and
  the facts.
- **Product facts says the age where the file is chosen,** and the preflight tool says it with
  the data's problems. Neither has a first read to go by, so a file dated ahead has no age
  there.
- **No time is longer than ten years.** A longer one is *Never*, and a number large enough made
  the program fail.

Read directly on 2027-01-01:
- [The Update Framework](https://theupdateframework.github.io/specification/latest/), for
  software updates, names this fault as an attack, the indefinite freeze: "An attacker cannot
  respond to client requests with the same, outdated metadata without the client being aware of
  the problem." Its files expire by a date of their own for that.
- [dbt](https://docs.getdbt.com/reference/resource-properties/freshness), which checks data
  before it is used, has the same pair of times: "How old the most recent data can be before a
  freshness check reports a warning", and the same again for an error. The age comes from a
  date in the data, and not from when dbt looked.
- [Samsung Knox
  Guard](https://docs.samsungknox.com/admin/knox-guard/how-to-guides/manage-policies/normal-tenant/offline-device-lock/)
  locks a device that has been offline for from 3 to 200 days, as its owner sets, and shows a
  warning some days "before the device is locked".
- [Akamai](https://techdocs.akamai.com/mfa/docs/offline-authentication-policy) limits the days
  a person may sign in offline: "This setting defaults to No Limit if unspecified."
- [A patent for a supermarket scale](https://patents.google.com/patent/US7886230B2/en) that
  shows when it is off the network: it "may not receive updated pricing information", and
  "Scale operators may not recognize the potential problem in such cases". Its display changes
  color. It does not stop printing.
-
  [Microsoft](https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-10/security/threat-protection/security-policy-settings/maximum-tolerance-for-computer-clock-synchronization),
  of the clocks in one domain: "It's advisable to set Maximum tolerance for computer clock
  synchronization to a value of 5 minutes."

Not found: a scale's or a label program's own pages on stopping labels for the age of the data
behind them. The search was short.

Our own judgement: a day and a week, which were the copies' times already and remain a guess;
that one set of times does for both; that a file dated ahead is taken; that the line at the
counter stays until the file is newer; and its words.

Ruled out:
- **counting from the last read, as for a table:** it is what a file nobody makes would pass
  for ever;
- **a second date, for when Larder last looked:** the file is made from the facts each time, so
  the two would always agree;
- **refusing a file dated ahead:** a store would stop for a wrong clock, and which of the two
  is wrong cannot be told from here;
- **taking its date as it is:** one a year ahead would be new for a year;
- **warning and never holding:** people stop seeing a line that is always there, and nothing on
  the screen can say which stop is missing. A store that wants that sets *Never*;
- **a hold with no warning before it:** the day it comes, nobody can print, and nobody was
  told;
- **using the day the file was changed on the disk:** copying a file, or bringing it back from
  a backup, changes it;
- **times of Larder's own in the file:** how long a store can go without is the store's to say.

- **Reopen when:** Larder serves its file at an address, whose answer that nothing changed says
  that the facts are still so, and from then the age should count; a store finds a day or a
  week wrong for it, or wants the list and the facts apart; or a clock is often wrong.

## D87. A package is as big as Larder measured it, and two sizes of it have to agree

*Built 2027-01-01. Tyler Vigario said yes the same day to the two areas in Larder's file. What
to do where two sizes disagree was settled between the two programs.*

The front of a package sets how tall its net weight prints (D79), and its surface which layouts
a Nutrition Facts panel may have (D85). Until now each was typed on a design or in the product
list. But a package is measured once, and a business that keeps its foods in Larder has one
place to put it. Larder's file now has both areas with an item, where somebody has measured
them: `frontSquareInches` and `labelingSquareInches`.

- **The item's own area counts first,** then the product's own field, then the design's. An
  item that nobody has measured in Larder goes by the other two, as before.
- **A product's own field and Larder's are of one package, so they have to agree.** If the two
  fall on different sides of one of the law's limits, the label is refused: one of them is of
  another package. The limits are 5, 25, 100 and 400 sq in for the front, and 12 and 40 for the
  surface. Between two limits they may differ: 53.9 beside 54 is one package measured twice,
  and the law asks the same of both.
- **A design's size is the largest package it goes on,** as the Design screen has always asked
  for it. So an item that is smaller agrees with it, and has its own letters and layouts. One
  that is larger, past a limit, is refused, since the design is not for it.
- **Only a label that goes by the size is refused.** One with no net weight asks nothing of the
  front, and one with no panel nothing of the surface. The refusal gives both sizes, since
  which is wrong cannot be told from here.
- **A panel that is left off for a small package needs the package to be one.** Larder leaves
  it off only where every item of that weight is measured at less than 12 sq in. If Larder's
  file leaves it off and nothing says how big the package is, the label is refused. Until now
  it printed.
- **A figure that is no area is a fault,** and never taken for one that nobody gave.
- **The space for a panel stays Gumption's.** It rests on where seals and seams are, and the
  file has no such thing.
- **The Design screen says whose size counts** where a station reads Larder's file. Beside an
  element's least letter height, it says when the front is Larder's. Where nothing gives a
  front, the preflight says to give it in Larder.

Read directly on 2027-01-01:
- [21 CFR 101.7(i)](https://www.ecfr.gov/current/title-21/section-101.7): the letters are "in a
  type size established in relationship to the area of the principal display panel of the
  package and shall be uniform for all packages of substantially the same size". Each step is
  "not less than", so letters for a larger package are lawful on a smaller one.
  [101.1](https://www.ecfr.gov/current/title-21/section-101.1) says how that area is measured.
- [21 CFR 101.9(j)(13)](https://www.ecfr.gov/current/title-21/section-101.9): "less than 12
  square inches", and "40 or less square inches". Both only allow a small package more.
- [FDA's Food Labeling Guide](https://www.fda.gov/media/81606/download): a clear window with no
  labeling on it "is not considered to be available space" (L8). The available space "is not
  limited to currently labeled areas" (L131), and what a picture takes up "must be considered
  as available label space" (L134).
- [NIST Handbook 130, 2026](https://www.nist.gov/document/2026-hb-130-section-iv-word),
  packaging regulation, 11.29: "In no case may the size of the spot label be used to determine
  the minimum type size".
- [GS1's Package Measurement Rules, 3.3](https://ref.gs1.org/standards/ppm/), 6.1: two
  measurements of one product are expected to differ, and "As long as the measured dimensions
  are within these tolerances, the master data is considered accurate."
- [A pilot by Australian and New Zealand
  grocers](https://afgc.org.au/wp-content/uploads/2024/10/Data-Review-Pilot-Report-2.pdf)
  compared the case sizes that suppliers and retailers held: "32% of SKUs tested had a
  variance" between the first two systems, and 18% still did with 5% allowed. It asks that a
  warehouse's new measurement "be relayed through the retailer central data management team",
  and not kept there alone.
- [ESHA's guide to
  Genesis](https://esharesearch.atlassian.net/wiki/display/GENFOOD/Choosing+a+Format): "If
  space is available (> 40 sq. inches) you should use this format". A person compares, and
  chooses.

Not found: a label program's own pages on what it does when two sources give one package two
sizes. The search was short.

Our own judgement: that a disagreement past a limit stops the label, and is not only marked to
check; that a design's size is compared one way round; and the order of the three.

Ruled out:
- **a tolerance in percent, as GS1 has for cases:** 39.8 and 40.2 are within any tolerance, and
  the law treats them differently; 50 and 60 are not, and it treats them alike;
- **refusing any two sizes that differ:** nobody measures a bag twice to the same hundredth;
- **comparing a design's size both ways round:** a design for bags up to 54 sq in would be
  refused on every smaller bag that Larder had measured, which is most of what it is for;
- **taking the larger of two sizes in silence:** it would be lawful for the letters, but the
  wrong figure would stay, and where Larder is asked next it would be the one believed;
- **the list's own field before Larder's:** a store would then print by a figure that a
  correction in Larder never reaches;
- **showing Larder's size in the Design tab's boxes:** they are the design's, for every package
  it goes on, and the item's is another thing.

- **Reopen when:** Larder gives a package's space for a panel; FDA moves a limit; a store's
  list has sizes of its own that are right and keep disagreeing with Larder's; or packages
  become a table of their own, as the data model has them.

## D88. Labels are drawn on threads that are kept

*Built 2027-01-01. A fault in every release from 0.1.0 to 0.8.0, found while testing something
else.*

WPF draws only on a thread of a kind that most of Gumption's background work is not on. So each
label drawn in the background had a thread made for it, which then ended. WPF registers two
window classes on every thread it draws on, under names made up for that thread, and a thread
that ends leaves them registered until the program does. Every program in the Windows session
shares one table of 16,384 such names. Each check of a list of 300 products left 600 there, so
a station left open would fill it in some 8,000 labels, and then no program on that computer
could be counted on to open a window.

- **A drawing thread is kept and used again.** There are as many as have ever drawn at once,
  and each costs its two names once.
- **It goes on answering Windows between labels,** since one of WPF's hidden windows on it is
  among those sent what is sent to every window, and a program that sends waits for answers.
- **Two that draw at once do not wait for each other,** as before.
- **Saving a label as a picture uses the same threads,** since it left a name on whichever
  thread asked.

Measured on 2027-01-01, twice each, on the tests' made-up store: 150 labels drawn, then 150
checked as a list is, without the dots. The names are of those 300 and the few drawn first.

| | Names left | 150 drawn | 150 checked |
|---|---|---|---|
| a thread for each label, as it was | 612 | 3.1 and 3.3 s | 0.7 and 0.8 s |
| the same, with WPF shut down as each ends | 0 | 14.6 and 15.7 s | 16.9 and 19.7 s |
| threads kept | 2 | 3.4 and 3.4 s | 0.6 and 0.7 s |

The station, opened on a made-up list of 11 products, held 22 such names before and holds 2
now. The names a program leaves are free again once it ends: of 200 left by a small program
made for this, all 200 were given out again straight after. So closing Gumption and opening it
again is the remedy on a release before this.

Read directly on 2027-01-01:
- [Microsoft, About Atom
  Tables](https://learn.microsoft.com/en-us/windows/win32/dataxchg/about-atom-tables): the
  table is "shared across all processes", and filling it "will result in serious issues; for
  example, all applications may fail to launch."
- [Microsoft, Identifying Global Atom Table
  Leaks](https://learn.microsoft.com/en-us/archive/blogs/ntdebugging/identifying-global-atom-table-leaks):
  "a maximum of 0x4000 atoms per session".
- [Microsoft,
  RegisterClassEx](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerclassexw):
  "All window classes that an application registers are unregistered when it terminates."
- [Raymond Chen, The Old New Thing,
  2017](https://devblogs.microsoft.com/oldnewthing/20171006-00/?p=97147): the same fault in a
  customer's program. "Creating a dispatcher registers the class, which leaks when the
  background thread terminates."
- [Telerik, on its own documents made in background
  threads](https://www.telerik.com/products/wpf/documentation/knowledge-base/kb-richtextbox-win32exception-raddocument-background-threads):
  "Even after the thread finishes successfully, its Dispatcher is not disposed."
- [WPF's source](https://github.com/dotnet/wpf): each class is named for the program, the
  thread and a new GUID, and the second window is "a wrapper for a top-level hidden window".

Not known: whether a station has ever run long enough to meet it. None has been reported.

Ruled out:
- **shutting WPF down as each thread ends,** which Raymond Chen and Telerik both give: it
  leaves nothing, but a check of a list took some 25 times as long;
- **drawing on the screen's own thread:** the screen would stop answering while a list is
  checked;
- **one drawing thread for everything:** a check of the list would hold up the label somebody
  is waiting for.

- **Reopen when:** labels are drawn by something other than WPF, or WPF takes its classes back
  when a thread ends.

## D89. A barcode turns, and its box with it

*Built 2027-01-01. Until now a design's file could turn a barcode, and it printed upright
without a word. The Design screen offered Rotate for text alone.*

A barcode goes on a small jar or a tube with its bars around it and not along it, or the ends
bend away from the scanner. That is a quarter turn on the label.

- **A barcode is drawn turned 90 or 270 degrees, clockwise, as text is.** It is the upright one
  dot for dot, so a bar is still a whole number of the printer's dots.
- **It is measured by its bars, whichever way they lie.** Turned, their length runs up the
  element's height and how tall they are is its width. The room it needs, GS1's sizes for a
  register (D34) and for a case (D35) all go by that, and each says which side of the element
  to change.
- **The Design screen turns it,** in the barcode's own panel, and says when to, or what comes
  of it. A 2-D code reads the same any way up, so nothing is said of one. A GS1-128 is for a
  case, so it is told of GS1's rule for cases and not of jars.
- **The box turns with what is in it,** about its own middle, for text as for a barcode, and is
  moved in where it would stick out of the label. What fitted upright then fits turned. It is
  one step to undo.
- **Any other angle is refused,** as it is for text. A picture, a box or a Nutrition Facts
  panel given one is warned about, since it has no effect there. It is not refused, so no
  design that loads today stops a station.

A design whose file already turned a barcode now prints it turned, or is refused if it has no
room that way.

Read directly on 2027-01-01:
- [GS1 General Specifications, 26.0](https://ref.gs1.org/standards/genspecs/), 6.2.3: "Barcode
  orientation is determined primarily by the print process and any curvature of the item."
  Bars that go up like a ladder are "Preferred for all curve surfaces", and at a diameter of
  45 mm or less an EAN-13 or UPC-A "must be rotated 90 degrees to a ladder orientation" (Table
  6-1). "The barcodes on units intended for general distribution SHALL be upright" (6.7.1), and
  so for a pallet (6.6.4.1.1).
- [Zebra, Barcoding
  101](https://www.zebra.com/content/dam/zebra_dam/en/white-paper/barcoding-101-white-paper-en-us.pdf):
  "rotated labels have to print more slowly to achieve the same barcode print quality."
- [Zebra, Evaluating Barcode
  Quality](https://docs.zebra.com/us/en/printers/industrial/zt231-industrial-printer-user-guide/c-zt4x1-troubleshoot/c-judge-barcode-quality.html):
  on a label printed too dark, "Rotated barcode bars and spaces run together."
- [BarTender](https://help.seagullscientific.com/2016/en/Content/Rotating_Objects.htm):
  "barcodes may only be rotated in 90 degree increments", and an object turns in place.

Not found: a label program that says on its own screen that a turned barcode prints less well.

Our own judgement: that turning takes the box with it; that the note is always shown and is not
a warning to clear; and the wording.

Ruled out:
- **refusing a turned barcode:** the smallest jars need one;
- **an error where a picture or a box is turned:** it has always been ignored, and a station
  that printed yesterday would stop;
- **leaving the box as it was:** nearly every barcode would be refused the moment it was
  turned;
- **refusing a case's barcode when turned:** GS1's rule is of the case as it stands, and a
  label can be put on it sideways;
- **asking how far across the jar is, and judging the barcode by GS1's table:** a design goes
  on more than one package, and the guide has the table for whoever makes it.

- **Reopen when:** a turned barcode is printed on a store's printer and scanned, and does not
  read; or a design needs an angle between.
