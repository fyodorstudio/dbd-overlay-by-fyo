using System;
using System.Runtime.InteropServices;

namespace OverlayConfig;

internal static partial class NativeWindow
{
    public const int HotkeyMessage = 0x0312;
    public const uint NoRepeat = 0x4000;

    private const int ExtendedStyle = -20;
    private const int Transparent = 0x20;
    private const int NoActivate = 0x08000000;
    private const int NoSize = 0x0001;
    private const int NoZOrder = 0x0004;
    private const int NoActivation = 0x0010;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(nint hwnd, int id);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(nint hwnd, int index, int value);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y,
        int width, int height, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(nint hwnd, out WindowRect rect);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(uint key);

    public static bool IsKeyDown(uint key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    public static void SetPlacementMode(nint hwnd, bool placing)
    {
        int style = GetWindowLong(hwnd, ExtendedStyle);
        int interactionFlags = Transparent | NoActivate;
        SetWindowLong(hwnd, ExtendedStyle, placing ? style & ~interactionFlags : style | interactionFlags);
    }

    public static void Move(nint hwnd, int x, int y) =>
        SetWindowPos(hwnd, 0, x, y, 0, 0, NoSize | NoZOrder | NoActivation);

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }
}
