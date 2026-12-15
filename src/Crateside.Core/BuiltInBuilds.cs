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
            "v1.8.0",
            "ffmpeg-9.0-NoMercy-keydetect-v1.8.0.zip",
            "400685bd0f2907945905c9075e41f011ffee9b4f2e4a1f1498d75a6ced0d3d7a",
            "ffmpeg-windows/ffmpeg.exe",
            "b82151c7d24e84573bf6c387a5787a8eac144f979fe3479e25656ce80775658c"
        ),
        new(
            FfmpegFilter.Beatdetect,
            "v1.9.0",
            "ffmpeg-9.0-NoMercy-beatdetect-v1.9.0.zip",
            "175fee1dd26cda2b3add749a938988efacc1685e65b7d0032f64f5060e581b7e",
            "ffmpeg-windows/ffmpeg.exe",
            "282b61d4094917542a1381e52c74896e15a8ad41549f87c65b3b90f32f1e8148"
        ),
    ];

    private static readonly BuiltInBuild[] Linux =
    [
        new(
            FfmpegFilter.Keydetect,
            "v1.8.0",
            "ffmpeg-9.0-NoMercy-keydetect-v1.8.0.zip",
            "400685bd0f2907945905c9075e41f011ffee9b4f2e4a1f1498d75a6ced0d3d7a",
            "ffmpeg-linux/ffmpeg",
            "9d437b4e7c6f3c07a6da93c939a4554b6fe3522a3322a476592be699ab749e4e"
        ),
        new(
            FfmpegFilter.Beatdetect,
            "v1.9.0",
            "ffmpeg-9.0-NoMercy-beatdetect-v1.9.0.zip",
            "175fee1dd26cda2b3add749a938988efacc1685e65b7d0032f64f5060e581b7e",
            "ffmpeg-linux/ffmpeg",
            "2bd0ed3f76ce825e0a0dc8098cc356b5255537d84ab31c6c3f5949b87e2be861"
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
