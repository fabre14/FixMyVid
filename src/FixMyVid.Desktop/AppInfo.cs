namespace FixMyVid.Next;

public static class AppInfo
{
    public const string ProductName = "Fix My Vid";
    public const string Author = "Isaac Fàbregas";
    public static string Version => System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(AppInfo).Assembly)?.InformationalVersion.Split('+')[0] ?? typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "development";
}
