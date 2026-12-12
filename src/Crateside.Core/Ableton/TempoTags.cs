namespace Crateside.Core.Ableton;

/// <summary>The Tempo group crateside derives from a file's warp: the two bands of one octave nearest its tempo (ADR 0113, ADR 0121).</summary>
public static class TempoTags
{
    public const string Group = "Tempo";

    public const int DefaultBands = 6;

    /// <summary>The band counts Settings offers; changing the count renames every tag on the next backing pass.</summary>
    public static IReadOnlyList<int> BandCounts { get; } = [4, 6, 8, 12];

    private const double OctaveFloor = 80;

    /// <summary>The fold's geometric middle: a band below it is named with its double, one above with its half.</summary>
    private static readonly double OctaveMiddle = OctaveFloor * Math.Sqrt(2);

    private static readonly HashSet<string> Known =
    [
        with(StringComparer.Ordinal),
        .. BandCounts.SelectMany(Names),
    ];

    public static bool IsKnown(string value) => Known.Contains(value);

    public static bool IsKeyword(string keyword) =>
        keyword.StartsWith($"{Group}|", StringComparison.Ordinal);

    /// <summary>The count Settings would keep: one it offers, or the default.</summary>
    public static int Valid(int bands) => BandCounts.Contains(bands) ? bands : DefaultBands;

    /// <summary>The tag names of one octave cut into <paramref name="bands"/>, lowest centre first.</summary>
    public static IReadOnlyList<string> Names(int bands) =>
        [.. Enumerable.Range(0, bands).Select(band => NameOf(band, bands))];

    /// <summary>The two tags whose centres sit nearest <paramref name="bpm"/> once folded into 80–160, in band order; none for a tempo that is no number above zero.</summary>
    public static IReadOnlyList<string> For(double bpm, int bands = DefaultBands)
    {
        if (!double.IsFinite(bpm) || bpm <= 0)
            return [];

        bands = Valid(bands);

        // Bands from the octave's floor, wrapping; a centre sits half a band into its own.
        var octaves = Math.Log2(bpm / OctaveFloor);
        var position = bands * (octaves - Math.Floor(octaves));
        var lower = (int)Math.Floor(position - 0.5);

        return
        [
            .. new[] { lower, lower + 1 }
                .Select(band => (band + bands) % bands)
                .Order()
                .Select(band => $"{Group}|{NameOf(band, bands)}"),
        ];
    }

    /// <summary>The bag with every Tempo tag, of any count or name, replaced by the ones the warp's tempo calls for; a bag with no whole key is left as it is.</summary>
    public static IReadOnlyList<string> Reconcile(
        IReadOnlyList<string> keywords,
        WarpTempo? tempo,
        int bands = DefaultBands
    ) =>
        FileTagsReading.ReadKey(keywords).Key is null
            ? keywords
            :
            [
                .. keywords.Where(keyword => !IsKeyword(keyword)),
                .. tempo is null ? [] : For(tempo.Bpm, bands),
            ];

    /// <summary>The band's centre in 80–160, then the other octave tracks reach: <c>≈85 (170)</c>, <c>≈151 (76)</c>.</summary>
    private static string NameOf(int band, int bands)
    {
        var centre = OctaveFloor * Math.Pow(2, (band + 0.5) / bands);
        var other = centre < OctaveMiddle ? 2 * centre : centre / 2;

        return $"≈{Math.Round(centre):0} ({Math.Round(other):0})";
    }
}
