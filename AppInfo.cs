using System.Reflection;

namespace KiroSSH
{
    public static class AppInfo
    {
        public const string ProductName = "KiroSSH";
        public const string VersionText = "1.0.0";

        public static string Version
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v == null) return VersionText;
                return $"{v.Major}.{v.Minor}.{v.Build}";
            }
        }

        public static string WindowTitle => $"{ProductName} {Version} - SSH/SFTP Client";
    }
}
