using System.Diagnostics;
using AbleKit.Analysis;
using Crateside.Core.Beats;
using Crateside.Core.Library;

namespace Crateside.Demo;

internal enum DemoStem
{
    Vocal,
    Instrumental,
}

/// <summary>The stand-ins for audio: a decodable file of silence where the app must read a header, and a made-up waveform for the sidecar's overview.</summary>
internal static class DemoAudio
{
    public const int SampleRate = 22_050;

    /// <summary>Silence before the first downbeat, so a warp has something to find.</summary>
    public const double Lead = 0.25;

    public static string Label(DemoStem stem) =>
        stem is DemoStem.Vocal ? "Vocal - Full" : "Instrumental - Full";

    public static int Bars(DemoTrack track) => (int)((track.Seconds - Lead) * track.Bpm / 240);

    /// <summary>
    /// One second of silence at <see cref="SampleRate"/> (TagLib reads its sample rate and tags, and nothing decodes the rest), or,
    /// given <paramref name="real"/>, that real recording re-encoded whole under the demo's tags and cover.
    /// </summary>
    public static void WriteSilence(
        string path,
        DemoTrack track,
        string comment,
        string? real = null
    )
    {
        List<string> arguments = ["-y", "-loglevel", "error"];

        if (real is null)
            arguments.AddRange(["-f", "lavfi", "-i", $"anullsrc=r={SampleRate}:cl=mono"]);
        else
            arguments.AddRange(["-i", real]);

        arguments.AddRange(CoverInput(track));
        arguments.AddRange([
            "-map",
            "0:a",
            "-map",
            "1:v",
            "-map_metadata",
            "-1",
            "-c:v",
            "mjpeg",
            "-disposition:v",
            "attached_pic",
            "-metadata",
            $"title={track.Title}",
            "-metadata",
            $"artist={track.Artist}",
            "-metadata",
            $"comment={comment}",
            "-c:a",
            "flac",
            path,
        ]);

        if (real is null)
            arguments.InsertRange(arguments.IndexOf("-map"), ["-t", "1", "-frames:v", "1"]);

        var start = new ProcessStartInfo("ffmpeg")
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };

        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var ffmpeg = Process.Start(start)!;
        var error = ffmpeg.StandardError.ReadToEnd();

        ffmpeg.WaitForExit();

