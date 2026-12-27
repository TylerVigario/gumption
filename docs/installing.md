# Installing and updating

A release comes three ways (D11):

- **`Gumption-win-Setup.exe`** installs Gumption for the Windows account that runs it, in
  `%LocalAppData%\Gumption`, with no admin rights, with shortcuts on the desktop and in
  the Start menu.
- **`Gumption-win.msi`** installs it for every account on the computer, in Program Files.
  It needs an administrator, by hand or by Group Policy, and so does every update after.
  Its dialogs are the WiX Toolset's, under their own licence, which may ship beside
  Gumption's (D11).
- **`Gumption-win-Portable.zip`** runs from wherever it is unpacked.

**What the computer is for is asked by Gumption, not by the installer** (D45). The first
page of its setup asks, whichever way it was installed:

- **Print labels** makes it a station, and goes on to its station, products and printer;
- **Design labels** makes it a computer for designing. It is asked only where its designs
  come from, a printer for test prints and a PIN, and the ordinary shortcut opens the
  Design screen from then on.

Either can be changed later: **Set up this station...** in the station's menu, or **Set
up** on the Design screen, asks again. An administrator who installs the MSI on many
computers can answer beforehand, by putting a `settings.json` holding `{ "use": "design" }`
in `C:\ProgramData\Gumption` before Gumption first runs.

Releases are not code-signed yet, so Windows' SmartScreen warns about a downloaded
installer until someone chooses to run it anyway.

An installed Gumption looks for a newer version when the station starts, and again each
day while it runs. When it finds one, the station screen's status bar says so, and
labels print as usual. Tapping that opens **About**, which anyone may open, under the
build it would replace; there **Install ... and restart** asks for the settings PIN,
downloads it, closes Gumption, and opens the new version on the same site and settings.
Nothing installs until someone asks, and never in the middle of a print. **Look now**
looks again. Where the Design screen is the program, on a computer for designing or with
`--design`, it looks and says so in the same way. It installs nothing while there are
changes not yet saved, and asks for no PIN then, since opening it asked. Opened from a
station's menu, the Design screen's About offers no update: the station's does.

The site's `gumption.jsonc` says whether and where, under `updates`:

- `check` (true): false never looks, and contacts nothing;
- `checkHours` (24): how often a running station looks again, from 1 to 168. A look
  that fails is tried again in an hour;
- `source` (null): Gumption's own releases, at the repository About names. Instead:
  - a GitHub repository's address reads that repository's releases, leaving out those
    marked as prereleases;
  - a web address, or a folder's full path such as `\\server\share\gumption`, reads
    releases as `vpk pack` writes them, for a site that tries a version before its
    stations take it;
- `allowUnencrypted` (false): an `http://` source is refused without it. Releases are
  not code-signed, so the connection is all that vouches for what installs.

Looking sends the source the computer's architecture, its Windows, Gumption's package
name and the installed version.

## Check a release

A release on GitHub carries two proofs, each signed through GitHub (D12): that its files
are the ones it published, and that Gumption's release workflow built them, from main.
With the [GitHub CLI](https://cli.github.com), in the folder the files were downloaded
to (for release 0.1.0, say):

```sh
gh release verify-asset v0.1.0 Gumption-win-Setup.exe --repo TylerVigario/gumption
```

checks that the file is the one release 0.1.0 published. A pass ends with
`✓ Verification succeeded! Gumption-win-Setup.exe is present in release v0.1.0`.
`gh release verify v0.1.0 --repo TylerVigario/gumption` checks the release as a whole,
and lists each of its files with its SHA-256.

```sh
gh attestation verify Gumption-win-Setup.exe --repo TylerVigario/gumption \
  --signer-workflow TylerVigario/gumption/.github/workflows/release.yml \
  --source-ref refs/heads/main --format json \
  --jq '.[].verificationResult.signature.certificate | [.buildSignerURI, .sourceRepositoryRef] | @tsv'
```

checks where the file came from. Any workflow in the repository, run from any branch,
can have GitHub sign a statement about a file, so the command names the workflow that
makes releases and the branch it runs from, and fails on any other. A pass exits 0 and
prints them:

```
https://github.com/TylerVigario/gumption/.github/workflows/release.yml@refs/heads/main	refs/heads/main
```

Without `--format`, the command prints nothing at all when its output is not a terminal,
which looks the same as a check that never ran. The statement is also a file on the
release, `Gumption-<version>.sigstore.json`; given with `--bundle`, it is checked instead
of GitHub's copy, and with `--custom-trusted-root` and a root fetched beforehand by
`gh attestation trusted-root`, with no network.

A release's files can also be built again from its tag, and come out byte for byte as
published: on Windows, with PowerShell 7 and exactly the .NET SDK `global.json` names,

```sh
git clone https://github.com/TylerVigario/gumption
cd gumption
git checkout v0.1.0
pwsh tools/release/build.ps1 -Version 0.1.0 -Out out/rebuild
```

which prints each file's SHA-256, to compare with the ones `gh release verify` lists.

A release up to 0.1.0 stops building once an advisory has been published against a package
it holds, because its builds treated a known vulnerability as an error; later ones only warn
(`tools/audit/README.md` says why). To rebuild one of those, set `NuGetAudit=false` in the
environment first. The digests it prints say whether its files still match.
