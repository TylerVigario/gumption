# What is not proven

What Gumption has done outside its tests, where and when, and what is still untried. The
README's *Status* says it in short.

- **One label printer has printed: a SATO CL4NX Plus at 305 dpi on USB, at a store's
  label station, 2026-12-08.**
  - Gumption ran there from the x86 self-contained folder, with no install and no admin
    rights, on Windows 10 Enterprise LTSC 1809, the oldest Windows it is meant for.
  - SBPL printed with every encoder default (STX/ETX framing, hex graphic, the leftmost
    dot the highest bit, a 1 bit black, the media size sent) and rotation 180. The test
    pattern and product labels printed one label per job, readable and at scale.
  - After a few millimetres of vertical alignment on the Settings screen, a product
    label sat correctly on pre-printed stock, and its barcode scanned at the register.
- **Stock die-cut in two parts per label is not settled.** In that test, one test
  pattern started at the gap inside a label and printed on its lower part; the prints
  before and after it started at the label's top. Why is not known. The printer finds
  where a label starts from the gap, and such stock has two gaps per label. Until the
  cause is found, print the test pattern before labels on such stock, and check that
  its top ruler lands on the label's top edge.
- **A render does not repeat exactly on every machine.** On this development machine,
  two renders of one design are identical to the dot. On GitHub's Windows Server runner,
  two renders of the same design, with nothing changed between them, differed in one or
  two dots of a 915 x 1525 label, at a letter's edge (2026-12-10). Why is not known: WPF
  draws the text, with no setting of Gumption's between. A type size is fitted on the
  face's measurements, not counted in dots, so the legal floor does not depend on it, but
  a label and its preview may differ by that much. The test that a save changes nothing
  allows 16 dots for it.
- **A setup's own font (D49) has printed only as a picture.** Tests publish one to a folder and
  a second computer's settings on the same computer print in it. Not tried: a store's computer,
  Windows 10, a computer whose administrator blocks untrusted fonts, a bought font, and
  choosing the file in Windows' own window on the Design screen.
- **Gumption's own fonts have not printed on a label printer, or run on Windows 10.** They
  are drawn into the label's picture as any face is, and that picture is what every route
  sends.
- **No label has printed from Larder's file (D84).** On 2027-01-01 the tests, and the station
  and Stations screens, read the format's made-up example. The preflight read two files that
  another program had made in the format, of 163 and 184 products, whole. Hardly any of their
  words were approved, so they showed that labels are refused with the file's reasons, and not
  how approved ones look. Not yet tried: a file made by Larder, which does not make one yet;
  staff choosing between two recipes; and a shared site whose stations follow one.
- **No file from Larder has grown old at a counter (D86).** On 2027-01-01 the tests aged one by
  a clock of their own, and the station and Stations screens were looked at with one made 30
  hours and 200 hours before, and one dated two days ahead. Whether staff act on the line, and
  whether a day and a week suit a store, is not known.
- **A Nutrition Facts panel has not printed (D22).** It has been drawn only into the
  pictures the tests make, at 203, 300 and 305 dpi, in Arial, Arial Narrow and Noto Sans,
  in every display Gumption draws, and looked at on 2026-12-23 and 2026-12-24: its
  hairlines one dot, its bars whole dots, its type at or above each face's 1/16" floor.
  How a one-dot hairline and 8-point type come out on a thermal printer's stock, and
  whether a reader finds the panel easy to read there, is not known.
- **No panel from Larder has printed, and no package has been measured for one (D85).** On
  2027-01-01 the tests drew the panels of the format's made-up example in each layout that
  Gumption chooses among. The pictures were looked at, but for the simplified display and the
  columns for two forms of a food. The preflight read the 498 panels of the two files that
  another program had made, none of them approved, and refused their labels with the file's
  reasons. Larder does not make its file yet.
  Nobody has measured a real package's surface or its space for a panel, so whether the Design
  screen's words for them are clear to somebody with a package in hand is not known.
- **No package's size has come from Larder (D87).** On 2027-01-01 the tests read the four
  that the format's made-up example has, and sizes made up on both sides of each of the law's
  limits. The two files that another program had made have none. Larder does not make its file
  yet, and nobody has measured a package in it.
