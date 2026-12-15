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

        // Take the major version from the configuration name (R2024 => 2024.x.y).
        // Override with false to use MajorVersion as is, e.g. for 0.0.9.
        protected virtual bool UseRevitVersionAsMajor => MajorVersion == 0;

        [Parameter("Pre-release suffix, e.g. beta.1 => 1.2.0-beta.1")]
        protected virtual string VersionSuffix { get; } = string.Empty;

        [Parameter("NuGet source URL")]
        protected virtual string NugetSource { get; } = @"https://api.nuget.org/v3/index.json";
        [Parameter("NuGet API key (--nuget-api-key or env NUGET_API_KEY)"), Secret]
        readonly string NugetApiKey = null;

        [Parameter("nuget.org user for Trusted Publishing from GitHub Actions (--nuget-user or env NUGET_USER)")]
        protected virtual string NugetUser { get; } = string.Empty;

        [Solution] protected abstract Solution Solution { get; }

        [Parameter("Name of the project to build")]
        protected abstract string ProjectName { get; }
   
        [Parameter("Name of the Revit add-in folder to copy into")]
        protected virtual string FolderName { get; set; } = string.Empty;

        [Parameter("Configurations to build (comma-separated)")]
        protected virtual string[] Configurations { get; } = new[] { "R2019", "R2020", "R2021", "R2022", "R2023", "R2024", "R2025" };

        // Evaluated only when a .NET Framework project is built.
        protected virtual string MSBuildPath => MSBuildLocator.Find();

        private Project LibraryProject => Solution.AllProjects.FirstOrDefault(project => project.Name.Contains(ProjectName));

        private string GetVersion(string configuration)
        {
            string major;
            if (UseRevitVersionAsMajor)
            {
                var match = Regex.Match(configuration, @"\d+");
                major = match.Success ? match.Value : "0";
            }
            else
            {
                major = MajorVersion.ToString();
            }

            var version = $"{major}.{MinorVersion}.{MaintenanceVersion}";
            return string.IsNullOrWhiteSpace(VersionSuffix) ? version : $"{version}-{VersionSuffix}";
        }

        // TargetFramework can depend on the configuration (R2024 => net48, R2025 => net8.0-windows), so let MSBuild evaluate it.
        private string GetTargetFramework(string configuration)
        {
            var tfm = GetProperty("TargetFramework");
            if (string.IsNullOrWhiteSpace(tfm))
                tfm = GetProperty("TargetFrameworks").Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

            Assert.True(!string.IsNullOrWhiteSpace(tfm), $"Cannot determine TargetFramework of {LibraryProject.Path} for {configuration}");
            return tfm.Trim();

            string GetProperty(string name) =>
                DotNet($"msbuild {LibraryProject.Path} -getProperty:{name} -p:Configuration={configuration}", logOutput: false, logInvocation: false)
                    .Select(line => line.Text)
                    .LastOrDefault(text => !string.IsNullOrWhiteSpace(text)) ?? string.Empty;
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

            foreach (var config in Configurations)
            {
                Log.Information($"Building configuration: {config}");

                var version = GetVersion(config);
                var tfm = GetTargetFramework(config);

                DotNetRestore(s => s
                    .SetProjectFile(LibraryProject)
                    .SetProperty("Configuration", config));

                if (tfm.StartsWith("net4")) // .NET Framework
                {
                    msbuildPath ??= MSBuildPath;
                    MSBuildTasks.MSBuild(s => s
                        .SetProcessToolPath(msbuildPath)
                        .SetTargetPath(LibraryProject.Path)
                        .SetTargets("Build")
                        .SetConfiguration(config)
                        .SetProperty("Version", version));
                }
                else // .NET Core / .NET 5+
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

                foreach (var config in Configurations)
                {
                    Log.Information($"Copy dlls: {config}");

                    var revitVersion = config.ToString().Substring(1);

                    var dllFolderPath = LibraryProject.Directory / "bin" / "Release" / revitVersion;
                    var revitFolder = $@"{Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)}\Autodesk\Revit\Addins\{revitVersion}\{FolderName}";

                    if (Directory.Exists(revitFolder))
                    {
                        Directory.Delete(revitFolder, true);
                        Directory.CreateDirectory(revitFolder);
                    }

                    foreach (string file in Directory.GetFiles(dllFolderPath, "*.*", SearchOption.AllDirectories))
                    {
                        string relativePath = Path.GetRelativePath(dllFolderPath, file);
                        string destFile = Path.Combine(revitFolder, relativePath);

                        Directory.CreateDirectory(Path.GetDirectoryName(destFile));

                        File.Copy(file, destFile, true);
                    }
                }
            });

        public Target PushToNugetRepositiry => _ => _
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

        // An explicit API key wins; otherwise use Trusted Publishing when running in GitHub Actions.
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

        /// <summary>Creates the tag v{Major}.{Minor}.{Maintenance} and pushes it; the tag starts the Publish workflow.</summary>
        public Target ReleasePackage => _ => _
            .Executes(() =>
            {
                var tag = $"v{GetReleaseVersion()}";

                // Safety checks before a release
                Assert.True(GitTasks.GitHasCleanWorkingCopy(), "Commit your changes first");
                Assert.True(GitTasks.Git($"tag --list {tag}").Count == 0, $"Tag {tag} already exists");
                Assert.True(GitTasks.Git($"ls-remote --tags origin {tag}").Count == 0, $"Tag {tag} already exists on origin");

                GitTasks.Git("fetch origin");
                Assert.True(GitTasks.Git("rev-list --count @{u}..HEAD").Single().Text == "0", "Push your commits first");

                GitTasks.Git($"tag {tag}");
                GitTasks.Git($"push origin {tag}");
                Log.Information("Pushed {Tag}: GitHub Actions publishes the packages", tag);
            });

        private string GetReleaseVersion()
        {
            var version = $"{MajorVersion}.{MinorVersion}.{MaintenanceVersion}";
            return string.IsNullOrWhiteSpace(VersionSuffix) ? version : $"{version}-{VersionSuffix}";
        }
    }
}