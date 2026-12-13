# Contributing

## Building and testing

You need the .NET 11 SDK. The integration tests also need Docker: they start PostgreSQL 18 with Testcontainers.

```bash
dotnet build Reeve.AdvisoryLocks.slnx -c Release
dotnet test tests/Reeve.EntityFrameworkCore.AdvisoryLocks.Tests -c Release              # no database
dotnet test tests/Reeve.EntityFrameworkCore.AdvisoryLocks.IntegrationTests -c Release   # needs Docker
```

For how the library works internally, see [docs/architecture](docs/architecture/README.md).

## Pull requests

Open pull requests against `main`. The CI workflow (`.github/workflows/ci.yml`) builds and runs both test
projects on every pull request and every push to `main`. Update the affected page under `docs/` and the
CHANGELOG in the same pull request as the change.

CodeRabbit reviews a pull request once, when it is opened against `main` or a `release/` branch. Later pushes are not
reviewed automatically: comment `@coderabbitai review` to review the commits since the last review, or
`@coderabbitai full review` to review the whole change again. Renovate's pull requests are skipped. Its settings live
in `.coderabbit.yaml`.

The workflow runs its job only when a path the job depends on changed: a change to the documentation alone runs
nothing. The `changes` job in `ci.yml` lists the paths behind it; when the job starts reading files from a new place,
add that place to its list. A change to `ci.yml` runs the job, and so does a run started by hand. A push to `main` is
compared with the last green run on `main`, so areas changed by a run that was replaced or failed are tested by the
next one. A job that is left out is skipped, which does not block a merge. The SonarQube Cloud analysis runs inside
`build-and-test` and is left out with it, so a change to any workflow file or to `renovate.json`, which the analysis
reads, runs that job. Moving or deleting the root `README.md`, which `dotnet pack` includes, is not caught.

Renovate keeps NuGet packages and GitHub Actions versions up to date. .NET major versions are bumped by hand
together with the target framework.

## Static analysis

The `build-and-test` job also uploads a SonarQube Cloud analysis when the `SONAR_TOKEN` secret is present. The
project uses the built-in **Sonar way comprehensive** quality profile, and everything else about the analysis lives
in `.github/sonarqube/SonarQube.Analysis.xml`, which the scanner reads through `/s:`: coverage settings and the rules
the repository turns off. SonarQube Cloud raises only rules scoped to test code in the test projects.

No method may exceed a cognitive complexity of 15 (S3776). The rule is on in SonarQube Cloud and reports on the pull
request; split the method rather than raising the limit.

| Rule | Why it is off |
|---|---|
| S108 empty block | An empty `catch` of a named exception is the deliberate form here, and the rule asks for a comment, which the code does not carry. Swallowing a generic exception is still caught by S2486. |
| S3267 loop to LINQ | A plain loop is kept where it allocates less; the choice is not a defect. |
| S3358 nested ternary | Style only. |
| S2325 could be static | Duplicates CA1822, which the build already reports. |
| S3265 bitwise on a non-flags enum | Npgsql composes `NpgsqlDbType.Array` with an element type by bitwise or; that is its API. |
| S1994 loop counter not in the condition | Flags the `for (var attempt = 1; ; attempt++)` retry form. |
| S3871 exception type not public | Internal exceptions that never leave the assembly are deliberate. |
| S1075 hard-coded path | Flags documented default paths and URIs. |
| S2094 empty class | Flags marker types. |
| S2699 test without an assertion | Tests prove behaviour through awaited signals and shared helpers that the rule does not recognise. |
| S3236 caller information passed explicitly | A guard on a member of an argument passes the argument's name, so `ParamName` names a parameter, as S3928 asks. |
| S6667 exception not passed to the log call | An expected condition, such as a timeout the code waits for or a lost race, is logged as a sentence; its stack trace says nothing. |
| S107 too many parameters | Constructors take their injected dependencies, and internal helpers take the state they work on explicitly. A parameter object made only to lower the count adds a type without making the code clearer. |

A rule is turned off here, with its reason in this table, never in the SonarQube Cloud quality profile. A single
finding that is wrong, or one the code keeps on purpose, is marked as a false positive or won't fix in SonarQube Cloud.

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
