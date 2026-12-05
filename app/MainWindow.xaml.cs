using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ColorDialog = System.Windows.Forms.ColorDialog;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;

namespace OverlayConfig;

public partial class MainWindow : Window
{
    private readonly Countdowns liveTimers = new();
    private readonly Countdowns testTimers = new();
    private readonly DispatcherTimer refresh = new(DispatcherPriority.Render)
    {
        Interval = TimeSpan.FromMilliseconds(16)
    };

    private readonly DispatcherTimer modifierPoll = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private Settings settings;
    private Hotkeys? hotkeys;
    private HwndSource? hotkeySource;
    private OverlayWindow? overlay;
    private bool placing;
    private bool previewing;
    private Button? recordingButton;
    private string previousBinding = "";
    private Key modifierCandidate;
    private bool multipleModifiers;
    private string draftColor = "#FFFFFF";
    private bool updatingMonitors;

    public MainWindow()
    {
        InitializeComponent();
        settings = Settings.Load(out var notice);
        DisplayBinding(SharedKey, settings.SharedKey);
        DisplayBinding(EnduranceKey, settings.EnduranceKey);
        DisplayBinding(StrikeKey, settings.StrikeKey);
        PreviewNumberColor(settings.NumberColor);
        EnduranceSeconds.Text = settings.EnduranceSeconds.ToString(CultureInfo.InvariantCulture);
        StrikeSeconds.Text = settings.StrikeSeconds.ToString(CultureInfo.InvariantCulture);
        ArmToggle.IsChecked = settings.Armed;
        RefreshMonitors(settings.Monitor);
        DrawIdlePreview();

        refresh.Tick += (_, _) => UpdateTimers();
        modifierPoll.Tick += (_, _) => StartLiveTimers(hotkeys?.PollStandaloneModifiers() ?? 0);
        SourceInitialized += (_, _) =>
        {
            hotkeySource = (HwndSource)PresentationSource.FromVisual(this);
            hotkeys = new Hotkeys(hotkeySource.Handle);
            hotkeySource.AddHook(HandleMessage);
            string? error = ApplyHotkeys(settings);
            if (error is not null)
                ShowHotkeyError(error);
            else
                Status.Text = notice ?? (settings.Armed ? "Ready" : "Hotkeys paused");
        };
        PreviewKeyDown += CaptureKeyDown;
        PreviewKeyUp += CaptureKeyUp;
        PreviewGotKeyboardFocus += (_, e) =>
        {
            if (recordingButton is not null && e.NewFocus != recordingButton)
                FinishRecording(previousBinding);
        };
        Deactivated += (_, _) =>
        {
            if (recordingButton is not null)
                FinishRecording(previousBinding);
        };
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized && placing)
                FinishPosition(save: false);
        };
    }

    private static string BindingOf(Button button) => button.Tag as string ?? "";

    private static void DisplayBinding(Button button, string binding)
    {
        button.Tag = binding;
        button.Content = binding.Length == 0 ? "Set hotkey" : binding;
    }

    private void RecordShortcut(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        if (recordingButton == button)
            return;

        if (recordingButton is not null)
            FinishRecording(previousBinding);
        button.Focus();
        recordingButton = button;
        previousBinding = BindingOf(button);
        modifierCandidate = Key.None;
        multipleModifiers = false;
        modifierPoll.Stop();
        hotkeys?.Dispose();
        button.Content = "Press keys…";
        Status.Text = "Press a key or combination. Esc cancels. Backspace clears.";
    }

    private void CaptureKeyDown(object sender, KeyEventArgs e)
    {
        if (recordingButton is null)
            return;

        e.Handled = true;
        if (e.IsRepeat)
            return;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        ModifierKeys modifiers = Keyboard.Modifiers;
        if (modifiers == ModifierKeys.None && key == Key.Escape)
        {
            FinishRecording(previousBinding);
            return;
        }
        if (modifiers == ModifierKeys.None && key == Key.Back)
        {
            FinishRecording("");
            return;
        }

        if (Shortcut.IsModifierKey(key))
        {
            if (modifierCandidate != Key.None && modifierCandidate != key)
                multipleModifiers = true;
            modifierCandidate = key;
            return;
        }

        if (Shortcut.TryCreate(key, modifiers, out var shortcut))
            FinishRecording(shortcut.ToString());
        else
        {
            modifierCandidate = Key.None;
            multipleModifiers = modifiers != ModifierKeys.None;
            Status.Text = "That key is reserved or unavailable. Try another shortcut.";
        }
    }

    private void CaptureKeyUp(object sender, KeyEventArgs e)
    {
        if (recordingButton is null)
            return;

        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == modifierCandidate && !multipleModifiers &&
            Shortcut.TryCreate(key, ModifierKeys.None, out var shortcut))
            FinishRecording(shortcut.ToString());
        else if (Keyboard.Modifiers == ModifierKeys.None)
        {
            modifierCandidate = Key.None;
            multipleModifiers = false;
        }
    }

    private void FinishRecording(string binding)
    {
        if (recordingButton is null)
            return;

        DisplayBinding(recordingButton, binding);
        recordingButton = null;
        string? error = ApplyHotkeys(settings);
        if (error is not null)
            ShowHotkeyError(error);
        else
            Status.Text = binding == previousBinding ? "Ready" : "Save settings to apply the hotkey.";
    }

    private void PickNumberColor(object sender, RoutedEventArgs e)
    {
        using var dialog = new ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.ColorTranslator.FromHtml(draftColor)
        };
        if (dialog.ShowDialog(new DialogOwner(new WindowInteropHelper(this).Handle)) !=
            System.Windows.Forms.DialogResult.OK)
            return;

        var color = dialog.Color;
        PreviewNumberColor($"#{color.R:X2}{color.G:X2}{color.B:X2}");
        Status.Text = "Save settings to apply the number color.";
    }

    private void PreviewNumberColor(string hex)
    {
        draftColor = hex;
        Brush brush = MakeNumberBrush(hex);
        NumberSwatch.Background = brush;
        NumberColorLabel.Text = hex;
        PreviewEndurance.SetNumberColor(brush);
        PreviewStrike.SetNumberColor(brush);
    }

    private static Brush MakeNumberBrush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private OverlayWindow GetOverlay()
    {
        if (overlay is null)
        {
            overlay = new OverlayWindow();
            overlay.SetNumberColor(MakeNumberBrush(settings.NumberColor));
        }
        return overlay;
    }

    private void ShowHotkeyError(string error)
    {
        settings = settings with { Armed = false };
        ArmToggle.IsChecked = false;
        Status.Text = error;
    }

    private nint HandleMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != NativeWindow.HotkeyMessage)
            return 0;

        TimerTargets targets = hotkeys?.TargetFor((int)wParam) ?? 0;
        if (targets == 0)
            return 0;

        handled = true;
        StartLiveTimers(targets);
        return 0;
    }

    private void StartLiveTimers(TimerTargets targets)
    {
        if (targets == 0 || placing)
            return;

        liveTimers.Start(targets, settings.EnduranceSeconds, settings.StrikeSeconds, Stopwatch.GetTimestamp());
        UpdateTimers();
    }

    private void TestTimers(object sender, RoutedEventArgs e)
    {
        if (!TryReadDurations(out int endurance, out int strike))
            return;

        previewing = true;
        testTimers.Start(TimerTargets.Both, endurance, strike, Stopwatch.GetTimestamp());
        UpdateTimers();
    }

    private void UpdateTimers()
    {
        long now = Stopwatch.GetTimestamp();
        var live = liveTimers.Sample(now);
        bool liveActive = live.Endurance.IsActive || live.Strike.IsActive;
        if (liveActive && !placing)
        {
            var window = GetOverlay();
            window.Draw(live.Endurance, live.Strike, preview: false);
            if (!window.IsVisible)
                window.ShowOn(FindScreen(settings.Monitor), settings.X, settings.Y, placement: false);
        }
        else if (!placing)
        {
            overlay?.Hide();
        }

        if (previewing)
        {
            var preview = testTimers.Sample(now);
            previewing = preview.Endurance.IsActive || preview.Strike.IsActive;
            PreviewEndurance.SetFrame(preview.Endurance, keepVisible: true);
            PreviewStrike.SetFrame(preview.Strike, keepVisible: true);
        }

        refresh.IsEnabled = liveActive || previewing;
    }

    private void SaveSettings(object sender, RoutedEventArgs e)
    {
        if (!TryReadDurations(out int endurance, out int strike))
            return;

        var updated = settings with
        {
            SharedKey = BindingOf(SharedKey),
            EnduranceKey = BindingOf(EnduranceKey),
            StrikeKey = BindingOf(StrikeKey),
            NumberColor = draftColor,
            EnduranceSeconds = endurance,
            StrikeSeconds = strike,
            Monitor = (Monitors.SelectedItem as MonitorItem)?.Screen.DeviceName ?? settings.Monitor
        };

        if (!TryBuildBindings(updated, out _, out string? error))
        {
            Status.Text = error;
            return;
        }

        if (TrySave(updated))
        {
            if (!previewing)
                DrawIdlePreview();
            if (!placing && overlay is { IsVisible: true })
                overlay.ShowOn(FindScreen(settings.Monitor), settings.X, settings.Y, placement: false);
        }
    }

    private bool TryReadDurations(out int endurance, out int strike)
    {
        bool validEndurance = int.TryParse(EnduranceSeconds.Text, out endurance) && endurance is >= 1 and <= 600;
        bool validStrike = int.TryParse(StrikeSeconds.Text, out strike) && strike is >= 1 and <= 600;
        if (validEndurance && validStrike)
            return true;

        Status.Text = "Enter a duration from 1 to 600 seconds for each timer.";
        return false;
    }

    private void ToggleArmed(object sender, RoutedEventArgs e)
    {
        bool armed = ArmToggle.IsChecked == true;
        if (!TrySave(settings with { Armed = armed }))
        {
            ArmToggle.IsChecked = settings.Armed;
            return;
        }

        if (!armed)
        {
            liveTimers.Reset();
            UpdateTimers();
        }

        Status.Text = armed ? "Hotkeys armed" : "Hotkeys paused";
    }

    private void TogglePosition(object sender, RoutedEventArgs e)
    {
        if (placing)
        {
            FinishPosition(save: true);
            return;
        }

        placing = true;
        liveTimers.Reset();
        GetOverlay();
        DrawPlacement();
        PositionButton.Content = "_Done positioning";
        SaveButton.IsEnabled = false;
        Status.Text = "Drag the preview, then choose Done positioning.";
    }

    private void FinishPosition(bool save)
    {
        if (overlay is null)
            return;

        placing = false;
        PositionButton.Content = "_Position overlay";
        SaveButton.IsEnabled = true;
        if (save)
        {
            var (screen, x, y) = overlay.GetPlacement();
            TrySave(settings with { Monitor = screen.DeviceName, X = x, Y = y });
        }
        else
        {
            Status.Text = "Positioning canceled.";
        }

        RefreshMonitors(settings.Monitor);
        overlay.Hide();
    }

    private void DrawPlacement()
    {
        if (overlay is null)
            return;

        var screen = (Monitors.SelectedItem as MonitorItem)?.Screen ?? FindScreen(settings.Monitor);
        int endurance = int.TryParse(EnduranceSeconds.Text, out int first) && first is >= 1 and <= 600
            ? first : settings.EnduranceSeconds;
        int strike = int.TryParse(StrikeSeconds.Text, out int second) && second is >= 1 and <= 600
            ? second : settings.StrikeSeconds;
        overlay.Draw(new TimerFrame(0, endurance), new TimerFrame(0, strike), preview: true);
        overlay.ShowOn(screen, settings.X, settings.Y, placement: true);
    }

    private void MonitorChanged(object sender, SelectionChangedEventArgs e)
    {
        if (placing && !updatingMonitors)
            DrawPlacement();
    }

    private void MonitorListOpened(object sender, EventArgs e) =>
        RefreshMonitors((Monitors.SelectedItem as MonitorItem)?.Screen.DeviceName ?? settings.Monitor);

    private void RefreshMonitors(string deviceName)
    {
        var items = Screen.AllScreens.Select((screen, index) =>
            new MonitorItem(screen, $"Display {index + 1} ({screen.Bounds.Width} × {screen.Bounds.Height})" +
                (screen.Primary ? " · Primary" : ""))).ToList();
        updatingMonitors = true;
        Monitors.ItemsSource = items;
        Monitors.SelectedItem = items.FirstOrDefault(item => item.Screen.DeviceName == deviceName) ??
            items.FirstOrDefault(item => item.Screen.Primary) ?? items.FirstOrDefault();
        updatingMonitors = false;
    }

    private static Screen FindScreen(string deviceName) =>
        Screen.AllScreens.FirstOrDefault(screen => screen.DeviceName == deviceName) ??
        Screen.PrimaryScreen ?? Screen.AllScreens[0];

    private void DrawIdlePreview()
    {
        PreviewEndurance.SetFrame(new TimerFrame(0, settings.EnduranceSeconds));
        PreviewStrike.SetFrame(new TimerFrame(0, settings.StrikeSeconds));
    }

    private bool TrySave(Settings updated)
    {
        string? error = ApplyHotkeys(updated);
        if (error is not null)
        {
            Status.Text = error;
            return false;
        }

        try
        {
            updated.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            string? rollbackError = ApplyHotkeys(settings);
            Status.Text = rollbackError is null ? "Windows could not save your settings." : rollbackError;
            return false;
        }

        if (settings.NumberColor != updated.NumberColor)
            overlay?.SetNumberColor(MakeNumberBrush(updated.NumberColor));
        settings = updated;
        Status.Text = "Settings saved";
        return true;
    }

    private string? ApplyHotkeys(Settings updated)
    {
        if (hotkeys is null || recordingButton is not null)
            return null;
        if (!TryBuildBindings(updated, out var bindings, out var error))
            return error;

        if (!updated.Armed)
            bindings.Clear();

        hotkeys.TryApply(bindings, out error);
        modifierPoll.IsEnabled = hotkeys.HasStandaloneModifiers;
        return error;
    }

    private static bool TryBuildBindings(Settings updated, out Dictionary<Shortcut, TimerTargets> bindings,
        out string? error)
    {
        bindings = new Dictionary<Shortcut, TimerTargets>();
        foreach (var (text, target) in new[]
        {
            (updated.SharedKey, TimerTargets.Both),
            (updated.EnduranceKey, TimerTargets.Endurance),
            (updated.StrikeKey, TimerTargets.Strike)
        })
        {
            if (text.Length == 0)
                continue;

            if (!Shortcut.TryParse(text, out var key))
            {
                error = $"Invalid hotkey “{text}”. Record a new shortcut.";
                return false;
            }

            bindings[key] = bindings.GetValueOrDefault(key) | target;
        }

        error = bindings.Count == 0 ? "Enter at least one hotkey." : null;
        return error is null;
    }

    protected override void OnClosed(EventArgs e)
    {
        refresh.Stop();
        modifierPoll.Stop();
        hotkeys?.Dispose();
        hotkeySource?.RemoveHook(HandleMessage);
        overlay?.Close();
        base.OnClosed(e);
    }

    private sealed record MonitorItem(Screen Screen, string Label);

    private sealed record DialogOwner(nint Handle) : System.Windows.Forms.IWin32Window;
}
