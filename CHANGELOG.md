# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [2.0.3] - 2026-12-16

### Fixed
- If `<Configurations>` takes several lines in the `.csproj`, all of them are built, not only the last line.
- A configuration listed twice is built once.

## [2.0.2] - 2026-12-16

### Added
- `GetReleaseVersion()` can be called from `Build.cs`, for example to give an installer the same version.

### Fixed
- `Could not load file or assembly 'NuGet.Frameworks'` at the start of a build with recent .NET 10 SDKs.

## [2.0.1] - 2026-12-15

### Fixed
- The order of `<TargetFrameworks>` no longer matters: a project with `net4*` and newer frameworks is built with `dotnet build`.

## [2.0.0] - 2026-12-15

### Added
- `--release-version` / `RELEASE_VERSION` sets the version without editing `Build.cs`, for example from a git tag.
- `ReleasePackage` releases only from `ReleaseBranch` (`master` by default) and only if `CHANGELOG.md` has the version. Pre-releases skip both checks.

### Changed
- **Breaking:** the `_build` project must target `net10.0`. Add-ins can still target .NET Framework or .NET 8.
- **Breaking:** `PushToNugetRepositiry` is renamed to `PushToNugetRepository`.
- **Breaking:** without `Configurations` in `Build.cs` the list comes from the `.csproj` instead of `R2019`–`R2025`.
- **Breaking:** a configuration without a Revit year fails if the major version is `0`. Before, it got version `0.x.y`.
- `Nuke.Common` 10.1.0 is installed with the package.
- Visual Studio 2026 is supported.
- `CopyDllsToRevitFolder` takes the files from the output folder set in the `.csproj`, not from `bin\Release\<year>`.
- `ProjectName` prefers an exact match.

### Fixed
- `--nuget-api-key` and `NUGET_API_KEY` were ignored.
- `CopyDllsToRevitFolder` keeps the old add-in if there is nothing to copy or Revit is open.
- `CopyDllsToRevitFolder` works with configuration names like `2019` and `Revit2019`.
- Projects with both `net48` and `net8.0-windows` configurations build correctly.

### Security
- Patched versions of `System.Security.Cryptography.Xml` and `NuGet.Packaging`.

### Migrating from 1.x
1. In `_build.csproj` set `TargetFramework` to `net10.0` and `BIMPlugins.Nuke` to 2.0.0, and remove `Nuke.Common`.
2. In the workflow set `dotnet-version: 10.0.x` and rename `PushToNugetRepositiry`. The step that locates MSBuild can be removed.

To stay on 1.x, use version `1.1.5` instead of `*`.

## [1.1.5] - 2026-11-05

### Added
- `ReleasePackage` target: creates the tag `v{MajorVersion}.{MinorVersion}.{MaintenanceVersion}` (plus `-{VersionSuffix}`) and pushes it to start the publish workflow. Checks for uncommitted changes, existing tags and unpushed commits first.

### Changed
- Default `Configurations` are now `R2019`–`R2025`.
- `PushToNugetRepositiry` fails if no `.nupkg` files are found instead of finishing without pushing anything.

## [1.1.4] - 2026-11-03

### Added
- Trusted Publishing in `PushToNugetRepositiry`: in GitHub Actions with `--nuget-user` / `NUGET_USER` and `permissions: id-token: write` the target gets a short-lived nuget.org key itself, no API key needed.
- `NugetUser` parameter.

## [1.1.3] - 2026-11-03

First release on nuget.org.

### Added
- `UseRevitVersionAsMajor`: turn off the Revit-year major version to get real `0.x.y` versions.
- `VersionSuffix` parameter for pre-release versions (`--version-suffix beta.1`).
- Package icon, license expression, tags and repository metadata.

### Changed
- The NuGet API key is read from `--nuget-api-key` / `NUGET_API_KEY` instead of being hardcoded.
- `NugetSource` is a parameter and defaults to nuget.org.
- Parameter descriptions are in English.

### Security
- Removed a hardcoded API key. Versions up to 1.1.2 (GitHub Packages only) contain a revoked key and should not be used.

## 1.1.2 and earlier

Published to GitHub Packages only.

[2.0.1]: https://github.com/Samveyil/BIMPlugins.Nuke/compare/v2.0.0...v2.0.1
[2.0.0]: https://github.com/Samveyil/BIMPlugins.Nuke/compare/v1.1.5...v2.0.0
[1.1.5]: https://github.com/Samveyil/BIMPlugins.Nuke/compare/v1.1.4...v1.1.5
[1.1.4]: https://github.com/Samveyil/BIMPlugins.Nuke/compare/v1.1.3...v1.1.4
[1.1.3]: https://github.com/Samveyil/BIMPlugins.Nuke/tree/v1.1.3
