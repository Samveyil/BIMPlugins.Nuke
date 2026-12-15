using BIMPlugins.Nuke;
using Nuke.Common;
using Nuke.Common.ProjectModel;

class Build : BIMPluginsBuild
{
    protected override int MajorVersion => 0;
    protected override int MinorVersion => 0;
    protected override int MaintenanceVersion => 1;

    [Solution("Sample.sln")]
    protected override Solution Solution { get; }

    protected override string ProjectName => "Sample";

    public static int Main() => Execute<Build>(x => x.Compile);
}
