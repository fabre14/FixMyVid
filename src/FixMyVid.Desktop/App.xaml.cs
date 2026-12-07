using System.Runtime.InteropServices;
using System.Windows;

namespace FixMyVid.Next;

public partial class App : Application
{
    // Keep this value in sync with MyAppUserModelId in FixMyVid.iss.
    private const string AppUserModelId = "Fabre14.FixMyVid.Desktop";

    protected override void OnStartup(StartupEventArgs e)
    {
        _ = SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
        base.OnStartup(e);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
}
