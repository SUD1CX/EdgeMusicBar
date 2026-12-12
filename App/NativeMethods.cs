using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace EdgeMusicBar;

internal static class NativeMethods
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_APPWINDOW = 0x00040000;

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    public static void HideFromAltTab(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        ex = (ex | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
        SetWindowLong(hwnd, GWL_EXSTYLE, ex);
    }

    public static void ApplyBackdrop(Window window, int themeMode)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        // themeMode: 0 = Dark, 1 = Glass 0% Haze (Clear), 2 = Glass 100% Haze (Acrylic Blur)
        var accent = new AccentPolicy();
        if (themeMode == 2)
        {
            accent.AccentState = 4; // ACCENT_ENABLE_ACRYLICBLURBEHIND
            accent.AccentFlags = 2;
            accent.GradientColor = 0x8C181412; // AABBGGRR dark frosted acrylic tint
        }
        else
        {
            accent.AccentState = 0; // ACCENT_DISABLED
            accent.AccentFlags = 0;
            accent.GradientColor = 0;
        }

        int size = Marshal.SizeOf(accent);
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = 19, // WCA_ACCENT_POLICY
                Data = ptr,
                SizeOfData = size
            };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public static void SetRoundedRegion(Window window, double leftDip, double topDip, double rightDip, double bottomDip, double radiusDip)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        var source = PresentationSource.FromVisual(window);
        double sx = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double sy = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        int l = (int)Math.Floor(leftDip * sx);
        int t = (int)Math.Floor(topDip * sy);
        int r = (int)Math.Ceiling(rightDip * sx);
        int b = (int)Math.Ceiling(bottomDip * sy);
        int ex = Math.Max(2, (int)Math.Round(radiusDip * 2 * sx));
        int ey = Math.Max(2, (int)Math.Round(radiusDip * 2 * sy));

        IntPtr rgn = CreateRoundRectRgn(l, t, r + 1, b + 1, ex, ey);
        if (rgn != IntPtr.Zero)
        {
            if (SetWindowRgn(hwnd, rgn, true) == 0)
                DeleteObject(rgn);
        }
    }
}