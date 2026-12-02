// Step 2 of brief 32's measurement: reads each warp's sidecar (read-only) and writes every bar's tempo, its silence, and
// the straight runs WarpTempo.Runs finds (bar lines within 3 ms of one line). dotnet run -c Release -- paths.json bars.json
using System.Text.Json;
using AbleKit.Analysis;

// Per warp: each bar's tempo, silence, and which straight run (3 ms fit, as WarpTempo.Runs) it belongs to; markers in the clip.
var items = JsonSerializer.Deserialize<List<Item>>(File.ReadAllText(args[0]))!;
var results = new List<object>();
foreach (var item in items)
{
    if (!AnalysisFile.TryRead(item.path + ".asd", out var a) || a.DefaultClip is not { } clip)
    {
        results.Add(new { item.title, error = "read" });
        continue;
    }
    int rate;
    try
    {
        using var f = TagLib.File.Create(item.path);
        rate = f.Properties.AudioSampleRate;
    }
    catch
    {
        results.Add(new { item.title, error = "rate" });
        continue;
    }
    var warp = a.Warp;
    var bpb = 4.0;
    var first = Math.Floor(clip.Start / bpb) * bpb;
    var lines = Enumerable
        .Range(0, (int)((clip.End - first) / bpb) + 1)
        .Select(i => first + i * bpb)
        .Select(b => (Beat: b, Sec: warp.SecondsAt(b)!.Value))
        .ToArray();
    var ov = a.Audio.Overview;
    var bars = lines
        .Zip(lines.Skip(1))
        .Select(p => new
        {
            bpm = bpb * 60 / (p.Second.Sec - p.First.Sec),
            silent = ov.PeakBetween((long)(p.First.Sec * rate), (long)(p.Second.Sec * rate))
                < 0.00316f,
            start = p.First.Sec,
        })
        .ToArray();
    var runs = new List<int[]>();
    var s = 0;
    while (s < lines.Length - 1)
    {
        var e = s + 1;
        while (e < lines.Length - 1 && Fits(lines[s..(e + 2)]))
            e++;
        runs.Add([s, e]);
        s = e;
    }
    var markers = warp.Markers.Count(m => m.Beat >= clip.Start && m.Beat <= clip.End);
    results.Add(
        new
        {
            item.title,
            bars,
            runs,
            markers,
            totalMarkers = warp.Markers.Count,
            meter = $"{warp.TimeSignature.Numerator}/{warp.TimeSignature.Denominator}",
        }
    );
}
File.WriteAllText(args[1], JsonSerializer.Serialize(results));
Console.WriteLine(results.Count);

static bool Fits((double Beat, double Sec)[] l)
{
    var mb = l.Average(x => x.Beat);
    var ms = l.Average(x => x.Sec);
    var slope =
        l.Sum(x => (x.Beat - mb) * (x.Sec - ms)) / l.Sum(x => (x.Beat - mb) * (x.Beat - mb));
    return l.All(x => Math.Abs(x.Sec - (ms + slope * (x.Beat - mb))) <= 0.003);
}

record Item(string title, string path);
