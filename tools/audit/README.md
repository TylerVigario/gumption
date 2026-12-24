# The vulnerability audit

`audit.ps1` fails on every known vulnerability in the packages Gumption restores, and in the
Python packages its test servers install (`tools/test-servers`), at any severity, unless
`set-aside.jsonc` sets it aside with a reason and a date. It is CI's required
check `Every known vulnerability is fixed or set aside`, and part of the release's gate.

```sh
pwsh tools/audit/audit.ps1
```

It restores the solution, asks NuGet (`dotnet list package --vulnerable --include-transitive`)
for every package any project restores that an advisory names, indirect packages included, and
judges each advisory against the entries. The advisories are GitHub's, as nuget.org publishes
them. For the Python packages it asks GitHub's advisory database itself, through `gh`, naming
each version `requirements.txt` and `build.txt` pin: pip writes no such report. So it needs
nuget.org and `gh` signed in, or `GH_TOKEN` set, and it is not in the pre-push hook. And its
answer can change without a commit: an advisory is published, or an entry's date passes. So CI
also runs it on `main` once a week.

## When it fails

- **An advisory it names.** Update the package to a version the advisory does not name. That
  is the answer whenever there is one. For an indirect package, update the package that brings
  it, or name the fixed version in `Directory.Packages.props`. If no fixed version exists, or the
  update cannot be taken yet, and the code the advisory affects is not reached in Gumption, set
  it aside: an entry in `set-aside.jsonc`, whose header says what an entry holds. If GitHub has
  raised a Dependabot alert for the advisory, dismiss it with the same reason.
- **An entry whose date has passed.** Read the advisory again against the tree as it is now.
  Update the package, or renew the entry with a new date and a reason that still holds.
- **An entry that is malformed, or more than three months out.** The message says which.

An entry that sets aside an advisory no package is affected by any more is reported as a
warning, to be removed. It does not fail the check: the pull request whose update made it
stale is often Dependabot's, which cannot edit the file.

## Why it works as it does

- **Every advisory is read, whatever its severity.** Severity rates the worst case for every
  project that installs a package, not this one. A low-severity advisory can be reachable in
  Gumption and a critical one not. A threshold would leave the advisories below it unread and
  pass as if there were none. So every advisory fails the check until someone reading this
  tree has answered it.
- **The whole graph, not the change.** An advisory published against a version already
  restored appears in no diff, so a check of what a pull request adds would never see it. The
  audit reads every package every project restores, so the first pull request after an
  advisory is published waits until the advisory is answered.
- **GitHub's alerts cannot do it.** GitHub's dependency graph reads the package names in the
  project files, but not the versions `Directory.Packages.props` sets, nor any indirect
  package. NuGet's own graph is the one restore builds.
- **The test servers' packages count too.** They never ship, but neither do the packages only
  the test projects restore, and those are read. CI runs the code of both.
- **The answer is committed.** An entry is reviewed like any change and kept in the history
  with its reason. A dismissal on GitHub alone is none of that, and stays dismissed whatever the
  tree becomes. The alert is dismissed as well, so the open alerts are only the ones nobody has
  read.
- **And it expires.** A reason holds for the graph it was written against. An update can make
  a package that was never loaded into one that is. The date, at most three months out, fails
  the check on the advisory again, so the reading is repeated rather than inherited.
- **A build does not fail on an advisory.** `Directory.Build.props` keeps NuGet's warning for a
  known vulnerability a warning, where every other warning is an error. A build that failed on
  one would fail on the day an advisory is published, not on anything in the code. From then on
  a release could not be rebuilt from its tag, and rebuilding a release is the check of it that
  takes nobody's word. This check fails instead, on pull requests, on `main` and in the release.

## Ruled out

- **NuGet's own `NuGetAuditSuppress`.** It sets an advisory aside in the build, but carries no
  reason and never expires.
- **Failing the build on a known vulnerability**, as every build did before this check
  existed: see above.
- **A threshold, failing only from high or moderate up**: see "Every advisory is read".
- **GitHub's alerts as the check**: they never see most of the graph, and a dismissal is not
  reviewed.
