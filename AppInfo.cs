namespace FixMyVid.Next;

public static class AppInfo
{
    public const string ProductName = "Fix My Vid";
    public const string Author = "Isaac";
    public static string Version => typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "2.0.0";
}
