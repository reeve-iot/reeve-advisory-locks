# Contributing

## Building and testing

You need the .NET 11 SDK. The integration tests also need Docker: they start PostgreSQL 18 with Testcontainers.

```bash
dotnet build Reeve.AdvisoryLocks.slnx -c Release
dotnet test tests/Reeve.EntityFrameworkCore.AdvisoryLocks.Tests -c Release              # no database
dotnet test tests/Reeve.EntityFrameworkCore.AdvisoryLocks.IntegrationTests -c Release   # needs Docker
```

The two `AotConsumer` projects under `tests/` are small programs published with `PublishAot` that take and release
locks on a real server. Publishing a NativeAOT binary takes minutes and needs a native toolchain (clang and the
zlib headers on Linux), so CI does not run it. Run it before a release and after a change to the source:

```bash
REEVE_AOT_CHECK=1 dotnet test tests/Reeve.EntityFrameworkCore.AdvisoryLocks.IntegrationTests -c Release --filter "FullyQualifiedName~AotConsumerTests"
```

The test publishes each consumer, requires the `Npgsql` one to publish with no warning at all and the
`EntityFrameworkCore` one to carry only EF Core's own `IL2104` and `IL3053` assembly warnings, then runs the binary
against the test container. The `EntityFrameworkCore` consumer has a compiled model in `CompiledModels`; regenerate it
with `dotnet ef dbcontext optimize -o CompiledModels -n Reeve.EntityFrameworkCore.AdvisoryLocks.AotConsumer.CompiledModels --nativeaot` after changing its context.

For how the library works internally, see [docs/architecture](docs/architecture/README.md).

## Pull requests

Open pull requests against `main`. The CI workflow (`.github/workflows/ci.yml`) builds and runs both test
projects on every pull request and every push to `main`. Update the affected page under `docs/` and the
CHANGELOG in the same pull request as the change.

Renovate keeps NuGet packages and GitHub Actions versions up to date. .NET major versions are bumped by hand
together with the target framework.

## Releasing

1. Move the changes under a new version heading in `CHANGELOG.md` and set `<Version>` in
   `Directory.Build.props` to the same version.
2. Merge to `main`, then push the tag `vX.Y.Z` on `main`.

The Release workflow (`.github/workflows/release.yml`) has three jobs:

1. `build` (read-only access to the repository) stops unless the tagged commit is on `main` and `CHANGELOG.md`
   has a section for the version, then builds, runs the unit tests (the integration tests run in CI) and packs
   with the version taken from the tag. It uploads the package and the release notes as an artifact.
2. `publish` runs in the `nuget` environment, so it waits for an approval there. It downloads the artifact and
   pushes it to nuget.org with trusted publishing. It is the only job that can request an OIDC token, and it
   does not check out or run any repository code.
3. `github-release` creates the GitHub Release for the tag, with the version's `CHANGELOG.md` section as its
   notes and the package attached. It is the only job that can write to the repository, and it runs no
   repository code either.

Every action is pinned to a full commit SHA with the version in a comment; Renovate
(`helpers:pinGitHubActionDigests`) keeps the pins and comments current.

A stable version is published once. To correct a bad release, publish the next version.

Publishing needs the `NUGET_USER` Actions variable (the nuget.org account name), a nuget.org trusted
publishing policy for this repository and `release.yml`, and a `nuget` environment (Settings, Environments) with
required reviewers and a deployment rule that allows only `v*` tags.

`README.md` is packed as the NuGet readme, so it must stay at the repository root and its links to other
repository files must be absolute.