- **The o is counted in the dots sent, not on the label.** The floor is raised until the
  measured letter, drawn alone, covers 1/16 in of dots at 16 positions within a dot, and a
  test counts the o's rows on a whole label at 203, 300 and 305 dpi. What the printer makes
  of those dots on the stock, such as how far its ink spreads, is outside what Gumption
  checks. The hinting measured is Windows 11's; a Windows 10 station's older fonts are
  checked the same way as it runs, but none was measured here.
- **No site asks for approval yet (D80, D81).** It is tested on made-up facts, and was tried
  on two real product lists. Who approves at a site, and how long that
  takes, is not known.
- **Nobody has set a site's facts up on Stations yet (D82).** The screen was driven by a script
  on made-up files, and opened on one real list whose facts are on a share. Whether somebody
  who keeps a shop's spreadsheets finds the way through it alone has not been tried.
- **No package has been measured for its front (D79).** The size's rules are the law's and are
  tested on made-up sizes. Whether someone with a bag and a ruler takes the front's edges as
  meant, seals included, has not been tried. Nor has a net weight printed at 1/8 in or more
  been measured on its stock.
- **ZPL, EPL, TSPL, EZPL and DPL have not run on a printer.** Their encoders follow
  each vendor's manual; what the manuals leave open (EPL, TSPL, EZPL and DPL polarity)
  is a setting, settled by the first test pattern on each make. Every starter label
  encoded as EZPL and as DPL was rebuilt from the job's bytes and matched its picture to
  the dot. The manuals leave more open:
  - EZPL: whether a printer needs the line end after a graphic row's counted bytes, and
    whether its quantity, `^P`, applies in graphic mode, where none of the manual's
    examples uses it. The first print of a quantity shows both.
  - DPL: that the first row of the image is its top, which the first test pattern shows.
    DPL stores the label as an image in the printer's memory, and each job deletes the
    last one's. The manual reclaims a deleted file's space only by packing, which it says
    only I-Class and A-Class printers do, so whether a long day of labels fills the
    memory of the others is not known. The **Windows-driver route has printed for
  real**: the test pattern and a label on an office laser printer, 2026-11-09,
  confirmed by the Windows print log.
- **A numbered set has not printed on a printer (D41).** On 2026-12-26 a set of 14, and
  label 7 of it again, were printed to files and looked at, and the tests sent sets over a
  network connection and into an XPS file. Whether a printer pauses between labels that each
  come as a picture of their own is not known, nor whether a long set fills the memory of
  a DPL printer, which stores each.
- **No other program has left an order for a station (D42).** On 2026-12-26 files written by
  hand were opened and printed to pictures, from a folder on the same computer. A folder on a
  share, a workbook Excel saved, and a program writing one file after another are untried.
- **The Design screen has not been used by a designer, or by a finger.** UI automation
  drove it at 1024x768 and at a desk's size: the panels, the on-screen keyboard, a test
  print of an unsaved change, the PIN, saving, and the station reloading and printing
  the saved design. On 2026-12-24 it added a Nutrition Facts element and chose its
  graphics, measured at 800 x 552, 1024 x 720, 768 x 976 and 1920 x 1032, and Axe.Windows
  found nothing at the first two; no panel from a product has been drawn there but in the
  tests. On 2026-12-26 it added an element there, moved it, and undid and redid that, and
  the screen was measured at the same four sizes; Ctrl+Z has not been pressed on a real
  keyboard. The same day it restored an earlier version of a design saved on the same
  computer. Restoring one from a shared site ran only in the tests, from a folder: how long
  ten publishes take to read from a server is not known. Dragging an element with a finger
  is untested: it relies on the
  label's scroll view handing a touch on an element to the element instead of panning.
- **A computer for designing has been tried only from a build (D45).** On 2026-12-26, on
  this development machine, a new site's setup was answered **Design labels**, Gumption
  closed and opened again on the Design screen, and **Set up** there turned it back into a
  station. Not yet tried: the same from Setup or the MSI, a `settings.json` put there
  beforehand by an administrator, an update installed from the Design screen, and a shared
  site on a server.
