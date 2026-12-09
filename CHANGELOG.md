# Changelog

All notable changes to `Reeve.EntityFrameworkCore.AdvisoryLocks` are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## 1.1.1 - 2026-12-09

### Changed

- The package is marked `IsAotCompatible`, with the trim and AOT analyzer warnings as errors in its project, so a
  trimmed or NativeAOT application gets no warning from it and a later change that needs reflection fails the build.
  The code itself did not change. A consumer that builds a `DbContext` still gets EF Core's own warnings and needs
  a compiled model; see "Trimming and NativeAOT" in the application guide.

### Added

- Two NativeAOT consumer programs under `tests/`, published and run by an opt-in integration test
  (`REEVE_AOT_CHECK=1`) against PostgreSQL in a container.

## 1.1.0 - 2026-11-30

### Changed

- Every lock method (transaction and session, waits and tries) now refuses a hot standby with
  `InvalidOperationException` before it sends the lock statement, as a lock taken there excludes nothing on the
  primary. The check reads the server-reported `in_hot_standby` parameter (PostgreSQL 14 and newer) or asks
  `pg_is_in_recovery()` once per server session. **Behaviour change:** code that locked on a standby now throws;
  set the new `AdvisoryLockOptions.RequirePrimary` to `false` to keep the old behaviour.
- `AdvisorySessionLock.LockAsync` and `TryLockAsync` on a `DatabaseFacade` now throw `InvalidOperationException`
  while the context has a transaction. EF closes a connection it opened for a transaction when the transaction
  ends, which dropped the lock without an error. **Behaviour change:** take the session lock before beginning
  the transaction. `UnlockAsync` and `IsHeldAsync` are unchanged.
- The documentation states that a session lock is reentrant per server session, not per owner, so a connection
  that holds one must not be shared. Npgsql 11 has no multiplexing, so one connection is one session; a test
  now fails if a later Npgsql accepts `Multiplexing` again.
- The release workflow is split into a read-only `build` job, a `publish` job in the `nuget` environment that
  alone can request an OIDC token, and a `github-release` job that alone can write to the repository; neither
  of the last two runs repository code. A tag whose commit is not on `main` is not released. All GitHub
  Actions are pinned to commit SHAs, and Renovate keeps the pins current.

### Added

- `AdvisoryLockOptions.RequirePrimary` (default `true`).

## 1.0.1 - 2026-11-26

### Changed

- The README is shorter. The full key, timeout and tracing reference moved to the application guide
  (`docs/operations/README.md`), which also documents `AdvisoryLockNamespace.Registered`, the `mode` of
  `UnlockAsync` and `IsHeldAsync`, key equality, argument limits and error cases.
- Build and test commands are documented in CONTRIBUTING only, not in the package README.
- Each release now also has a GitHub Release with its CHANGELOG section.

## 1.0.0 - 2026-11-25

First release. The package targets `net11.0`, depends on `Npgsql` 11 and
`Microsoft.EntityFrameworkCore.Relational` 11, and ships its XML documentation.

### Added

- `AdvisoryLockKey`: `Of(namespace, long)`, `Of(namespace, string)`, and `FromRaw`, `FromHashedText` and
  `FromIntPair` for keys fixed elsewhere.
- `AdvisoryLockNamespace`: a per-process registry that refuses a name or an id claimed twice.
- Transaction-scoped locks on `DatabaseFacade` and `NpgsqlTransaction`: `AdvisoryXactLockAsync`,
  `TryAdvisoryXactLockAsync` and a timed try, exclusive or shared.
- `AdvisorySessionLock`: `LockAsync`, `TryLockAsync`, `UnlockAsync` and `IsHeldAsync` over `NpgsqlConnection`
  and `DatabaseFacade`.
- An optional `commandTimeout` on the waiting methods, the session `try` and `unlock`, and the timed try. The
  timed try always answers within its own timeout.
- The timed try suspends `statement_timeout` for its wait and, on a cancellation or a server error, rolls back
  to its savepoint so the transaction stays usable.
- Tracing: an `ActivitySource` named like the assembly (`AdvisoryLockTelemetry.ActivitySourceName`, version
  equal to the package version) emits one activity per acquisition attempt, started before the lock
  statement is sent, with the key, mode, scope, try flag and timeout as tags and the outcome (`acquired`,
  `refused`, `timed_out`, `cancelled`, `error`) when it stops. Without a listener no activity is created.
  Unlock and `IsHeldAsync` emit nothing.
