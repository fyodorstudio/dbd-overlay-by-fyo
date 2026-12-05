using System;
using Rectangle = System.Drawing.Rectangle;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Screen = System.Windows.Forms.Screen;

namespace OverlayConfig;

public partial class OverlayWindow : Window
{
    private nint handle;
    private bool placing;
    private Screen? positionedOn;
    private double lastX;
    private double lastY;
    private Rectangle lastArea;

    public OverlayWindow()
    {
        InitializeComponent();
    }

    public void ShowOn(Screen screen, double x, double y, bool placement)
    {
        bool alreadyPositioned = IsVisible && screen.DeviceName == positionedOn?.DeviceName &&
            x == lastX && y == lastY && lastArea == screen.WorkingArea;
        handle = new WindowInteropHelper(this).EnsureHandle();
        placing = placement;
        NativeWindow.SetPlacementMode(handle, placement);
        Surface.Background = placement ? new SolidColorBrush(Color.FromArgb(230, 31, 28, 44)) : null;
        Surface.BorderBrush = placement ? Brushes.MediumPurple : null;
        Cursor = placement ? Cursors.SizeAll : Cursors.Arrow;

        if (!alreadyPositioned)
            MoveToScreen(screen, x, y);
        if (!IsVisible)
        {
            Show();
            MoveToScreen(screen, x, y);
        }

        positionedOn = screen;
        lastX = x;
        lastY = y;
        lastArea = screen.WorkingArea;
    }

    public (Screen Screen, double X, double Y) GetPlacement()
    {
        NativeWindow.GetWindowRect(handle, out var bounds);
        var screen = Screen.FromHandle(handle);
        var area = screen.WorkingArea;
        int xTravel = Math.Max(1, area.Width - bounds.Width);
        int yTravel = Math.Max(1, area.Height - bounds.Height);
        return (screen, Math.Clamp((double)(bounds.Left - area.Left) / xTravel, 0, 1),
            Math.Clamp((double)(bounds.Top - area.Top) / yTravel, 0, 1));
    }

    internal void SetNumberColor(Brush brush)
    {
        Endurance.SetNumberColor(brush);
        Strike.SetNumberColor(brush);
    }

    internal void Draw(TimerFrame endurance, TimerFrame strike, bool preview)
    {
        Endurance.SetFrame(endurance, preview);
        Strike.SetFrame(strike, preview);
    }

    private void MoveToScreen(Screen screen, double x, double y)
    {
        var area = screen.WorkingArea;
        if (Screen.FromHandle(handle).DeviceName != screen.DeviceName)
            NativeWindow.Move(handle, area.Left, area.Top);

        NativeWindow.GetWindowRect(handle, out var bounds);
        int left = area.Left + (int)Math.Round(Math.Max(0, area.Width - bounds.Width) * x);
        int top = area.Top + (int)Math.Round(Math.Max(0, area.Height - bounds.Height) * y);
        NativeWindow.Move(handle, left, top);
    }

    private void SurfaceMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (placing && e.ChangedButton == MouseButton.Left)
            DragMove();
    }
}
