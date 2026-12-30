using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Loop;
using Crateside.Core.Warps;
using Crateside.Tests.Art;

namespace Crateside.Tests.Orchestration.Download;

/// <summary>ADR 0128, decision 14: a FLAC cut or padded at its end with nothing else about it changed.</summary>
public sealed class AudioFitTests : IDisposable
{
    private const int Frames = 44100;

    private readonly string _directory = Directory
        .CreateTempSubdirectory("crateside-fit-")
        .FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("s16", 16, -380)]
    [InlineData("s16", 16, 948)]
    [InlineData("s32", 24, -948)]
    [InlineData("s32", 24, 380)]
    public async Task A_flac_keeps_its_samples_format_and_tags(string format, int bits, int by)
    {
        Assert.SkipUnless(FfmpegAudio.IsAvailable, "No ffmpeg on PATH.");
        var from = Path.Combine(_directory, "from.flac");
        var to = Path.Combine(_directory, "to.flac");
        var made = await new ProcessRunner().RunAsync(
            new ProcessRequest(
                "ffmpeg",
                [
                    "-v",
                    "error",
                    "-f",
                    "lavfi",
                    "-i",
                    $"anoisesrc=r=44100:d=1:seed=1,aformat=channel_layouts=stereo",
                    "-sample_fmt",
                    format,
                    "-bits_per_raw_sample",
                    $"{bits}",
                    from,
                ]
            ),
            Ct
        );
        Assert.True(made.Succeeded, made.LastLine);

        using (var file = TagLib.File.Create(from))
        {
            file.Tag.Comment = "stemforge/1 | format-id: 141";
            file.Save();
        }

        await new AudioFit(new ProcessRunner()).WriteAsync(from, to, Frames + by, Ct);

        var decoder = new FfmpegAudioDecoder();
        var before = (await decoder.DecodeAsync(from, Ct))!.Samples;
        var after = (await decoder.DecodeAsync(to, Ct))!.Samples;
        var kept = Math.Min(before.Length, after.Length);
        Assert.Equal((Frames + by) * 2, after.Length);
        Assert.Equal(before[..kept], after[..kept]);
        Assert.All(after[kept..], sample => Assert.Equal(0, sample));

        using var read = TagLib.File.Create(to);
        Assert.Equal(bits, read.Properties.BitsPerSample);
        Assert.Equal("stemforge/1 | format-id: 141", read.Tag.Comment);
    }
}
