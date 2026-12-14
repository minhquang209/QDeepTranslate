using System.Reflection;

namespace QDeepTranslate.Models;

public static class AppInfo
{
    public const string AppName = "QDeepTranslate";

    // Thay ten tac gia / nhom phat trien tai day
    public const string Author = "ndnam7693 (MEP Engineering Tools)";

    // Sau khi tao Repo tren GitHub, dien dang "ten-tai-khoan/ten-repo" (vi du: "namnh/QDeepTranslate")
    public const string DefaultGitHubRepo = "ndnam7693/QDeepTranslate";

    public static string CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v == null) return "1.0.0";
            return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }
}
