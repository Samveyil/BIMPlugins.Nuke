using Nuke.Common;
using Nuke.Common.IO;
using Nuke.Common.ProjectModel;
using Nuke.Common.Tooling;
using Nuke.Common.Tools.DotNet;
using Nuke.Common.Tools.Git;
using Nuke.Common.Tools.MSBuild;
using Serilog;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using static Nuke.Common.Tools.DotNet.DotNetTasks;

namespace BIMPlugins.Nuke
{
    public abstract class BIMPluginsBuild : NukeBuild
    {
        protected abstract int MajorVersion { get; }
        protected abstract int MinorVersion { get; }
        protected abstract int MaintenanceVersion { get; }

        // R2024 => 2024.x.y
        protected virtual bool UseRevitVersionAsMajor => GetReleaseVersion().StartsWith("0.");

        [Parameter("Version to use instead of the one in code, e.g. 1.2.0 or v1.2.0-beta.1")]
        protected readonly string ReleaseVersion = null;

        [Parameter("Pre-release suffix, e.g. beta.1 => 1.2.0-beta.1")]
        protected virtual string VersionSuffix { get; } = string.Empty;

        [Parameter("NuGet source URL")]
        protected virtual string NugetSource { get; } = @"https://api.nuget.org/v3/index.json";
        [Parameter("NuGet API key (--nuget-api-key or env NUGET_API_KEY)"), Secret]
        protected readonly string NugetApiKey = null;

        [Parameter("nuget.org user for Trusted Publishing from GitHub Actions (--nuget-user or env NUGET_USER)")]
        protected virtual string NugetUser { get; } = string.Empty;

        [Solution] protected abstract Solution Solution { get; }

        [Parameter("Name of the project to build")]
        protected abstract string ProjectName { get; }
   
        [Parameter("Name of the Revit add-in folder to copy into")]
        protected virtual string FolderName { get; set; } = string.Empty;

        [Parameter("Configurations to build, by default taken from the .csproj")]
        protected virtual string[] Configurations { get; } = Array.Empty<string>();

        protected virtual string ReleaseBranch => "master";

        protected virtual string MSBuildPath => MSBuildLocator.Find();

        private Project LibraryProject =>
            (Solution.AllProjects.FirstOrDefault(project => project.Name.Equals(ProjectName, StringComparison.OrdinalIgnoreCase))
             ?? Solution.AllProjects.FirstOrDefault(project => project.Name.Contains(ProjectName)))
            .NotNull($"Project '{ProjectName}' is not found in the solution");

        private static readonly Regex RevitYear = new(@"20\d{2}");

        private static string GetRevitVersion(string configuration)
        {
            var match = RevitYear.Match(configuration);
            Assert.True(match.Success, $"No Revit year in configuration '{configuration}'");
            return match.Value;
        }

        private string GetVersion(string configuration)
        {
            var version = GetReleaseVersion();
            return UseRevitVersionAsMajor
                ? GetRevitVersion(configuration) + version.Substring(version.IndexOf('.'))
                : version;
        }

        protected string GetReleaseVersion()
        {
            var version = $"{MajorVersion}.{MinorVersion}.{MaintenanceVersion}";
            var suffix = VersionSuffix;

            if (!string.IsNullOrWhiteSpace(ReleaseVersion))
            {
                var match = Regex.Match(ReleaseVersion.Trim(), @"^v?(\d+\.\d+\.\d+)(?:-([0-9A-Za-z.-]+))?$");
                Assert.True(match.Success, $"Invalid release version '{ReleaseVersion}', expected 1.2.3 or 1.2.3-beta.1");
                version = match.Groups[1].Value;
                if (match.Groups[2].Success)
                    suffix = match.Groups[2].Value;
            }

            return string.IsNullOrWhiteSpace(suffix) ? version : $"{version}-{suffix}";
        }

