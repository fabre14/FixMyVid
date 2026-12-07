namespace FixMyVid.Next;

public static class AppInfo
{
    public const string ProductName = "Fix My Vid";
    public const string Author = "Isaac";
    public static string Version => System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(AppInfo).Assembly)?.InformationalVersion.Split('+')[0] ?? "0.3.0";
}
