using System.Reflection;

namespace UCMIROR;

/// <summary>
/// Central app metadata (version from the assembly, repo/copyright for the About page).
///
/// The upstream project this is based on stays credited here, on the About page and in LICENSE,
/// because its MIT terms require the original notice to travel with the code. The update check
/// reads THIS project's releases: the upstream's version numbers belong to a different program.
/// </summary>
internal static class AppInfo
{
    public const string Name = "UCMIROR";
    public const string FullName = "Universal Capture Mirror";
    public const string Copyright = "© 2026 Redrix — MIT License";

    /// <summary>This project's repository: the About page link and the update check.</summary>
    public const string RepoUrl = "https://github.com/RedrixTTV/redrix-mirror";

    /// <summary>Upstream project this is derived from, credited on the About page.</summary>
    public const string UpstreamName = "RitschyMirror";
    public const string UpstreamAuthor = "RitschyRigz";
    public const string UpstreamUrl = "https://github.com/RitschyRigz/ritschy-mirror";

    /// <summary>Clean version "1.5.0" (major.minor.build) from the assembly.</summary>
    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "1.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }
}
