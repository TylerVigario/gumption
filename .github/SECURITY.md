# Security

Gumption runs at label stations and desks. It reads a site's configuration, designs and
product lists. It follows a shared site over a file share, a web address, WebDAV, S3, SFTP or
FTP, and keeps that site's password encrypted for the computer. It sends print jobs to label
printers. A flaw in any of that runs on the computers of everyone who uses Gumption, so report
it privately.

## Reporting a vulnerability

Use GitHub's private vulnerability reporting: [report a
vulnerability](https://github.com/TylerVigario/gumption/security/advisories/new), under this
repository's Security tab. The report reaches the repository's maintainers and no one else, and
it and its fix are worked out there until a release carries the fix.

Say which Gumption it is, as its Settings screen or the first line of its log shows it
(`Gumption 0.1.0 (commit abc1234)`), and on which Windows, and give the steps that show it.
Leave out a site's real passwords, keys and addresses: a made-up site that shows the flaw is
enough.

Do not open a public issue or pull request for a vulnerability.

Expect an acknowledgement within a few days. Gumption is a one-maintainer project run alongside
other work, so a fix may take longer than an acknowledgement; you will be told which is
happening.

## Which versions are fixed

A fix goes into the next release. Releases are the repository's `v` tags (D10 in
[`docs/decisions.md`](../docs/decisions.md)), and only the newest is fixed.

## Where a fix is announced

In a security advisory on this repository, published with the release that carries the fix.
