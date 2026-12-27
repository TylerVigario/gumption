# Contributing to Gumption

This guide is for changing Gumption itself; running it is the README's, and the guides' in
[`docs/`](../docs). The rules a change must keep are in [CLAUDE.md](../CLAUDE.md), written
for people and agents alike. Read it before a change of any size. In short: nothing site-specific goes in the program; an unknown becomes a
setting, with a default, a validation and a line in the preflight; the 1/16" floor is never a
setting; and screens are built for touch, at any size.

## Set up

- **Windows 10 or 11.** Gumption is a WPF program and builds and runs on Windows only (D2).
- **The .NET SDK** that `global.json` names, or a newer one. CI builds with exactly the one it
  names.
- **Visual Studio 2026**, if you want it: it opens `Gumption.slnx`. A change is built with its
  MSBuild as well as with `dotnet` before it is called done.

[`docs/building.md`](../docs/building.md)'s commands build it, run it, and run the preflight,
and it says what each project is.

## Test a change

```sh
dotnet build Gumption.slnx
dotnet test --solution Gumption.slnx --no-build
```

The first build switches on two git hooks, kept in `.github/hooks`. Before a push, `pre-push`
runs those two commands, as CI's jobs run them, so a failure costs a minute here rather than a
CI run. `commit-msg` checks each commit message's first line as CI checks a pull request's
title. They are a convenience, not a gate: `--no-verify` skips them, and CI's required checks
are what is enforced.

- **What a screen decides is tested without it,** in `tests/Gumption.Station.Tests`. A
  behaviour seen only by running the app belongs there as a test.
- **Tests run on made-up data,** `tests/Gumption.Core.Tests/Fixtures/two-stores`, and on fonts
  that ship with Windows. A test that needs a site's real files cannot ship.
- **A screen you change** is checked with `tools/ui` at 800 x 552, 1024 x 720, a portrait size
  and a large monitor, and scanned with `tools/Gumption.Accessibility`. `tools/ui/README.md`
  says how.
- **A change to what prints** is looked at: `dotnet run --project tools/Gumption.Preflight --
  --render` writes every product's label as a PNG.

CI builds the solution and runs every test on Windows for each pull request, each as a check of
its own, and checks that every workflow is in `.github/workflows/actions.lock`.

A test that skips on your machine, for want of a server, fails in CI, which starts them all: SQL
Server, and FTP, SFTP, WebDAV and S3 for sharing a site. `tools/test-servers/README.md` says
how to run those last here. Write a new test so that it runs in CI.

CI also fails on every known vulnerability in the packages Gumption restores or its test
servers install, at any severity, until the package is updated or
`tools/audit/set-aside.jsonc` sets the advisory aside with why it does not touch Gumption and
a date. A build only warns of one. `tools/audit/README.md` says what to do when it fails.

A workflow names each action by its release tag, and the lockfile records the commit that tag
named. A workflow you add or change is recorded by `gh actions-lock`, which writes the file;
it is never edited by hand. One it leaves out does not run.

## Shape a pull request

- **One concern a pull request.** A fix and the test that proves it go together, and an
  unrelated tidy goes in its own.
- **The title is a Conventional Commit**, and the pull request squash-merges with it as the
  commit: a type, a scope in parentheses if one helps, then what is true once it lands, as in
  `fix(print): the test pattern names its stock`. Two types mean something: `feat` is a new
  feature and `fix` a fix. Any other, such as `docs`, `build` or `test`, is a label for the
  reader. A `!` before the colon marks a change that breaks what worked before. CI checks the
  title, and checks it again when you edit it.
- **The description says what changed and what was measured,** and closes the issue it fixes:
  `Closes #123`.
- **When behaviour changes, change its guide in [`docs/`](../docs) with it,** and the README
  if the README says it. What has run outside the tests, and what has not, goes in
  [`docs/not-proven.md`](../docs/not-proven.md). A settled decision goes in
  [`docs/decisions.md`](../docs/decisions.md) with why, what was ruled out, and what would
  reopen it.
- **Nothing site-specific.** No business's name, people, stores, data or rules in names, UI
  text, defaults, comments, tests or commit messages. A site's own things are its
  configuration, kept outside this repository.

## Licence

Gumption is licensed AGPL-3.0-or-later, and a contribution is made under the same licence. A
new dependency must be AGPL-compatible. One that ships gets its notice in
[`THIRD-PARTY-NOTICES.txt`](../THIRD-PARTY-NOTICES.txt), with its licence's text if the file
has none yet; a test fails until it does.

Velopack's installer and updater are Rust programs whose makers publish no list of what is
compiled into them, so Gumption makes its own: when Velopack's version moves, run
`pwsh tools/notices/velopack.ps1`, which needs Rust's `cargo`, and commit what it writes. A
test fails until then.

## Releases

A maintainer starts each release from Actions, and the release workflow does the rest (D12):
it decides the version from the titles of the pull requests merged since the last release,
publishes its files, and writes the version and the changelog into `main` itself. Every build
takes its version from the release tags (D10). A pull request does not set a version, and
nobody edits `CHANGELOG.md` or `ReleasedVersion` by hand.

So the title of your pull request decides the step it makes, and whether it makes one. Every
release is offered to every station as an update, so what counts is what a station gets:

| Type | The release | The changelog |
|---|---|---|
| `feat` | a new minor version | Features |
| `fix`, `revert` | a new patch | Bug Fixes |
| `perf`, `refactor`, `build` | a new patch | Performance, Refactoring, Build & Packaging |
| `style`, `ci`, `docs`, `test`, `chore` | none | not listed |

A `!` after the type marks a breaking change, one a site needs a step of its own for before
its stations take the release; your pull request says what the step is, and the changelog
lists it first. Its words become its line in the changelog, linked to your pull request.

Type a change by what reaches a station. A change to a file that ships is never `docs`: the
starter in `config/`, `LICENSE`, `THIRD-PARTY-NOTICES.txt` and the notices in
`third_party/velopack` all ship beside `Gumption.exe`, and
`third_party/gs1-syntax-dictionary` inside it, so a change to one is `feat`, `fix` or
`build`. A type that cannot reach a station makes no release, and a maintainer cannot make
one for it by naming the step: the change waits for the next one that counts.

Each pull request also runs the release's rehearsal, which writes nothing: it decides the
version the release would, and builds the release's files twice, as the release does,
failing if any file differs. A release can be rebuilt from its tag byte for byte, and that
check keeps it so. `pwsh tools/release/build.ps1 -Version 0.0.0` builds them on your machine
from your last commit; with an SDK other than the one `global.json` names, add `-AnySdk`,
and the files will not match a release's.
