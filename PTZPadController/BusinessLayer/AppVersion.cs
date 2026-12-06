using System.Reflection;

namespace PTZPadController.BusinessLayer
{
    /// <summary>
    /// Version of the application, computed from git at the build (target SetVersionFromGit of the project):
    /// last tag vMAJOR.MINOR + number of commits since that tag, then the commit.
    /// </summary>
    public static class AppVersion
    {
        /// <summary>Version number, for example "2.2.18".</summary>
        public static string Number => Split(Informational).number;

        /// <summary>Commit of the build, for example "970972a", with "-dirty" when built with uncommitted changes.</summary>
        public static string Commit => Split(Informational).commit;

        /// <summary>Full version, for example "2.2.18+970972a".</summary>
        public static string Informational =>
            typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

        /// <summary>Splits "2.2.18+970972a" into its number and its commit.</summary>
        public static (string number, string commit) Split(string informational)
        {
            int plus = informational.IndexOf('+');
            return plus < 0 ? (informational, "") : (informational.Substring(0, plus), informational.Substring(plus + 1));
        }
    }
}
