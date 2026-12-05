using System;
using System.IO;
using System.Globalization;
using System.Text.Json;

namespace OverlayConfig;

internal sealed record Settings
{
    public string SharedKey { get; init; } = "P";
    public string EnduranceKey { get; init; } = "";
    public string StrikeKey { get; init; } = "";
    public int EnduranceSeconds { get; init; } = 10;
    public int StrikeSeconds { get; init; } = 60;
    public string Monitor { get; init; } = "";
    public double X { get; init; } = .95;
    public double Y { get; init; } = .90;
    public bool Armed { get; init; } = true;
    public string NumberColor { get; init; } = "#FFFFFF";

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Fyo", "Overlay Config", "settings.json");

    public static Settings Load(out string? error)
    {
        error = null;
        try
        {
            if (!File.Exists(FilePath))
                return new Settings();

            var saved = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath));
            if (saved is not null &&
                saved.SharedKey is not null && saved.EnduranceKey is not null && saved.StrikeKey is not null &&
                saved.Monitor is not null && saved.X is >= 0 and <= 1 && saved.Y is >= 0 and <= 1 &&
                saved.EnduranceSeconds is >= 1 and <= 600 && saved.StrikeSeconds is >= 1 and <= 600)
                return saved.NumberColor is { Length: 7 } color && color[0] == '#' &&
                    uint.TryParse(color.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _)
                    ? saved : saved with { NumberColor = "#FFFFFF" };

            error = "Settings could not be read. Defaults are loaded.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = "Settings could not be read. Defaults are loaded.";
        }

        return new Settings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temporaryPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(this, new JsonSerializerOptions
            {
                WriteIndented = true
            }));
            File.Move(temporaryPath, FilePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
