# BIMPlugins.Nuke

[![Visual Studio 2026](https://img.shields.io/badge/Visual%20Studio-2026-blue)](https://github.com/Samveyil/BIMPlugins.Nuke)
[![Nuke](https://img.shields.io/badge/Nuke-Build-blue)](https://nuke.build/)
[![NuGet](https://img.shields.io/nuget/v/BIMPlugins.Nuke.svg)](https://www.nuget.org/packages/BIMPlugins.Nuke)
[![License MIT](https://img.shields.io/badge/License-MIT-blue.svg)](https://github.com/Samveyil/BIMPlugins.Nuke/blob/master/LICENSE.txt)

A base [NUKE](https://nuke.build) build class for Revit add-ins. It builds a project for several Revit versions in one run, copies the output to the Revit add-ins folder and publishes NuGet packages.

## Requirements

- .NET SDK 10, and a `_build` project that targets `net10.0`
- For .NET Framework add-ins: MSBuild from Visual Studio 2026 or 2022

Only the `_build` project has to target `net10.0`. The add-ins themselves can target any framework, for example `net48` or `net8.0-windows`.

With Visual Studio 2022, .NET Framework add-ins also need .NET SDK 9 installed, because its MSBuild can't use SDK 10.

## Installation

Add the package to your `_build` project:

```bash
dotnet add package BIMPlugins.Nuke
```

or

```xml
<PackageReference Include="BIMPlugins.Nuke" Version="2.0.2" />
```

`Nuke.Common` is installed with it, so you don't need to reference it separately.

## Usage

Inherit your build class from `BIMPluginsBuild`:

```C#
using BIMPlugins.Nuke;
using Nuke.Common;
using Nuke.Common.ProjectModel;

class Build : BIMPluginsBuild
{
    protected override int MajorVersion => 0;
    protected override int MinorVersion => 1;
    protected override int MaintenanceVersion => 9;

    [Solution("BIMPlugins.ExtStorage.sln")]
    protected override Solution Solution { get; }

    protected override string ProjectName => "BIMPlugins.ExtStorage";

    protected override string[] Configurations { get; } = { "R2024", "R2025" };

    public static int Main() => Execute<Build>(x => x.CopyDllsToRevitFolder);
}
```

## Settings

| Member | Required | Description |
|---|---|---|
| `MajorVersion`, `MinorVersion`, `MaintenanceVersion` | yes | Assembly/package version. See *Versioning* below. |
| `Solution` | yes | Solution that contains the project. |
| `ProjectName` | yes | Project to build. An exact name match comes first, then the first project whose name contains this string. |
| `UseRevitVersionAsMajor` | no | Take the major version from the configuration name. Default: `true` if the major version is `0`. |
| `ReleaseVersion` | no | Version to use instead of the one in code, command line only (`--release-version`). Default: none. |
| `VersionSuffix` | no | Pre-release suffix (`beta.1` => `1.2.0-beta.1`). Default: none. |
| `Configurations` | no | Build configurations, built one after another. Default: `<Configurations>` from the `.csproj`. See *Configurations* below. |
| `ReleaseBranch` | no | Branch that `ReleasePackage` releases from. Default: `master`. |
| `FolderName` | no | Folder name inside `Addins\<year>\`. Default: `ProjectName`. |
| `MSBuildPath` | no | Path to MSBuild for .NET Framework projects. Default: the `MSBUILD_EXE` environment variable, then the latest installed Visual Studio. |
| `NugetUser` | no | nuget.org user for Trusted Publishing from GitHub Actions. Default: none. |
| `NugetSource` | no | NuGet feed for publishing. Default: nuget.org (`https://api.nuget.org/v3/index.json`). |

### Configurations

By default the list comes from the `.csproj`:

```xml
<Configurations>Debug R2024;R2024;R2025;R2027</Configurations>  <!-- builds R2024, R2025, R2027 -->
<Configurations>Debug;Release</Configurations>                  <!-- builds Release -->
```

Debug configurations are skipped. If some names contain a Revit year, only those are built. To build others, override `Configurations` or pass them on the command line:

```bash
nuke Compile --configurations R2024 "Debug R2024"
```

The configuration name must contain the Revit year (`R2019`, `2019`, `Revit2019`, …) if the major version is taken from it or you use `CopyDllsToRevitFolder`. Otherwise any name works, for example `Release`.

`CopyDllsToRevitFolder` takes the files from the output folder set in the `.csproj`. A project with several `<TargetFrameworks>` can't be copied.

### Versioning

By default, if `MajorVersion` is `0`, the major version is taken from the configuration name:

```
MajorVersion = 0, MinorVersion = 1, MaintenanceVersion = 9
R2019 => 2019.1.9
R2024 => 2024.1.9
```

Otherwise the version is `MajorVersion.MinorVersion.MaintenanceVersion` for all configurations.

To get a real `0.x.y` version (for example `0.0.9`), turn the Revit-year rule off:

```C#
protected override int MajorVersion => 0;
protected override int MinorVersion => 0;
protected override int MaintenanceVersion => 9;
protected override bool UseRevitVersionAsMajor => false; // => 0.0.9
```

### Version from the command line

`--release-version` (or the `RELEASE_VERSION` environment variable) replaces the version from code, so `Build.cs` doesn't have to be edited:

```bash
nuke Compile --release-version 0.8.1          # 2019.8.1, 2020.8.1, ...
nuke Compile --release-version v1.2.0-beta.1  # 1.2.0-beta.1
```

In your own targets, for example an installer, call `GetReleaseVersion()` to get this version.

### Pre-release versions

Set `VersionSuffix` to add a pre-release label:

```bash
nuke Compile --version-suffix beta.1   # 1.2.0 => 1.2.0-beta.1
```

or in code:

```C#
protected override string VersionSuffix => "beta.1";
```

## Targets

| Target | Description |
|---|---|
| `Clean` | Cleans the project's `bin` and `obj` folders. |
| `Compile` | Builds every configuration. Projects that target only .NET Framework (`net4*`) are built with MSBuild, others with `dotnet build`. |
| `CopyDllsToRevitFolder` | Builds, then copies the output to `%AppData%\Autodesk\Revit\Addins\<year>\<FolderName>`. The target folder is recreated on each run. Stops before deleting anything if there is no build output or Revit has the files open. |
| `PushToNugetRepository` | Pushes all `*.nupkg` files found in the project folder to `NugetSource`. Duplicates are skipped. Fails if no packages are found, so run `Compile` first. |
| `ReleasePackage` | Creates a version tag and pushes it to `origin`, which starts the publish workflow. See *Releasing* below. |

Run a target:

```bash
nuke CopyDllsToRevitFolder
nuke CopyDllsToRevitFolder --configurations R2023 R2024
```

## Publishing packages

`PushToNugetRepository` pushes to `NugetSource`, which is nuget.org by default. To publish to another feed, for example GitHub Packages, override it:

```C#
protected override string NugetSource => "https://nuget.pkg.github.com/<owner>/index.json";
```

or pass it on the command line: `--nuget-source <url>`.

### Trusted Publishing (recommended for nuget.org)

From GitHub Actions the target can publish to nuget.org with no API key at all, using [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing): it exchanges the workflow's OIDC token for a short-lived key.

1. On nuget.org open *Trusted Publishing* and create a policy for your repository and workflow file.
2. In the workflow allow OIDC and pass your nuget.org user name:

```yaml
permissions:
  id-token: write
  contents: read

steps:
  - uses: actions/checkout@v5
  - run: ./build.cmd PushToNugetRepository --nuget-user <your nuget.org user>
```

The user can also be set with the `NUGET_USER` environment variable or by overriding `NugetUser` in code. If an API key is passed as well, the key is used.

### API key

Outside GitHub Actions, or for other feeds, the target needs an API key:

- **nuget.org** — create a key at <https://www.nuget.org/account/apikeys> with the *Push* scope.
- **GitHub Packages** — a classic personal access token with the `write:packages` scope.

**Never put the key in source code.** Pass it in one of these ways:

```bash
# command-line argument
nuke PushToNugetRepository --nuget-api-key <token>

# environment variable (Windows, persistent)
setx NUGET_API_KEY "<token>"
nuke PushToNugetRepository

# encrypted NUKE secrets (stored in .nuke/parameters.json, asks for a password)
nuke :secrets
```

In GitHub Actions store the key as a repository secret:

```yaml
steps:
  - run: ./build.cmd PushToNugetRepository
    env:
      NUGET_API_KEY: ${{ secrets.NUGET_API_KEY }}
```

For GitHub Packages the built-in `${{ secrets.GITHUB_TOKEN }}` with `permissions: packages: write` is enough.

## Releasing

`ReleasePackage` publishes a release through GitHub Actions:

```bash
nuke ReleasePackage
```

It creates the tag `v{MajorVersion}.{MinorVersion}.{MaintenanceVersion}` (plus `-{VersionSuffix}` if set) and pushes it. Before that it checks that:

- the working copy has no uncommitted changes;
- the tag does not exist locally or on `origin`;
- all commits are pushed;
- you are on `ReleaseBranch`, and `CHANGELOG.md`, if there is one, has a dated section for the version, like `## [0.5.9] - 2026-12-15`.

The last check is skipped for pre-release versions.

The version can also be passed on the command line:

```bash
nuke ReleasePackage --release-version 0.5.9
```

With major version `0` the tag is `v0.5.9`, and the packages get the Revit version as major: `2019.5.9` … `2025.5.9`.

The tag starts a workflow in your repository that builds and pushes the packages. `RELEASE_VERSION` gives the packages the version from the tag. For example:

```yaml
name: Publish

on:
  push:
    tags: ['v*']

permissions:
  id-token: write
  contents: read

jobs:
  publish:
    runs-on: windows-latest
    env:
      RELEASE_VERSION: ${{ github.ref_name }}
    steps:
      - uses: actions/checkout@v5
      - uses: actions/setup-dotnet@v5
        with:
          dotnet-version: 10.0.x
      - run: dotnet run --project build/_build.csproj -- Compile
      - run: dotnet run --project build/_build.csproj --no-build -- PushToNugetRepository --nuget-user <your nuget.org user>
```

## License

This project is [licensed](https://github.com/Samveyil/BIMPlugins.Nuke/blob/master/LICENSE.txt) under the [MIT License](https://en.wikipedia.org/wiki/MIT_License).

---

Do you like this project? Please [star this project on GitHub](https://github.com/Samveyil/BIMPlugins.Nuke/stargazers)!
