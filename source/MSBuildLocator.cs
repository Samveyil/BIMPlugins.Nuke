using Nuke.Common.Tooling;
using Nuke.Common.Tools.MSBuild;
using System;
using System.IO;
using System.Linq;

namespace BIMPlugins.Nuke
{
    // NUKE only looks for MSBuild of Visual Studio 2022 and older, so ask vswhere, which knows every version.
    internal static class MSBuildLocator
    {
        public static string Find()
        {
            var fromEnvironment = Environment.GetEnvironmentVariable("MSBUILD_EXE");
            if (!string.IsNullOrWhiteSpace(fromEnvironment))
                return fromEnvironment;

            return FindWithVsWhere() ?? MSBuildTasks.MSBuildPath;
        }

        private static string FindWithVsWhere()
        {
            var vswhere = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft Visual Studio", "Installer", "vswhere.exe");

            if (!File.Exists(vswhere))
                return null;

            var process = ProcessTasks.StartProcess(
                vswhere,
                @"-latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\amd64\MSBuild.exe -utf8 -nologo",
                logOutput: false,
                logInvocation: false);
            process.AssertZeroExitCode();

            return process.Output.Select(line => line.Text).FirstOrDefault(File.Exists);
        }
    }
}
