# Rulesets

What protects `main` and the tags, as the payloads GitHub's rulesets API takes. A ruleset is
state only GitHub holds: a clone shows none of it, and it is gone if the repository is made
again or forked. So the payloads are committed, and each file is the source of truth; what
GitHub holds is a copy of it.

| File | Ruleset | Protects |
|---|---|---|
| `main-protection.json` | `main-protection` | how a change reaches `main`: a pull request, squashed, once its checks pass |
| `main-history-protection.json` | `main-history-protection` | what nothing may do to `main`: delete it, rewrite it, or merge into it |
| `tag-protection.json` | `tag-protection` | every tag, which nobody may move or delete |
| `version-tag-protection.json` | `version-tag-protection` | the `v` tags, which only the release may create |

A ruleset's name says what it protects, never what it holds, so a name stays true when the rules
in it change.

## Apply one, and read it back

A ruleset is changed in place, never deleted and made again. GitHub keeps each version of a
ruleset, who changed it and when, for 180 days; that history belongs to the ruleset, and a
ruleset made again starts it over.

```sh
gh api repos/TylerVigario/gumption/rulesets --jq '.[] | [.id, .name] | @tsv'
gh api repos/TylerVigario/gumption/rulesets/<id> --method PUT --input .github/rulesets/<file>.json
```

Every parameter of every rule is written, those at GitHub's defaults included. GitHub fills a
parameter a payload leaves out with its default, and it has added new parameters to rules
before, to rulesets already applied as well as new ones; a payload naming only what it changes
would go on reading as the source of a state it no longer describes. So applied state is read
back whole and compared with the file, and a parameter GitHub has added shows as a difference,
to be decided and written in:

```sh
gh api repos/TylerVigario/gumption/rulesets/<id> \
  --jq '{name, target, enforcement, bypass_actors, conditions, rules}' | jq -S . > applied.json
jq -S . .github/rulesets/<file>.json | diff - applied.json
```

The files hold only what the API takes; `id`, `source` and the dates are GitHub's. Read a
ruleset by its id, not through the old branch-protection API, which knows nothing of rulesets.

GitHub keeps a ruleset's rules in the order they were added, whatever order a payload gives,
so a rule taken out and put back goes last. The order means nothing to the ruleset, but the
file keeps GitHub's, so the two compare whole.

## main-protection.json

**`pull_request`, squash only, no approving review.** Only a merged pull request writes `main`.
One person maintains Gumption, and nobody may approve their own pull request, so any required
count above zero would stop every change; the count is zero for that reason alone. What
carries the weight instead is the required checks. Squash only, because a merge commit's
second parent adds nothing to a linear history, and a rebase would put the branch's commits on
`main` as they are, where nothing checked their messages; a squash puts one commit there,
titled by the pull request's title, which is checked.

`require_extra_approval_for_unattributed_changes` is as GitHub holds it. It asks one more
approval of a pull request an assistant opened that nobody is credited with, and does nothing
while no approval is required.

**`required_status_checks`, one context for each assertion, and the branch up to date.** Each is
a job's `name:` in `.github/workflows`, required by that name, so a red check names what
failed. Each is pinned to GitHub Actions (`integration_id` 15368), so nothing else can answer
for it by posting a status of the same name. And a pull request merges only once its checks
have run against the `main` it lands on: two pull requests can each pass against an older
`main` and fail together.

| Context | Job |
|---|---|
| `Builds, warnings as errors` | `ci.yml` |
| `Tests pass` | `ci.yml` |
| `Every workflow and each action it runs are in actions.lock` | `ci.yml` |
| `Every known vulnerability is fixed or set aside` | `ci.yml` |
| `Title is a Conventional Commit` | `commit-convention.yml` |
| `Decide the version and the changelog` | `release.yml`, the release's rehearsal |
| `The release's files build, the same each time` | `release.yml`, the release's rehearsal |

The release's rehearsal on a pull request writes nothing: it decides the version the release
would, and builds the release's files twice, failing if any differs (D12). Both of its jobs are
required, because a job whose job before it fails is skipped, and a skipped check counts as
passed.

A context that names no job that runs leaves every pull request waiting for an answer that
never comes, so to rename a job or add one: take its context out here and apply, merge the
change, put the new one in and apply, then read it back. `What landed on main is a
Conventional Commit` is never required: it runs after a merge, on `main`, and cannot run on a
pull request.

**`code_scanning`, CodeQL.** What gates is the findings, not the analysis jobs, which pass
whenever they ran: a pull request that brings a security alert of medium or above, or any
alert at error level, does not merge. Medium, because CodeQL rates a script injection in a
workflow as medium, so a gate at high would merge one. A false positive is dismissed with a
reason, never answered by lowering the threshold.

**One bypass actor, the release's App, in mode `always`.** Nothing else writes `main` but a
merge. A release records its version in the branch (D12), so the App is listed here as the one
exemption, and never on `main-history-protection`; see "The release's App" below.

## main-history-protection.json

**`deletion`, `non_fast_forward`, `required_linear_history`, and no bypass actor, ever.** An
exemption reaches every rule of the ruleset that lists it, so these sit apart from
`main-protection`, whose exemption, once there is one, must not reach them. Rulesets add up:
every write to `main` answers to both.

`required_linear_history` is not the same as turning merge commits off. The merge methods are
settings, turned back on by one call that leaves no record; the rule holds the shape against
them drifting back.

## tag-protection.json