        if (ffmpeg.ExitCode is not 0)
            throw new InvalidOperationException($"ffmpeg could not write {path}: {error}");
    }

    /// <summary>
    /// A real recording of the song: CRATESIDE_DEMO_REAL holds a folder per video id with <c>vocal</c>, <c>instrumental</c>,
    /// <c>source</c> and <c>drums</c> as <c>.flac</c>, each with the Live sidecar (<c>.flac.asd</c>) it has on the real machine;
    /// null for a song without one.
    /// </summary>
    public static string? RealOf(DemoTrack track, string role) =>
        Path.Combine(
            Environment.GetEnvironmentVariable("CRATESIDE_DEMO_REAL") ?? "",
            track.VideoId,
            $"{role}.flac"
        )
            is { } file
        && File.Exists(file)
            ? file
            : null;

    /// <summary>The song's own cover when CRATESIDE_DEMO_COVERS holds <c>&lt;video id&gt;.jpg</c>; else a made-up gradient.</summary>
    private static string[] CoverInput(DemoTrack track) =>
        Path.Combine(
            Environment.GetEnvironmentVariable("CRATESIDE_DEMO_COVERS") ?? "",
            $"{track.VideoId}.jpg"
        )
            is { } file
        && File.Exists(file)
            ? ["-i", file]
            : ["-f", "lavfi", "-i", CoverSource(track)];

    /// <summary>
    /// A made-up square cover for a song with no real one supplied: a two-colour gradient seeded by the title.
    /// </summary>
    private static string CoverSource(DemoTrack track)
    {
        var hash = track.Title.Aggregate(17, (sum, letter) => unchecked(sum * 31 + letter));
        var hue = Math.Abs(hash) % 360;

        return $"gradients=s=300x300:c0={Hex(hue)}:c1={Hex(hue + 140)}:x0=0:y0=0:x1=300:y1=300:d=1:r=1";

        static string Hex(int hue)
        {
            var angle = hue % 360 / 60.0;
            var x = 1 - Math.Abs(angle % 2 - 1);
            var (r, g, b) = (int)angle switch
            {
                0 => (1.0, x, 0.0),
                1 => (x, 1.0, 0.0),
                2 => (0.0, 1.0, x),
                3 => (0.0, x, 1.0),
                4 => (x, 0.0, 1.0),
                _ => (1.0, 0.0, x),
            };

            return $"0x{(int)(60 + r * 150):X2}{(int)(60 + g * 150):X2}{(int)(60 + b * 150):X2}";
        }
    }

    /// <summary>
    /// What beatdetect read on the song's instrumental, set up so the auto warp fares as it did on a real machine
    /// (the sidecar's first beat is beat 1 for an auto warp left at beat 0); null where the song is left out of that panel.
    /// </summary>
    public static BeatReading? Reading(DemoTrack track)
    {
        if (track.Fate is not { } fate)
            return null;

        var beatMs = 60_000 / track.Bpm;
        var lead = Lead * 1000;
        var bpm =
            fate is AutoWarpFate.OtherOctave
                ? track.Bpm < 110
                    ? track.Bpm * 2
                    : track.Bpm / 2
                : track.Bpm;
        var (beat, downbeat, confidence) = fate switch
        {
            AutoWarpFate.Kept => (lead, lead, 0.8),
            AutoWarpFate.OtherOctave => (lead, lead, 0.8),
            AutoWarpFate.BeatMoved => (lead + 0.4 * beatMs, lead + 0.4 * beatMs, 0.8),
            AutoWarpFate.LeftAtBeatZero => (lead, lead, 0.3),
            _ => throw new UnreachableException(),
        };

        return new BeatReading
        {
            Bpm = bpm,
            Confidence = 0.9,
            TempoSpread = 0.02,
            BeatOffsetMs = beat,
            DownbeatOffsetMs = downbeat,
            DownbeatConfidence = confidence,
            BeatsPerBar = 4,
            TempoWander = 0.01,
            Windows = [.. Enumerable.Repeat(bpm, Math.Max(3, track.Seconds / 30))],
        };
    }

    /// <summary>A sidecar with the user's warp: markers at the tempo from the first downbeat, and a saved default clip.</summary>
    public static AnalysisFile Sidecar(DemoTrack track, DemoStem stem, double gain, long fileSize)
    {
        var secondsPerBeat = 60 / track.Bpm;
        var samples = Waveform(track, stem);
        var tail = 1 / 64.0;

        // An auto warp left at beat 0 is wrong when the finished warp numbers its first beat 1; the clip then starts a bar on.
        var first = track.Fate is AutoWarpFate.LeftAtBeatZero ? 1 : 0;
        List<Transient> transients = [];

        if (track.IsShowcase)
            return Showcase(track, samples, gain, fileSize);

        for (var step = 0; Lead + step * secondsPerBeat / 4 < track.Seconds - 0.1; step++)
            transients.Add(
                new Transient(
                    (int)((Lead + step * secondsPerBeat / 4) * SampleRate),
                    step % 16 is 0 ? 0.9f
                        : step % 4 is 0 ? 0.6f
                        : 0.3f
                )
            );

        return new AnalysisFile
        {
            Audio = AudioAnalysis.FromSamples(samples, 1, transients, fileSize),
            Warp = new Warp
            {
                Markers =
                [
                    new(Lead, first),
                    new(Lead + 4 * secondsPerBeat, first + 4),
                    new(Lead + 4 * secondsPerBeat + tail, first + 4 + tail * track.Bpm / 60),
                ],
            },
            Clip = new Clip
            {
                LoopStart = first * 4,
                LoopEnd = Bars(track) * 4 + first * 4,
                OutMarker = Bars(track) * 4 + first * 4,
                LoopOn = false,
                SampleVolume = (float)gain,
            },
            IsDefaultClipSaved = true,
        };
    }

    private static AnalysisFile Showcase(
        DemoTrack track,
        float[] samples,
        double gain,
        long fileSize
    )
    {
        var beats = DemoShowcase.BeatSeconds(track);
        var loopBeats = DemoShowcase.LoopBeats(track);
        var transients = beats
            .Take(beats.Count - 1)
            .SelectMany(
                (beat, index) =>
                    Enumerable
                        .Range(0, 4)
                        .Select(quarter =>
                            (
                                Seconds: beat + (beats[index + 1] - beat) * quarter / 4,
                                Index: index,
                                Quarter: quarter
                            )
                        )
            )
            .Where(point => point.Seconds < track.Seconds - 0.1)
            .Select(point => new Transient(
                (int)(point.Seconds * SampleRate),
                point is { Quarter: 0, Index: var index } && index % 7 is 0 ? 0.9f
                    : point.Quarter is 0 ? 0.6f
                    : 0.3f
            ))
            .ToList();

        return new AnalysisFile
        {
            Audio = AudioAnalysis.FromSamples(samples, 1, transients, fileSize),
            Warp = new Warp
            {
                Markers = DemoShowcase.Markers(track),
                TimeSignature = DemoShowcase.Signature,
            },
            Clip = new Clip
            {
                LoopStart = DemoShowcase.LoopStartBeats,
                LoopEnd = DemoShowcase.LoopEndBeats,
                OutMarker = loopBeats,
                LoopOn = true,
                SampleVolume = (float)gain,
            },
            IsDefaultClipSaved = true,
        };
    }

    private static float[] Waveform(DemoTrack track, DemoStem stem)
    {
        var secondsPerBeat = 60 / track.Bpm;
        var samples = new float[track.Seconds * SampleRate];
        var noise = new Random(track.VideoId.GetHashCode(StringComparison.Ordinal) ^ (int)stem);

        for (var i = 0; i < samples.Length; i++)
        {
            var seconds = i / (double)SampleRate - Lead;

            if (seconds < 0)
                continue;

            var beat = (int)(seconds / secondsPerBeat);
            var inBeat = seconds - beat * secondsPerBeat;
            var bar = beat / 4;
            var section = 0.55 + 0.4 * (bar / 8 % 3 is 1 ? 1 : 0.4);

            samples[i] = (float)(
                stem is DemoStem.Instrumental
                    ? Instrumental(inBeat, secondsPerBeat, noise) * section
                    : Vocal(beat, inBeat, seconds, bar) * section
            );
        }

        return samples;
    }

    private static double Instrumental(double inBeat, double secondsPerBeat, Random noise)
    {
        var kick =
            Math.Sin(2 * Math.PI * (48 + 90 * Math.Exp(-inBeat * 30)) * inBeat)
            * Math.Exp(-inBeat * 9);
        var offbeat = Math.Abs(inBeat - secondsPerBeat / 2) < 0.015 ? noise.NextDouble() - 0.5 : 0;

        return Math.Clamp(kick * 0.8 + offbeat * 0.4, -0.95, 0.95);
    }

    private static double Vocal(int beat, double inBeat, double seconds, int bar)
    {
        if (bar % 4 is 3 && beat % 4 >= 2)
            return 0;

        var hz = 220 * Math.Pow(2, (beat * 3 + bar) % 7 / 12.0);
        var envelope = Math.Min(1, inBeat * 40) * Math.Exp(-inBeat * 1.4);

        return Math.Sin(2 * Math.PI * hz * seconds) * envelope * 0.3;
    }
}
