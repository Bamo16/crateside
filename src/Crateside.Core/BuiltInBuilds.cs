namespace Crateside.Core;

/// <summary>The ffmpeg build crateside fetches for a filter, pinned by release and hash (#163).</summary>
/// <param name="Tag">The release tag in FiLL's repository for the filter.</param>
/// <param name="ArchiveName">The release's zip, whose hash is in the release's <c>SHA256SUMS.txt</c>.</param>
/// <param name="Entry">The executable's path inside the zip.</param>
public sealed record BuiltInBuild(
    FfmpegFilter Filter,
    string Tag,
    string ArchiveName,
    string ArchiveSha256,
    string Entry,
    string ExecutableSha256
)
{
    public Uri ArchiveUrl =>
        new(
            $"{BuiltInBuilds.Releases}/ffmpeg-{FfmpegBuild.NameOf(Filter)}/releases/download/{Tag}/{ArchiveName}"
        );

    /// <summary>Where the executable is kept, in a folder of its own so a new pin never replaces an old build.</summary>
    public string ExecutableIn(string toolsFolder) =>
        Path.Combine(toolsFolder, $"{FfmpegBuild.NameOf(Filter)}-{Tag}", Path.GetFileName(Entry));
}

/// <summary>
/// One build per filter, in code, which a crateside update moves (ADR 0093). The versions are the
/// ones the maintainer's pins in <c>builds.json</c> read on, with the hashes of the release's own
/// <c>SHA256SUMS.txt</c>.
/// </summary>
public static class BuiltInBuilds
{
    internal const string Releases = "https://forgejo.phillippepelzer.me/FiLL";

    private static readonly BuiltInBuild[] Windows =
    [
        new(
            FfmpegFilter.Keydetect,
            "v1.12.0",
            "ffmpeg-9.0-NoMercy-keydetect-v1.12.0.zip",
            "75e5cb8f429e0c96991a45a5d2453ab8eda583e995af8c01b361f2addcf36fae",
            "ffmpeg-windows/ffmpeg.exe",
            "85883ee141a7e39f5c0939aad115074a02fc931a7796eddcd25b5f80c0b251fb"
        ),
        new(
            FfmpegFilter.Beatdetect,
            "v1.11.0",
            "ffmpeg-9.0-NoMercy-beatdetect-v1.11.0.zip",
            "8188606526f40c68e982a5118c1276d9c555755b70475465165402acf6847a5d",
            "ffmpeg-windows/ffmpeg.exe",
            "735ee5d7be405fbb3953abc04eb2361620705e1b452b44b51d31d607b42d765f"
        ),
    ];

    private static readonly BuiltInBuild[] Linux =
    [
        new(
            FfmpegFilter.Keydetect,
            "v1.12.0",
            "ffmpeg-9.0-NoMercy-keydetect-v1.12.0.zip",
            "75e5cb8f429e0c96991a45a5d2453ab8eda583e995af8c01b361f2addcf36fae",
            "ffmpeg-linux/ffmpeg",
            "0173dc1b0da4a92d05541692b495044f3805e4a9f9e52c59b0c647db888c72f5"
        ),
        new(
            FfmpegFilter.Beatdetect,
            "v1.11.0",
            "ffmpeg-9.0-NoMercy-beatdetect-v1.11.0.zip",
            "8188606526f40c68e982a5118c1276d9c555755b70475465165402acf6847a5d",
            "ffmpeg-linux/ffmpeg",
            "248dca3c9789d409fb0135b52fd88a8e57133c0a231e7db991392ea8c2659074"
        ),
    ];

    /// <summary>Null where no build is published for this system.</summary>
    public static BuiltInBuild? For(FfmpegFilter filter) =>
        (
            OperatingSystem.IsWindows() ? Windows
            : OperatingSystem.IsLinux() ? Linux
            : []
        ).FirstOrDefault(build => build.Filter == filter);
}