- **Screen sizes are measured at 100% scaling only (D9).** On 2026-12-09, UI automation
  measured the station screen, with and without its keyboard, at eleven sizes from
  800 x 552 to 2560 x 1392 DIPs, two of them portrait. It measured the Design, Settings,
  Shared setup and PIN screens at the smallest, portrait and desk sizes among them. The
  Design screen's Properties panel was hidden from UI automation by its tabs' template
  until 2026-12-10, so on 2026-12-09 it was only looked at in screenshots. On 2026-12-10
  each of its four tabs was measured at 800 x 552, 1024 x 720, 768 x 976 and
  1920 x 1032. At each size every target was on screen or scrolled into it, and at least
  48 px. That count leaves out what a finger does not use: the elements drawn on the
  label and their resize handles, which are the label's size (the Elements list and the
  nudge keys reach them); scroll bars, because a finger pans; and the box drawn inside a
  checkbox whose whole row is the target. Targets overlapped only where one is clipped or
  covered: rows and fields half scrolled out of view, and the label under a panel that
  slides over it. Not tested, because
  each needs a display or a touchscreen this development machine does not have, or would
  change its owner's display settings:
  - how text renders at 125% or 150% scaling. Layout is in DIPs, so the sizes hold, but
    the result has not been seen;
  - whether the Windows touch keyboard also comes up over Gumption's own when a finger
    touches a field;
  - whether a finger hits a product's tick box, 48 wide and the row's full height, and not
    the row beside it (D52);
  - whether a finger finds Columns, beside the search, and its choices (D76), or opens and
    folds the parts of a station on Stations (D72);
  - that a finger panning a list past its end no longer drags the whole window.
- **No one at a counter has read the marks and notes of D53 and D63.** That the amber is
  told from the red was worked out from the two colors, not tried on a store's screen or by
  someone who is color-blind. Nor has anyone been asked whether "Not ready to print" is
  understood as nothing being wrong.
- **No one at a counter has used the product list as it is since 2026-12-30.** That the size
  after the name tells two products apart (D74) was worked out on two shops' real lists, 313
  products and 327, and not seen at work. Nor has anyone there chosen another design and been
  asked what the product's mark then means (D78), or used Columns (D76), or been
  asked whether what one person adds with it is in the next person's way.
- **No one who uses a screen reader has tried Gumption.** On 2026-12-10, every screen passed
  Microsoft's automated accessibility rules (Axe.Windows, through `tools/Gumption.Accessibility`)
  with no findings, after fixes to each: fields and lists with no name, which a screen
  reader would have called only "edit" or "list". Those rules check that each control
  has a name and a place. They cannot check that the name makes sense read aloud.
  - On 2026-12-27 Windows 11's Narrator (build 26300) was run with it, worked by a program
    from the keyboard, and its list of what it had said was read (D59, D60): choosing,
    searching, ticking and printing a product, the label's own words, the quantity, the menu
    and the windows it opens, the run, a print that failed, a wrong PIN, the guided setup's
    first five steps, the Design screen's Checks, Settings' Printer, Alignment and Station,
    and Stations. What it said wrong was put right and heard again, but for the names of
    three buttons on the Design screen.
  - Not heard: the setup's last three steps, and Next with something missing; Settings'
    Sharing and PIN; saving a run; Earlier versions; the rest of the Design screen; and
    Narrator on Windows 10. Nor what came on 2026-12-30: the sizes and chosen columns in the
    product list's rows (D74 to D76), Columns, the usual design in the picker (D78), and the
    folded parts of Stations (D72).
  - NVDA and JAWS have not been run with it. What NVDA does was read in its source.
- **No contrast theme has been turned on in Windows with Gumption open.** On 2026-12-27 its
  screens, all but Earlier versions and the setup's later pages, were each looked at in the
  colors of one or two of Windows 11's four themes, given to Gumption with `--contrast`, and
  with WPF made to draw its own controls as it does in one (D56). Going from one theme to
  another and back was tried the same way. That Gumption hears of it from Windows was not,
  nor has anyone who uses a contrast theme looked at it.
- **Windows' text size has not been changed with Gumption open.** On 2026-12-27 its screens,
  all but Earlier versions and the setup's later pages, were looked at with text at 225%,
  given to Gumption with `--textSize`, at 800 x 552, and the station also at 150% and on
  larger, upright and smaller windows (D57). Going from 100% to 225% and back while it ran was
  tried the same way. That Gumption hears of a change from Windows was not, nor was the setting
  read on Windows 10, nor has anyone who uses larger text looked at it.
- **No display scaled above 100% has shown Gumption.** Windows of the sizes such scaling
  leaves were looked at instead (D9).
- **No one who works by keyboard has used Gumption.** On 2026-12-27 the Tab key was sent
  through the station and its menu, the run and its windows, Settings, Stations, the
  Design screen and the guided setup's first page, and reached what they show in order.
  Orders, Earlier versions, Sharing and the setup's later pages were not gone through. That
  a tap leaves the keyboard in its field is tested on the button, not with a finger or a
  mouse since the change (D54).
