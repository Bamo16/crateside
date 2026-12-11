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
            "v1.6.0",
            "ffmpeg-9.0-NoMercy-keydetect-v1.6.0.zip",
            "87fe09e4e6d7af5a1a7e1097918902848041be8581ad181c391d499c3b36c25a",
            "ffmpeg-windows/ffmpeg.exe",
            "5a918a37d7dd2c3991d3c8203cb12fff9117bafa0a70ad41db753952a47fe7b2"
        ),
        new(
            FfmpegFilter.Beatdetect,
            "v1.8.0",
            "ffmpeg-9.0-NoMercy-beatdetect-v1.8.0.zip",
            "e7e7f594b087238c463d55c49f8316400ae0dcc8c99607a98a90ef9c13b48e5e",
            "ffmpeg-windows/ffmpeg.exe",
            "0607c108cc006532882bd3f8a86aaed456aff4a4d4abb24b9218a390dd22c6f2"
        ),
    ];

    private static readonly BuiltInBuild[] Linux =
    [
        new(
            FfmpegFilter.Keydetect,
            "v1.6.0",
            "ffmpeg-9.0-NoMercy-keydetect-v1.6.0.zip",
            "87fe09e4e6d7af5a1a7e1097918902848041be8581ad181c391d499c3b36c25a",
            "ffmpeg-linux/ffmpeg",
            "3aefab570a6f3d07e971cc75039e552913d88d03d1dee00affdec66ef45ddde5"
        ),
        new(
            FfmpegFilter.Beatdetect,
            "v1.8.0",
            "ffmpeg-9.0-NoMercy-beatdetect-v1.8.0.zip",
            "e7e7f594b087238c463d55c49f8316400ae0dcc8c99607a98a90ef9c13b48e5e",
            "ffmpeg-linux/ffmpeg",
            "b3054512c6c376410dff831acb24de9dab61324c766623fe80f1345b465629d7"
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