        private string[] GetConfigurations()
        {
            if (Configurations?.Length > 0)
                return Configurations;

            var release = GetProjectList("Configurations")
                .Where(name => !name.Contains("Debug", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            var withYear = release.Where(name => RevitYear.IsMatch(name)).ToArray();

            var result = withYear.Length > 0 ? withYear : release;
            Assert.True(result.Length > 0, $"No configurations to build in {LibraryProject.Path}");
            return result;
        }

        private string GetProjectProperty(string name, string configuration = null) =>
            GetPropertyLines(name, configuration).LastOrDefault() ?? string.Empty;

        // The list may take several lines in the .csproj
        private string[] GetProjectList(string name, string configuration = null) =>
            GetPropertyLines(name, configuration)
                .SelectMany(line => line.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

        private string[] GetPropertyLines(string name, string configuration)
        {
            var output = configuration == null
                ? DotNet($"msbuild {LibraryProject.Path} -getProperty:{name}", logOutput: false, logInvocation: false)
                : DotNet($"msbuild {LibraryProject.Path} -getProperty:{name} -p:Configuration={configuration}", logOutput: false, logInvocation: false);

            return output
                .Where(line => line.Type == OutputType.Std)
                .Select(line => line.Text.Trim())
                .Where(text => text.Length > 0)
                .ToArray();
        }

        private string[] GetTargetFrameworks(string configuration)
        {
            var result = GetProjectList("TargetFramework", configuration);
            if (result.Length == 0)
                result = GetProjectList("TargetFrameworks", configuration);

            Assert.True(result.Length > 0, $"Cannot determine TargetFramework of {LibraryProject.Path} for {configuration}");
            return result;
        }

        public Target Clean => _ => _
            .Executes(() =>
            {
                CleanDirectory(LibraryProject.Directory / "bin");
                CleanDirectory(LibraryProject.Directory / "obj");

                static void CleanDirectory(AbsolutePath path)
                {
                    Log.Information("Cleaning directory: {Directory}", path);
                    path.CreateOrCleanDirectory();
                }
            });

        public Target Compile => _ => _
            .DependsOn(Clean)
            .Executes(() =>
            {
            string msbuildPath = null;

            foreach (var config in GetConfigurations())
            {
                Log.Information($"Building configuration: {config}");

                var version = GetVersion(config);

                // MSBuild of VS 2022 can't build net10
                if (GetTargetFrameworks(config).All(tfm => tfm.StartsWith("net4", StringComparison.OrdinalIgnoreCase)))
                {
                    msbuildPath ??= MSBuildPath;
                    MSBuildTasks.MSBuild(s => s
                        .SetProcessToolPath(msbuildPath)
                        .SetTargetPath(LibraryProject.Path)
                        .EnableRestore()
                        .SetTargets("Build")
                        .SetConfiguration(config)
                        .SetProperty("Version", version));
                }
                else
                {
                    DotNetBuild(s => s
                        .SetProjectFile(LibraryProject)
                        .SetConfiguration(config)
                            .SetVersion(version));
                    }
                }
            });

        public Target CopyDllsToRevitFolder => _ => _
            .DependsOn(Compile)
            .Executes(() =>
            {
                if (string.IsNullOrEmpty(FolderName))
                    FolderName = ProjectName;

                foreach (var config in GetConfigurations())
                {
                    Log.Information($"Copy dlls: {config}");

                    var revitVersion = GetRevitVersion(config);

                    var dllFolderPath = GetProjectProperty("TargetDir", config);
                    Assert.True(dllFolderPath.Length > 0, $"{LibraryProject.Name} has several target frameworks, can't choose which one to copy");
                    var revitFolder = $@"{Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)}\Autodesk\Revit\Addins\{revitVersion}\{FolderName}";

                    var files = Directory.Exists(dllFolderPath)
                        ? Directory.GetFiles(dllFolderPath, "*.*", SearchOption.AllDirectories)
                        : Array.Empty<string>();
                    Assert.True(files.Length > 0, $"No build output in {dllFolderPath}");

                    if (Directory.Exists(revitFolder))
                    {
                        AssertNotLocked(revitFolder, revitVersion);
                        Directory.Delete(revitFolder, true);
                    }

                    foreach (string file in files)
                    {
                        string relativePath = Path.GetRelativePath(dllFolderPath, file);
                        string destFile = Path.Combine(revitFolder, relativePath);

                        Directory.CreateDirectory(Path.GetDirectoryName(destFile));

                        File.Copy(file, destFile, true);
                    }
                }
            });

        private static void AssertNotLocked(string folder, string revitVersion)
        {
            foreach (var file in Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories))
            {
                try
                {
                    using var stream = File.Open(file, FileMode.Open, FileAccess.Write, FileShare.None);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    throw new Exception($"Can't replace {file}. Close Revit {revitVersion} and try again.", e);
                }
            }
        }

        public Target PushToNugetRepository => _ => _
            .Executes(() =>
            {
                var apiKey = ResolveNugetApiKey();

                var matchedNupkgs = Directory
                    .GetFiles(LibraryProject.Directory, "*.nupkg", SearchOption.AllDirectories)
                    .ToList();

                Assert.True(matchedNupkgs.Count > 0, $"No .nupkg files found in {LibraryProject.Directory}. Run Compile first.");

                foreach (var nupkg in matchedNupkgs)
                {
                    DotNetNuGetPush(s => s
                        .SetTargetPath(nupkg)
                        .SetSource(NugetSource)
                        .SetApiKey(apiKey)
                        .EnableSkipDuplicate());
                }
            });

        private string ResolveNugetApiKey()
        {
            if (!string.IsNullOrWhiteSpace(NugetApiKey))
                return NugetApiKey;

            if (!string.IsNullOrWhiteSpace(NugetUser) && TrustedPublishing.IsAvailable)
            {
                Log.Information("Using Trusted Publishing for {User}", NugetUser);
                return TrustedPublishing.GetApiKey(NugetUser);
            }

            throw new Exception(
                "NuGet API key is not set. Pass --nuget-api-key / set NUGET_API_KEY, " +
                "or use Trusted Publishing in GitHub Actions with --nuget-user / NUGET_USER and 'permissions: id-token: write'.");
        }

        private static void AssertInChangelog(string version)
        {
            var changelog = RootDirectory / "CHANGELOG.md";
            if (!File.Exists(changelog))
                return;

            var heading = File.ReadLines(changelog)
                .FirstOrDefault(line => Regex.IsMatch(line, $@"^##\s+\[?v?{Regex.Escape(version)}(\]|\s|$)"));
            Assert.True(heading != null, $"Add version {version} to CHANGELOG.md");
            Assert.True(!heading.Contains("Unreleased", StringComparison.OrdinalIgnoreCase), $"Set the release date of {version} in CHANGELOG.md");
        }

        public Target ReleasePackage => _ => _
            .Executes(() =>
            {
                var version = GetReleaseVersion();
                var tag = $"v{version}";

                if (!version.Contains('-'))
                {
                    var branch = GitTasks.Git("rev-parse --abbrev-ref HEAD").Single().Text;
                    Assert.True(branch == ReleaseBranch, $"Switch to {ReleaseBranch} to release {version}, current branch is {branch}");
                    AssertInChangelog(version);
                }

                Assert.True(GitTasks.GitHasCleanWorkingCopy(), "Commit your changes first");
                Assert.True(GitTasks.Git($"tag --list {tag}").Count == 0, $"Tag {tag} already exists");
                Assert.True(GitTasks.Git($"ls-remote --tags origin {tag}").Count == 0, $"Tag {tag} already exists on origin");

                GitTasks.Git("fetch origin");
                Assert.True(GitTasks.Git("rev-list --count @{u}..HEAD").Single().Text == "0", "Push your commits first");

                GitTasks.Git($"tag {tag}");
                GitTasks.Git($"push origin {tag}");
                Log.Information("Pushed {Tag}: GitHub Actions publishes the packages", tag);
            });
    }
}