- **A second Windows account saving on the same computer has not been tried.** The
  permissions Gumption gives its machine folder (D7) are tested on folders this
  account made, as is what it logs when it may not give them. That Windows' default
  would have locked a second account out comes from reading ProgramData's permissions
  on this development machine, not from meeting it.
- **No computer's power has been cut while Gumption saved (D62).** That its files are then
  the old ones or the new ones, whole, rests on what Microsoft says of putting a file on the
  disk before renaming it. What Gumption does with a damaged settings file is tested on
  files damaged on purpose: empty, all zeros, cut short, and with a slip in them.
- **Two computers have not both published to one shared site.**
  - One has followed what another published: a label station, on another network, over S3,
    in December 2026. That is from the station's log, read by someone else and passed on.
  - Proven, on 2026-12-09: three copies of Gumption, each with its own machine folder,
    followed one folder, driven by UI automation at 1024x768. They covered:
    - starting a shared site;
    - publishing from the Design screen;
    - a conflict, answered each way;
    - printing while the share was away;
    - a station with no copy recovering on its own when the share came back.

    The conflict was over the whole setup then. Since 2026-12-30 it is over each design or
    station (D73), which was run that day in one copy of Gumption, following a folder that a
    script published to in place of a second computer: a design both had changed, kept as
    mine, then the designs and the station published one after the other. Keeping theirs, a
    publish in the same moment, and what needs something that waits are tested, not run so.
  - Proven the same way, later that day: a running station loading a publish that another
    process installed on its computer, at its next check. With `refuseAfterDays` set to
    86 s, it held labels at the first check past the limit while it ran. It released
    them at the next check, or at once on Reload, when the share came back.
  - Proven the same way, on 2026-12-28 (D64): a running station loaded a design another
    program had published as a product was picked, keeping the product and the quantity, and
    an open Design screen opened it. All were on one computer, with the site in a folder. How
    long a pick takes to bring one from a server is not known, nor whether staff at a counter
    notice that a label changed.
  - Tested on every CI run since 2026-12-24, and by hand before, against real server
    software running on the same computer (`tools/test-servers`):
    - pyftpdlib, for FTP with TLS;
    - asyncssh, for SFTP with a password and with a key file;
    - WsgiDAV, for WebDAV over HTTPS;
    - moto, for S3.

    Against each, the test publishes, follows, and has a stale replace refused, and an
    untrusted key is refused. Over FTP and SFTP, a lock left ten minutes before is
    broken, and one just taken is not. Since 2026-12-27 a pointer put on
    WsgiDAV in the same second as the one before, sharing its ETag, is also kept from a
    stale replace (D51). To run it against other servers, set
    `GUMPTION_TEST_REMOTES` to a JSON file listing them, as `RealServerTests` describes.
  - Tried on 2026-12-24 against pyftpdlib 2.2.0, serving plain FTP, once as it comes and
    once with MDTM switched off, and asyncssh 2.25.0, on a computer at UTC-8, with a lock
    file put beside the pointer before a publish (D8):
    - `RealServerTests` passed against all three.
    - A lock left ten minutes before was broken and the publish made, over FTP and SFTP.
      Before that day's change, FTP never broke it: MDTM's UTC time was read as the
      station's, eight hours ahead.
    - A lock just taken was waited for, about six seconds, and the publish refused, over
      each. Before, the server without MDTM had it deleted at once and the publish made.
    - On the server without MDTM, the lock left ten minutes before was not broken either,
      and the message said to delete it there.
    - Not tried: a lock let go as it is looked at, which no server can be made to do on
      cue (the tests do it with a stand-in), and a station east of UTC.
  - Proven on 2026-12-16 against an S3-compatible service across the internet: Silo, the
    maintained fork of MinIO's community edition, at its release of 2026-12-07.
    - `RealServerTests` passed against it: the server refused a stale replace both by
      `If-Match` and by `If-None-Match`.
    - Gumption 0.2.0 then published a site there from its shared-setup screen.
    - The same computer's installed Gumption followed the site and loaded it.
    - On 2026-12-16 the same test, signing with a clock 41 minutes slow, was refused
      `RequestTimeTooSkewed`, and Gumption said the clock was 41 minutes behind the
      server's, by the server's `Date`.
  - Not yet tried:
    - a real Windows file share between two machines;
    - Amazon S3 itself, or another provider. Amazon's AccessDenied for a missing file,
      to keys that may not list the bucket, has been answered only by a stand-in server
      in the tests, as Amazon documents it;
    - an OpenSSH, IIS, Apache or Nextcloud server. That Apache's weak ETag no longer refuses
      a publish (D51) rests on its code and a stand-in. A server that refuses to make the folders
      above the site's has been tried only as a stand-in;
    - implicit-TLS `ftps://`, which pyftpdlib cannot serve.
