# CLAUDE.md

This file guides Claude Code and contributors working in this repository. [README.md](README.md) introduces the
package, [CONTRIBUTING.md](CONTRIBUTING.md) covers building, tests, pull requests and releases, and
[docs/architecture](docs/architecture/README.md) states the rules the code keeps.

## What this repository is

`Reeve.EntityFrameworkCore.AdvisoryLocks`: typed PostgreSQL advisory locks for EF Core and Npgsql, published to
nuget.org. It is a general library: a value that belongs to one consumer is an argument, never a default.

## Build and test

```bash
dotnet build Reeve.AdvisoryLocks.slnx -c Release
dotnet test tests/Reeve.EntityFrameworkCore.AdvisoryLocks.Tests -c Release
dotnet test tests/Reeve.EntityFrameworkCore.AdvisoryLocks.IntegrationTests -c Release
```

The only target framework is `net11.0`. The unit project needs no database. The integration project needs Docker and
starts PostgreSQL 18 with Testcontainers. CI runs both on every pull request.

## Rules to read before changing code

The invariants are in [docs/architecture](docs/architecture/README.md#invariants). The ones that decide most changes:

- A key renders the same SQL in every release, because replicas on different versions must contend on the same lock.
  Do not change how a key factory or an encoding turns its arguments into SQL.
- All `pg_advisory_*` SQL lives in `AdvisoryLockSql.cs`, which also decides the command timeout of every lock statement
  (a timed try's stays above its `lock_timeout`). A new lock-acquiring method follows the same rule.
- A session lock is for leader election and start-up steps that outlive a transaction. Anything that fits in a
  transaction uses the transaction forms.
- A namespace id is never reused or renumbered by its owner.
- The package is `IsAotCompatible` and its trim and AOT warnings are errors. Do not add reflection, a serializer or an
  EF query; run the AOT consumer check ([CONTRIBUTING](CONTRIBUTING.md#building-and-testing)) after a change to the source.
- The public API is compatibility surface. A breaking change needs a major version and a `CHANGELOG.md` entry
  ([releasing](CONTRIBUTING.md#releasing)).

## Engineering principles

Refuse rare cases instead of building mechanisms for them. The code does not have to survive every misuse: whoever
sets out to break an installation will manage it, and what matters is that the damage is noticed early and named in
plain words. Before adding a fallback, recovery path, retry, second check, compatibility shim or tolerant reader, ask
how often the case really occurs. If it is extremely rare, or only hand-crafted input reaches it, detect it, refuse it
with a clear error that says what the operator can do, and document the refusal. Stopping is a valid outcome; the
system does not have to recover from everything. When the choice is between a cheap detection with a refusal and heavy
machinery or a hopeful rescue, choose the refusal.

Source code carries no comments. Do not add any, including the explanatory comments a generated change tends to
carry: names, types and tests carry the meaning, and the documentation carries what code cannot show. The exceptions
are tool and compiler directives, doc comments on the public API of published packages, and licence headers of
vendored files.

When review finds a serious defect, fix its cause and every other place that relies on the same assumption, not only
the line that showed it. When a plan disagrees with the code, the code wins.

Never claim a build or a test passed without the output that shows it. If you could not run something, say so.

## Tests

A test proves behaviour, never a value: assert what the code does, not that a constant holds its literal or that a
file contains a line. Never write a test that reads source or project files and matches a pattern. No fixed sleeps and
no wall-clock assertions; use fake time or an awaited signal, and prove a blocked wait through the server
(`pg_blocking_pids`). Lock behaviour is tested against a real PostgreSQL in a container, and key encodings against
hand-written SQL, never against a constant. The test stack is xUnit v3.

## Documentation

Update the documentation a change affects in the same pull request. Describe the system as it is now, without
history. Use no internal hostnames, private addresses, home paths or credentials, in docs or anywhere else in a diff.
Do not commit plans, task lists, notes or scratch files.

## Pull requests

Open a pull request against `main` when the branch is finished and its tests pass. Push follow-up commits rather than
force-pushing during review. Leave the Claude Code session link out of pull request descriptions, comments and
reviews, and end a description written by Claude with:

`🤖 Generated with [Claude Code](https://claude.com/claude-code)`
