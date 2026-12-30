using AbleKit.Analysis;
using Crateside.Core;
using Crateside.Core.Warps;

namespace Crateside.Tests.Warps;

public sealed class DetectedTransientsTests : IDisposable
{
    private readonly string _root = Directory
        .CreateTempSubdirectory("crateside-transients-")
        .FullName;

    private readonly DecodedAudio _audio = new(new float[8], 2, 44_100);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void A_file_is_searched_once_until_it_or_the_detector_changes()
    {
        var file = Path.Combine(_root, "Song.flac");
        File.WriteAllBytes(file, [1]);
        var detector = new Counting();

        var first = Kept().Of(file, _audio, detector);
        var after = Kept().Of(file, _audio, detector);

        Assert.Equal(first, after);
        Assert.Equal(1, detector.Calls);

        File.WriteAllBytes(file, [1, 2]);
        Kept().Of(file, _audio, detector);
        detector.Version = "next";
        Kept().Of(file, _audio, detector);

        Assert.Equal(3, detector.Calls);
    }

    // A new one each time, as after a restart.
    private DetectedTransients Kept() =>
        new(new CratesidePaths { DetectedTransientsFolder = Path.Combine(_root, "kept") });

    private sealed class Counting : ITransientDetector
    {
        public int Calls { get; private set; }

        public string Version { get; set; } = "first";

        public IReadOnlyList<Transient> Detect(DecodedAudio audio)
        {
            Calls++;

            return [new(1, 1f / 3), new(2, 1)];
        }
    }
}
