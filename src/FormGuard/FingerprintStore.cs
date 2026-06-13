using System.Text.Json;
using FormGuard.Models;

namespace FormGuard;

/// <summary>
/// Reads and writes layout fingerprints as indented JSON. The baseline file is
/// meant to live in source control so layout changes show up as a code review.
/// </summary>
public static class FingerprintStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task SaveAsync(FormLayoutFingerprint fingerprint, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(fingerprint, Options));
    }

    public static async Task<FormLayoutFingerprint> LoadAsync(string path)
    {
        var json = await File.ReadAllTextAsync(path);
        return JsonSerializer.Deserialize<FormLayoutFingerprint>(json, Options)
            ?? throw new InvalidOperationException($"Could not parse fingerprint at '{path}'.");
    }
}
