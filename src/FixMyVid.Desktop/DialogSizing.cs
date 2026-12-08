using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace FixMyVid.Next;

internal static class DialogSizing
{
    internal static void Constrain(Window window)
    {
        var anchor = window.Owner ?? window;
        var dpi = VisualTreeHelper.GetDpi(anchor);
        var monitor = MonitorFromWindow(new WindowInteropHelper(anchor).Handle, 2);
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        var workArea = SystemParameters.WorkArea;
        if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
            workArea = new Rect(0, 0, (info.Work.Right - info.Work.Left) / dpi.DpiScaleX,
                (info.Work.Bottom - info.Work.Top) / dpi.DpiScaleY);

        window.MaxWidth = Math.Max(1, workArea.Width - 32);
        window.MaxHeight = Math.Max(1, workArea.Height - 32);
        window.MinWidth = Math.Min(window.MinWidth, window.MaxWidth);
        window.MinHeight = Math.Min(window.MinHeight, window.MaxHeight);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public MonitorRect Monitor, Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint fallback);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}
