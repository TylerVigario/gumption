# The test servers

Real FTP, SFTP, WebDAV and S3 servers, started on this computer, for `RealServerTests`: it
publishes a site to each, follows it, has a stale publish refused, and leaves a lock there as
another computer would (D8). CI's "Tests pass" job starts them on every run. Without them
the test skips, as it does before a push and in a release's build.

```powershell
$servers = & tools/test-servers/start.ps1 -Folder out/test-servers
$env:GUMPTION_TEST_REMOTES = $servers.Remotes
dotnet test --project tests/Gumption.Core.Tests --filter-class '*RealServerTests'
Stop-Process -Id $servers.Process.Id
```

It needs Python at the version `.python-version` names, and pypi.org. The folder must be new
or empty; delete it afterwards.

| Server | What it is | What its entry in the list says of it |
|---|---|---|
| FTP over TLS | pyftpdlib | `folder`: where on this computer its files are, so the test can leave a lock |
| the same, without MDTM | pyftpdlib with that command switched off | `withoutMdtm`: it does not say when a file was written, so no lock there is broken |
| SFTP, by password and by key file | asyncssh | `folder`, for the one signed in to by password |
| WebDAV over HTTPS | WsgiDAV, on cheroot | `etagsBySecond`: its ETag is a file's time in whole seconds and its size, so the test does not write twice in one second |
| S3 | moto | `clockNotChecked`: it takes a request signed by a clock far off, which Amazon refuses |

Each listens on 127.0.0.1 alone, at a free port. The password, keys and certificate are made
new for each run.

## Why it works as it does

- **Servers others wrote.** The tests' own stand-ins answer as Gumption's authors read the
  protocols, so they cannot show a misreading. FTP and SFTP had no stand-in either: until
  2026-12-24 no test CI ran moved a file over them.
- **Each package is held to its hashes.** `requirements.txt` names every package, those the
  servers bring included, at one version with its files' SHA-256, and pip refuses a file that
  differs or a package that is not listed. It was first written from versions at least a week
  old, as Dependabot waits a week before proposing one.
- **Nothing runs at install but pyftpdlib's build.** Every other package is installed as a
  built wheel, and pip is told to refuse any that is not. pyftpdlib comes only as source.
  `build.txt` pins the setuptools it is built with, installed first, since pip would otherwise
  fetch the newest, held to no hash.
- **Not in the job that builds a release.** Its packages are code from some forty projects,
  and that job makes the files people install.
- **They do not ship**, so they have no notice in `THIRD-PARTY-NOTICES.txt`. The audit reads
  them all the same (`tools/audit`), as it does the packages only the tests use.
- **moto without its `server` extra**, which brings every AWS service's packages. With it the
  list was 73 packages long; with only what S3 and its web server need, it is 39.

## Changing a package

Dependabot proposes them together, once a month, those the servers bring included. By hand: change `requirements.in` or
`build.in`, then run the command at the head of the `.txt` beside it, with Python at the
version `.python-version` names and [pip-tools](https://pip-tools.readthedocs.io/).
