using System.Text.Json;

namespace Jarvis.Core;

/// <param name="Name">What the menu calls it.</param>
/// <param name="Sample">A short recording of the voice.</param>
/// <param name="Text">What the recording says; without it the copy is less exact.</param>
public sealed record Voice(string Name, string Sample, string? Text);

/// <summary>
/// The voices Jarvis can speak with. Each is a folder holding sample.wav (or .mp3 or .flac)
/// and, optionally, voice.json with the words of the sample.
/// </summary>
/// <param name="builtIn">Voices that come with Jarvis.</param>
/// <param name="own">Voices you add. They stay on this PC.</param>
public sealed class VoiceLibrary(string builtIn, string own)
{
    private sealed record Details(string? Text);

    private static readonly string[] SoundTypes = [".wav", ".mp3", ".flac"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Where your own voices are kept.</summary>
    public string OwnFolder => own;

    /// <summary>Every voice, yours first. One of yours replaces a built-in voice of the same name.</summary>
    public IReadOnlyList<Voice> List() =>
        [.. new[] { own, builtIn }
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.GetDirectories(folder).Order(StringComparer.CurrentCultureIgnoreCase))
            .Select(Read)
            .OfType<Voice>()
            .DistinctBy(voice => voice.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The voice by that name, or the first there is.</summary>
    public Voice? Find(string name)
    {
        IReadOnlyList<Voice> voices = List();
        return voices.FirstOrDefault(v => v.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? voices.FirstOrDefault();
    }

    /// <summary>Copies a recording into your voices, replacing one of the same name.</summary>
    /// <exception cref="ArgumentException">The name or the type of file will not do.</exception>
    public Voice Add(string name, string recording, string? text)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Trim('.').Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("Choose a name made of letters, numbers and spaces.");
        string type = Path.GetExtension(recording).ToLowerInvariant();
        if (!SoundTypes.Contains(type)) throw new ArgumentException("The recording must be a WAV, MP3 or FLAC file.");

        string folder = Path.Combine(own, name);
        Directory.CreateDirectory(folder);
        foreach (string other in SoundTypes.Where(t => t != type)) File.Delete(Path.Combine(folder, "sample" + other));
        File.Copy(recording, Path.Combine(folder, "sample" + type), overwrite: true);
        text = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        File.WriteAllText(Path.Combine(folder, "voice.json"), JsonSerializer.Serialize(new Details(text), Json));
        return Read(folder)!;
    }

    private static Voice? Read(string folder)
    {
        string? sample = SoundTypes.Select(type => Path.Combine(folder, "sample" + type)).FirstOrDefault(File.Exists);
        if (sample is null) return null;
        string? text = null;
        try
        {
            string details = Path.Combine(folder, "voice.json");
            if (File.Exists(details)) text = JsonSerializer.Deserialize<Details>(File.ReadAllText(details), Json)?.Text;
        }
        catch (Exception e) when (e is IOException or JsonException) { /* The sample alone will do. */ }
        return new Voice(Path.GetFileName(folder), sample, string.IsNullOrWhiteSpace(text) ? null : text);
    }
}