- **Installing has run on two computers, one of them a station (D11).**
  - Velopack's Setup ran at a label station on Windows 10 Enterprise LTSC 1809, in the
    station's own Windows account: 0.2.0, then 0.3.0 over it twice, by 2026-12-16. The
    installed 0.3.0 printed four labels on the SATO there. That is from the station's log,
    read by someone else and passed on.
  - Proven on 2026-12-11, on this development machine (Windows 11), with Velopack 1.2.161
    and an account not running as administrator:
    - Setup installed a packaged Gumption in 2.5 seconds, with no admin rights.
    - Started on a site whose `updates.source` named a folder holding a newer version,
      Gumption found it, and its Settings showed it under Updates. Pressing Install closed
      Gumption, and 2.6 seconds later the new version was running on the same site and
      settings, and found nothing newer. The download was 180 KB, the change from the
      version before, against 72 MB for the whole package. Velopack packed that change
      only because the trial's folder still held the version before. A release's build
      starts with none, so a release has the whole package alone, and a station updating
      from GitHub downloads all of it (D12).
    - The uninstall removed the program, its shortcuts and its entry in Windows' list of
      apps, and left `C:\ProgramData\Gumption` as it was.
    - Two separate builds of one commit gave byte-identical installers, packages and
      zips, and, once `tools/release/build.ps1` set its codes and times, MSIs (D12). Two
      builds by that script into different folders, one inside this repository and one
      outside any, matched in every file. Both were made on the development machine,
      with SDK 11, not the SDK `global.json` names; the pull request check builds twice
      with that one.
    - The MSI with its codes and times set still opens in Windows Installer, and Windows'
      `expand` unpacks all 450 files of its cabinet. It has not been installed.
    - The Updates section passed the touch audit at 800 x 552, 1024 x 720, 768 x 976 and
      1920 x 1032, and Axe.Windows found nothing in it.
  - Proven on 2026-12-14, on the same machine: a development build, packed as a portable
    copy and pointed at a folder whose feed listed a newer version, found it as it
    started. Its status bar said so, and tapping that opened Settings at Updates,
    offering to install it. With the notice showing, the station passed the touch audit
    at those four sizes, and Axe.Windows found nothing in it at 800 x 552 and 1024 x 720,
    nor in Settings. A second look while Gumption runs has been tried only by the tests,
    which set the clock.
  - The offer moved to About later that day, and was tried the same way: tapping the
    notice opened About, offering the newer version under the build. About passed the
    touch audit at 800 x 552, 1024 x 720, 768 x 976 and 1920 x 1032 with only its page's
    scroll bar found, and Axe.Windows found nothing in it. Install asked for the settings
    PIN in a window over About; Cancel left the offer as it was, with nothing downloaded,
    and the PIN went on to the download. Installing from About was carried through to a
    new version on 2026-12-18, from GitHub Releases (below).
  - The portable zip updated itself, the same day: a copy unpacked from a 0.2.1
    package's zip, its site's `updates.source` a folder holding 0.2.2, installed it from
    Settings. Gumption closed within a second of Install being pressed; Velopack applied
    the package, ran Gumption's after-update hook, and started it again 1.9 seconds after
    it closed, on the same `--config` and `--settings`. It ran as 0.2.2 and found nothing
    newer. Both packages held one development build, so only their versions differed.
  - An installed release updated itself from GitHub Releases on 2026-12-18, the day 0.4.0
    was released. Gumption 0.3.0, on a site that leaves `updates.source` unset and so
    looks at Gumption's own releases, said in its status bar that 0.4.0 was waiting;
    installed from About, it came back up as 0.4.0. The release holds only the whole
    package, so that is what was downloaded (D12). This was seen by the person running it;
    its log was not kept. Not recorded: how 0.3.0 had been installed, whether 0.4.0 was
    found as it started or at a second look while it ran, and how long the download took.
  - The MSI has been built, and its tables read: for the whole computer, in Program
    Files; WiX's dialogs and pictures, and Velopack's own code, with nothing else of
    WiX's. It has not been installed.
  - Not yet tried:
    - `Update.exe`, which installs an update from inside Gumption, on Windows 10 LTSC 1809;
    - an update of a copy the MSI installed, which asks Windows for an administrator.
  - Setup hangs if it is given arguments for the program after `--` (D11, under "Ruled
    out"). Nothing Gumption documents passes them.
- Releases (D12): 0.1.0 was made by the release workflow on 2026-12-12, signed, published
  and recorded, and every check in "Check a release" passes on its files, offline too;
  what each prints there is what it printed for 0.1.0. Its publishing job first failed
  getting the App's token, before writing anything, because the environment held the key
  in a form that could not be read; once the secret was set from the key's file, a re-run
  of that job alone finished it. How git-cliff decides a later release's version and
  writes its entries was run against Gumption's own history, with tags set in a runner
  only (#13). Not yet tried: finishing a half-done release, published with main not
  moved; and a rebuild from a release's tag on a machine other than the workflow's.
- **An Excel workbook has not been read with Excel at work on it (D32).** Excel is not on
  this development machine. On 2026-12-25 these were read here:
  - 187 workbooks from the test data of ExcelDataReader, an open-source reader, many saved
    by Excel. It refused 26, older ones or with a password, saying so; the 633,600 cells of
    the rest agreed with that library's reading but where Gumption differs on purpose;
  - a workbook LibreOffice 26.8 saved, which the tests now read, and 8,096 numbers in 46
    formats, against LibreOffice's own CSV of them as shown;
  - 55,744 rows, in about 0.7 s;
  - a workbook of 3,000 products open in LibreOffice 26.8, run with no window, as it saved
    new prices over it 125 times. LibreOffice refuses a reader that does not allow for its
    writing, and Gumption read the file. In some 2,000 reads none was wrong or mixed two
    saves, and no save failed. A read during a save was sometimes locked out, for 63 ms at
    most where it was timed; a station's read that met one printed from its copy;
  - a workbook replaced 950 times the way Microsoft says Excel saves, by a small program
    standing in for it, with three readers at once: no replacement failed, and each read got
    the whole workbook or found no file.

  On 2026-12-26 a facts table LibreOffice saved, with words struck through, was read, and the
  tests now read it (D39).

  Not yet tried: Excel itself, with a workbook open or saving over it; any workbook on a
  share; one saved by Excel for the web or by Google Sheets for this; and a large one on a
  store's slower computer.
- **No GS1 barcode has been scanned from a printed label (D35).** On 2026-12-25, 374 GS1-128
  and 400 GS1 DataMatrix of made-up data, drawn dot for dot into pictures, were read back
  exactly by zxing-cpp, a reader that shares no code with the library Gumption draws them
  with. GS1's own Syntax Engine took apart every one as meant. Not yet tried: a printed one
  under a warehouse's or a register's scanner, a verifier's grade, and a customer's yes.
- **No turned barcode has been printed or scanned (D89).** All eight kinds were read back from
  the drawn label by the library Gumption draws them with, and each is the upright one turned,
  dot for dot. Not yet tried: one from a label printer, where bars lying across the way the
  label moves print less sharply, and one on a jar under a scanner.
- **A database item list has been read from SQL Server LocalDB only.** The tests, and CI,
  read LocalDB through the SQL Server driver that comes with Windows, with Windows
  sign-in. On 2026-12-15 the station app ran against it on this development machine,
  checking every minute: a price changed in the database showed at the next check; with
  LocalDB stopped, and later with the database taken offline, it printed from its copy
  and said why; when the database came back online, the next check read it again. The
  preflight report from the database was byte-identical to the one from the same items
  in a file. Not yet tried: a register's own database, alone or with names
  and weights from a list beside it (D70), another database engine, another driver, or a
  database on another computer. That a refused password is told apart
  from a database out of reach (D61) has been seen with SQL Server's driver alone. A
  database that cannot be reached was tried on 2026-12-27, at an address where nothing
  answers: the windows went on answering (D46). A share that does not answer has not been.
  To run those tests, set `GUMPTION_TEST_SQLSERVER` to an ODBC connection string for a SQL Server on
  which the tests may make a database, as `TestDatabase` in the tests describes.