**`deletion`, `non_fast_forward` and `update`, on `refs/tags/**/*`, and no bypass actor.** A
version must never name two sets of bits. The first two rules read as complete tag
protection and are not: moving a tag forward to a later commit is a fast-forward, which
neither refuses. `update` refuses any move of a tag that exists and admits one that does not,
so a tag is create-once. `**/*` because `*` stops at a slash: `refs/tags/*` would leave a tag
named with one free to move. No bypass actor, the release's included, since an exemption here
would be an exemption from the one thing this ruleset is for.

Who may create a `v` tag is the release's alone, in `version-tag-protection`; see below.

## The release's App

A release (`.github/workflows/release.yml`, D12) publishes, then moves `main` to a commit
GitHub makes for its App, and its publishing creates the version's tag. Both are writes the
rulesets refuse to everyone else. The App is `gumption-release`, App ID 6174570, owned by the
maintainer and installed on Gumption alone; it writes as `gumption-release[bot]`. It was
installed before any payload named it.

- **`main-protection.json`** lists the App as its one bypass actor, in mode `always`:
  `{"actor_id": 6174570, "actor_type": "Integration", "bypass_mode": "always"}`. In mode
  `exempt` its writes would pass without being recorded, and the exemption could never be
  shown.
- **`version-tag-protection.json`**, a ruleset of its own, holds `creation` alone on
  `refs/tags/v*` and `refs/tags/v*/**/*`, with the App its one bypass actor, in mode `always`.
  The newest version tag is what tells a release that the one before was left half-done, and
  finishing one moves `main` past every review; were creation open, anything able to write the
  repository's contents could name a version, and since no tag can be deleted, every release
  after it would be refused. Two patterns because each misses what the other covers:
  `refs/tags/v*` stops at a slash and leaves `v9/x` to anyone, and `refs/tags/v*/**/*` leaves
  `v9.0.0`. A tag that does not start with `v` stays open to create, and nobody may change it.
- **`main-history-protection.json` and `tag-protection.json` list nobody, the App included.**
  The App adds one commit by fast-forward and creates tags without moving them, so it needs
  nothing either withholds, and an exemption there would be from the one thing each is for.

Each is proven by an attempt: a `v` tag pushed by the maintainer is refused; the release's
write to `main` is in the rule log as a bypass naming the App; adding a file to a published
release is refused; and a run from another branch is refused the `release` environment. The
first was proven on 2026-12-11, and the other three at the first release, 0.1.0; D12 in
`docs/decisions.md` records each.

## Proving it bites

A ruleset can match its file, read as active, and still let through what it was written to
stop. So each is proven by an attempt, and the attempt is recorded where the change is:

- push a commit straight to `main`: refused;
- push a scratch tag, then move it and delete it: both refused;
- a pull request shows each required context, and does not merge until each passes;
- GitHub's log of what each rule decided (`gh api repos/TylerVigario/gumption/rulesets/rule-suites`)
  names the ruleset that refused.

## Set by hand, not in a file

These have no ruleset to hold them, and some no API to write them; each is read back after it
is set.

- **The `workflow-lockfile` Actions policy**, in Settings, Actions, Policies: Require lockfile,
  all workflows, Active. Without it the lockfile binds only the workflows it records, and one
  added later runs whatever its tags point at; with it, a workflow the lockfile leaves out never
  starts. Proven by starting one that is left out: its run ends in a startup failure.
- **Which actions may run:** only GitHub's own, and each pinned to a full commit, which the
  lockfile's commits satisfy.
- **The workflow token** can read and nothing more by default, and cannot approve a pull request.
- **Copilot's auto-approval**, in Settings, Copilot, Code review: "Allow Copilot to approve pull
  requests" and "Allow Copilot approvals to count toward merge requirements" off. An approval
  from something that is not a person reads as reviewed when nobody was.
- **CodeQL's default setup** off: CodeQL runs from `.github/workflows/codeql.yml`, where its
  query suite is a line in a file.
- **The release's App**, in the maintainer's Developer settings: Contents read and write,
  Metadata read, nothing else; no webhook; installed on Gumption alone. A release that edits a
  workflow would also need the Workflows permission; this one does not. The App is private,
  and the API answers 404 about it to `gh`'s OAuth login, so it is read back on its own pages:
  Permissions & events, and its installation's repository access.
- **The `release` environment**, in Settings, Environments: deployable from `main` alone (a
  branch policy naming `main`), with administrators not allowed to bypass it, and no required
  reviewer or wait timer. Its secret `RELEASE_APP_PRIVATE_KEY` holds the App's private key, and
  its variable `RELEASE_APP_CLIENT_ID` the App's client ID. A repository secret would reach any
  run of any branch; this one reaches only a job on `main` that declares the environment.
  Set the secret from the key's file, as GitHub downloaded it, rather than pasting it:
  `gh secret set RELEASE_APP_PRIVATE_KEY --env release < <the key>.pem`. A key that lost its
  line breaks or was cut short is refused only when a release needs the token ("Invalid
  keyData"), as the first release's was, and a secret cannot be read back to check it.
  Read back with `gh api repos/TylerVigario/gumption/environments/release` and its
  `deployment-branch-policies`.
- **Immutable releases** on, in Settings, General, Releases: a published release's tag and
  files cannot change. Read back with `gh api repos/TylerVigario/gumption/immutable-releases`.
- **Every commit on `main` is signed, and no rule requires it.** A signature binds a commit to
  whoever made it, where an author's name is a string anyone may type. The maintainer signs
  their own commits and tags with their key, and GitHub signs each squash it makes, so every
  commit a merge puts on `main` is signed already. The rule that would require signatures,
  `required_signatures`, checks a pull request's commits, which the squash discards, and it
  cannot be narrowed to the maintainer: it would turn contributors away over a key and protect
  nothing that lands.
