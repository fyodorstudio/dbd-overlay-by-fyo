using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace OverlayConfig;

internal sealed class Hotkeys(nint hwnd) : IDisposable
{
    private readonly Dictionary<Shortcut, Registration> active = new();
    private readonly HashSet<int> idsInUse = new();
    private readonly Dictionary<Shortcut, TimerTargets> standalone = new();
    private uint modifiersDown;
    private uint modifiersUsed;

    public bool HasStandaloneModifiers => standalone.Count > 0;

    public bool TryApply(Dictionary<Shortcut, TimerTargets> bindings, out string? error)
    {
        var pending = new Dictionary<Shortcut, Registration>();
        foreach (var (key, targets) in bindings)
        {
            if (key.IsStandaloneModifier)
                continue;

            if (active.TryGetValue(key, out var existing))
            {
                pending.Add(key, existing with { Targets = targets });
                continue;
            }

            int id = Enumerable.Range(1, 6).First(candidate => !idsInUse.Contains(candidate));
            if (!NativeWindow.RegisterHotKey(hwnd, id, key.Modifiers | NativeWindow.NoRepeat, key.KeyCode))
            {
                foreach (var (newKey, registration) in pending)
                    if (!active.ContainsKey(newKey))
                        Release(registration.Id);

                error = $"Windows could not register {key}. Try a different shortcut.";
                return false;
            }

            idsInUse.Add(id);
            pending.Add(key, new Registration(id, targets));
        }

        foreach (var (oldKey, registration) in active)
            if (!pending.ContainsKey(oldKey))
                Release(registration.Id);

        active.Clear();
        foreach (var (key, registration) in pending)
            active.Add(key, registration);

        standalone.Clear();
        foreach (var (key, targets) in bindings)
            if (key.IsStandaloneModifier)
                standalone.Add(key, targets);

        modifiersUsed = modifiersDown = ReadModifiers();
        error = null;
        return true;
    }

    public TimerTargets TargetFor(int id)
    {
        foreach (var (key, registration) in active)
        {
            if (registration.Id == id)
            {
                modifiersUsed |= key.Modifiers;
                return registration.Targets;
            }
        }

        return 0;
    }

    public TimerTargets PollStandaloneModifiers()
    {
        uint current = ReadModifiers();
        uint released = modifiersDown & ~current & ~modifiersUsed;
        modifiersDown = current;
        modifiersUsed &= current;

        TimerTargets targets = 0;
        foreach (var (key, target) in standalone)
            if ((released & key.ModifierFlag) != 0)
                targets |= target;

        return targets;
    }

    private uint ReadModifiers()
    {
        uint down = 0;
        foreach (var key in standalone.Keys)
            if (NativeWindow.IsKeyDown(key.KeyCode))
                down |= key.ModifierFlag;

        return down;
    }

    public void Dispose()
    {
        foreach (var registration in active.Values)
            Release(registration.Id);
        active.Clear();
        standalone.Clear();
        modifiersDown = modifiersUsed = 0;
    }

    private void Release(int id)
    {
        NativeWindow.UnregisterHotKey(hwnd, id);
        idsInUse.Remove(id);
    }

    private readonly record struct Registration(int Id, TimerTargets Targets);
}

internal readonly record struct Shortcut(uint Modifiers, uint KeyCode)
{
    public uint ModifierFlag => KeyCode switch
    {
        0x12 => 1, // VK_MENU (Alt)
        0x11 => 2, // VK_CONTROL
        0x10 => 4, // VK_SHIFT
        _ => 0
    };

    public bool IsStandaloneModifier => ModifierFlag != 0;

    public static bool IsModifierKey(Key key) =>
        key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt;

    public static bool TryCreate(Key key, ModifierKeys modifiers, out Shortcut shortcut)
    {
        shortcut = default;
        if ((modifiers & ModifierKeys.Windows) != 0 || key is Key.F12 or Key.LWin or Key.RWin)
            return false;

        uint keyCode = key switch
        {
            Key.LeftAlt or Key.RightAlt => 0x12,
            Key.LeftCtrl or Key.RightCtrl => 0x11,
            Key.LeftShift or Key.RightShift => 0x10,
            _ => (uint)KeyInterop.VirtualKeyFromKey(key)
        };
        if (keyCode == 0)
            return false;

        var candidate = new Shortcut((uint)modifiers, keyCode);
        if (candidate.IsStandaloneModifier && modifiers != ModifierKeys.None)
            return false;

        shortcut = candidate;
        return true;
    }

    public static bool TryParse(string text, out Shortcut shortcut)
    {
        shortcut = default;
        string[] parts = text.Split('+', StringSplitOptions.TrimEntries);
        ModifierKeys modifiers = ModifierKeys.None;
        foreach (string part in parts[..^1])
        {
            ModifierKeys flag = part.ToUpperInvariant() switch
            {
                "ALT" => ModifierKeys.Alt,
                "CTRL" => ModifierKeys.Control,
                "SHIFT" => ModifierKeys.Shift,
                _ => ModifierKeys.None
            };
            if (flag == ModifierKeys.None || (modifiers & flag) != 0)
                return false;
            modifiers |= flag;
        }

        string name = parts[^1];
        if (name.Length == 1 && name[0] is >= '0' and <= '9')
            name = "D" + name;
        else if (name.Length > 1 && (name[0] is 'F' or 'f') &&
            int.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            name = "F" + number.ToString(CultureInfo.InvariantCulture);

        name = name.ToUpperInvariant() switch
        {
            "ALT" => nameof(Key.LeftAlt),
            "CTRL" => nameof(Key.LeftCtrl),
            "SHIFT" => nameof(Key.LeftShift),
            "ENTER" => nameof(Key.Return),
            "BACKSPACE" => nameof(Key.Back),
            "PAGEUP" => nameof(Key.Prior),
            "PAGEDOWN" => nameof(Key.Next),
            _ => name
        };

        return name.Length > 0 && char.IsAsciiLetter(name[0]) &&
            Enum.TryParse(name, ignoreCase: true, out Key key) && Enum.IsDefined(key) &&
            TryCreate(key, modifiers, out shortcut);
    }

    public override string ToString()
    {
        string keyName = KeyCode switch
        {
            >= 0x30 and <= 0x39 => ((char)KeyCode).ToString(),
            0x12 => "Alt",
            0x11 => "Ctrl",
            0x10 => "Shift",
            0x0D => "Enter",
            0x08 => "Backspace",
            0x21 => "PageUp",
            0x22 => "PageDown",
            _ => KeyInterop.KeyFromVirtualKey((int)KeyCode).ToString()
        };
        return ((Modifiers & 2) != 0 ? "Ctrl+" : "") +
            ((Modifiers & 1) != 0 ? "Alt+" : "") +
            ((Modifiers & 4) != 0 ? "Shift+" : "") + keyName;
    }
}
