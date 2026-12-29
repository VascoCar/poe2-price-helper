using System.Runtime.InteropServices;
using System.Text;
using OpenCvSharp;

namespace PriceHelper.App;

/// <summary>
/// The only Windows calls the app makes about the game: which window is in front, where it is,
/// and one copy of that part of the screen. Nothing is sent to the game or read from its process.
/// </summary>
internal static partial class Windows
{
    private const string GameTitle = "Path of Exile 2";

    /// <summary>Where the game's picture lies on the screen, or null when the game is not in front.</summary>
    public static Rect? GameInFront()
    {
        nint window = GetForegroundWindow();
        var title = new StringBuilder(64);
        _ = GetWindowTextW(window, title, title.Capacity);
        if (title.ToString() != GameTitle || !GetClientRect(window, out var size))
            return null;
        var corner = new Corner();
        if (!ClientToScreen(window, ref corner) || size.Right <= 0 || size.Bottom <= 0)
            return null;
        return new Rect(corner.X, corner.Y, size.Right, size.Bottom);
    }

    /// <summary>
    /// Asks Windows to run this app, and only this app, at full speed. Beside a game it is a background
    /// program, which Windows 11 slows down to save power. It works for part of a second per key press.
    /// </summary>
    public static void RunAtFullSpeed()
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        self.PriorityClass = System.Diagnostics.ProcessPriorityClass.AboveNormal;
        var throttling = new PowerThrottling { Version = 1, Control = 1, State = 0 }; // execution speed: never throttled
        _ = SetProcessInformation(self.Handle, 4, ref throttling, 12);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottling { public uint Version, Control, State; }

    [DllImport("kernel32.dll")] private static extern bool SetProcessInformation(nint process, int what, ref PowerThrottling value, uint size);

    /// <summary>Where the mouse is, in screen pixels.</summary>
    public static Point Mouse() => GetCursorPos(out var at) ? new Point(at.X, at.Y) : new Point();

    /// <summary>One picture of that part of the screen.</summary>
    public static Mat Capture(Rect area)
    {
        nint screen = GetDC(0), memory = 0, bitmap = 0;
        try
        {
            memory = CreateCompatibleDC(screen);
            bitmap = CreateCompatibleBitmap(screen, area.Width, area.Height);
            nint before = SelectObject(memory, bitmap);
            bool copied = BitBlt(memory, 0, 0, area.Width, area.Height, screen, area.X, area.Y, 0x00CC0020);
            _ = SelectObject(memory, before);
            var header = new BitmapHeader { Size = 40, Width = area.Width, Height = -area.Height, Planes = 1, Bits = 32 };
            using var bgra = new Mat(area.Height, area.Width, MatType.CV_8UC4);
            if (!copied || GetDIBits(memory, bitmap, 0, (uint)area.Height, bgra.Data, ref header, 0) == 0)
                throw new InvalidOperationException("Windows did not give a picture of the screen.");
            var bgr = new Mat();
            Cv2.CvtColor(bgra, bgr, ColorConversionCodes.BGRA2BGR);
            return bgr;
        }
        finally
        {
            if (bitmap != 0)
                _ = DeleteObject(bitmap);
            if (memory != 0)
                _ = DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Corner { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, Bits;
        public uint Compression, ImageSize;
        public int PixelsX, PixelsY;
        public uint Used, Important;
        public uint Colour; // room for one table entry, which GetDIBits may write
    }

    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(nint window);
    [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Corner point);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint window, StringBuilder text, int length);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint window, out Edges size);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint window, ref Corner point);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint to, int x, int y, int width, int height, nint from, int fromX, int fromY, uint how);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, nint pixels, ref BitmapHeader header, uint usage);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);

    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32.dll")] public static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] public static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
}
