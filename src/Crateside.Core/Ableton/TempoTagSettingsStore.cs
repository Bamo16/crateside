using System.Text.Json.Serialization;

namespace Crateside.Core.Ableton;

/// <summary>How many bands the Tempo tags cut an octave into, kept in <c>%APPDATA%\crateside\tempo-tag-settings.json</c> (ADR 0121).</summary>
public sealed class TempoTagSettingsStore(CratesidePaths paths)
{
    private readonly string _path = paths.TempoTagSettingsFile;

    private readonly Lock _gate = new();

    internal TempoTagSettingsStore(string path)
        : this(new CratesidePaths { TempoTagSettingsFile = path }) { }

    /// <summary>Never throws: an unreadable file, or a count Settings does not offer, reads as the default.</summary>
    public int ReadBands()
    {
        lock (_gate)
            return TempoTags.Valid(
                TempoTagSettingsJsonContext.Default.TempoTagSettings.ReadFileOrDefault(_path)?.Bands
                    ?? TempoTags.DefaultBands
            );
    }

    /// <summary>Throws for a count Settings does not offer.</summary>
    public void RememberBands(int bands)
    {
        if (!TempoTags.BandCounts.Contains(bands))
            throw new ArgumentOutOfRangeException(
                nameof(bands),
                bands,
                "Not a band count Settings offers."
            );

        lock (_gate)
        {
            try
            {
                TempoTagSettingsJsonContext.Default.TempoTagSettings.WriteFile(
                    _path,
                    new TempoTagSettings { Bands = bands }
                );
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

public sealed record TempoTagSettings
{
    public int? Bands { get; init; }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNameCaseInsensitive = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
)]
[JsonSerializable(typeof(TempoTagSettings))]
internal sealed partial class TempoTagSettingsJsonContext : JsonSerializerContext { }
