# DBD Overlay by Fyo

A standalone Windows overlay for manually timing Endurance and Decisive Strike after an unhook in Dead by Daylight. It runs as a separate, click-through desktop window and starts from a keyboard shortcut.

## Run from source

Install the .NET 10 SDK on Windows. From the repository root, run:

```powershell
dotnet run --project app/OverlayConfig.csproj
```

## Use the overlay

1. Select your monitor. Click **Position overlay**, drag the preview into place, then click **Done positioning**.
2. Click **Test timers** to preview the countdowns. Set the number color, durations, or hotkeys as desired, then click **Save settings**.
3. Keep **Armed** checked and use borderless windowed mode. Press **P** after an unhook to start both timers. Press it again to restart them.

Endurance starts at 10 seconds with a yellow ring. Decisive Strike starts at 60 seconds with a red sweep. A hotkey button records your next key or combination. Press **Esc** to cancel recording or **Backspace** to clear the binding.

Map callout images in `Assets` come from [Hens Map Callouts](https://hens333.com/callouts/).
