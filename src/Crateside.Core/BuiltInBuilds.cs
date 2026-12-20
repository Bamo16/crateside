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
            "v1.9.0",
            "ffmpeg-9.0-NoMercy-keydetect-v1.9.0.zip",
            "e437600be673827bc19cac9515d4c2e632ade53e8f7fdb5a09184fe959a5f86e",
            "ffmpeg-windows/ffmpeg.exe",
            "baada358cc693f188950bf0a8575c7b88e1b173d6467fb1404e593e5feead451"
        ),
        new(
            FfmpegFilter.Beatdetect,
            "v1.10.0",
            "ffmpeg-9.0-NoMercy-beatdetect-v1.10.0.zip",
            "4824eead34834d787073af8066609ecc7282f7b37b9095b5847ca73cafc1c0b0",
            "ffmpeg-windows/ffmpeg.exe",
            "a58310c2b5817bdf2372dc3e3c61ecc02127f7460547ad6a13e03aee03f0a09b"
        ),
    ];

    private static readonly BuiltInBuild[] Linux =
    [
        new(
            FfmpegFilter.Keydetect,
            "v1.9.0",
            "ffmpeg-9.0-NoMercy-keydetect-v1.9.0.zip",
            "e437600be673827bc19cac9515d4c2e632ade53e8f7fdb5a09184fe959a5f86e",
            "ffmpeg-linux/ffmpeg",
            "db433a413661901a33a9538b69b702755adbd9827c3477a01646b6d5ebe41d7a"
        ),
        new(
            FfmpegFilter.Beatdetect,
            "v1.10.0",
            "ffmpeg-9.0-NoMercy-beatdetect-v1.10.0.zip",
            "4824eead34834d787073af8066609ecc7282f7b37b9095b5847ca73cafc1c0b0",
            "ffmpeg-linux/ffmpeg",
            "2b549d8505b6b59b1ae4af6989aad0df4ab04e3b71bf473a1c189189835153bf"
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
