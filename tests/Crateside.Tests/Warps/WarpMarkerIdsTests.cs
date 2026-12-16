using AbleKit.Analysis;
using Crateside.Core.Warps;

namespace Crateside.Tests.Warps;

/// <summary>
/// What AbleKit keeps on a warp marker (Live's id, the warp's next id) has to survive crateside's own
/// edits. The real half copies sidecars of the user's library into a scratch folder and never writes to
/// the originals.
/// </summary>
public sealed class WarpMarkerIdsTests : IDisposable
{
    private const string Library = @"P:\RYAN\Ableton";
    private const int Sample = 60;

    private readonly string _scratch = Path.Combine(
        Path.GetTempPath(),
        $"crateside-marker-ids-{Guid.NewGuid():N}"
    );

    public WarpMarkerIdsTests() => Directory.CreateDirectory(_scratch);

    public void Dispose() => Directory.Delete(_scratch, recursive: true);

    private static Warp Warped(params (double Seconds, double Beat, int? Id)[] markers) =>
        Warp.Off(0) with
        {
            Markers = [.. markers.Select(m => new WarpMarker(m.Seconds, m.Beat) { Id = m.Id })],
            NextMarkerId = 9,
        };

    [Fact]
    public void Markers_at_the_same_places_are_the_same_warp_whatever_their_ids()
    {
        WarpMarker[] read = [new(1, 0) { Id = 4 }, new(2, 2) { Id = 7 }];
        WarpMarker[] built = [new(1, 0), new(2, 2)];

        Assert.NotEqual(read, built);
        Assert.True(WarpEdit.SamePositions(read, built));
        Assert.False(WarpEdit.SamePositions(read, [built[0], new(2.5, 2)]));
        Assert.False(WarpEdit.SamePositions(read, [built[0]]));
    }

    [Fact]
    public void A_nudge_moves_each_marker_and_keeps_its_id_and_the_next_id()
    {
        var file = AnalysisFile.Read(Fixture()) with
        {
            Warp = Warped((0, 0, 3), (4, 8, 5), (4.03125, 8.0625, 6)),
        };

        var nudged = WarpEdit.Apply(file, new WarpDraft { NudgeMs = 10 });

        Assert.Equal([3, 5, 6], nudged.Warp.Markers.Select(marker => marker.Id));
        Assert.Equal(9, nudged.Warp.NextMarkerId);
        Assert.Equal([0.01, 4.01, 4.04125], nudged.Warp.Markers.Select(m => m.Seconds), Close);
    }

    [Fact]
    public void A_marker_list_the_user_edits_keeps_the_id_of_each_marker_left_where_it_was()
    {
        var file = AnalysisFile.Read(Fixture()) with
        {
            Warp = Warped((0, 0, 3), (4, 8, 5), (4.03125, 8.0625, 6)),
        };

        var edited = WarpEdit.Apply(file, new WarpDraft { Markers = [new(0, 0), new(4.5, 8)] });

        // The marker kept in place keeps Live's id, the moved one has none, and the hidden last one is new.
        Assert.Equal(3, edited.Warp.Markers[0].Id);
        Assert.Null(edited.Warp.Markers[1].Id);
        Assert.Equal(9, edited.Warp.NextMarkerId);
        Assert.Equal(3, edited.Warp.Markers.Count);

        var written = AnalysisFile.Read(WriteCopy(edited));

        Assert.Equal(3, written.Warp.Markers[0].Id);
        Assert.Equal([3, 9, 10], written.Warp.Markers.Select(marker => marker.Id));
    }

    [Fact]
    public void A_real_sidecar_reads_and_writes_back_byte_for_byte_and_a_no_change_edit_keeps_every_id()
    {
        var copies = RealCopies();

        if (copies.Count is 0)
            Assert.Skip("no warped sidecar in the library on this machine");

        foreach (var (copy, original) in copies)
        {
            var file = AnalysisFile.Read(copy);

            Assert.True(File.ReadAllBytes(copy).AsSpan().SequenceEqual(file.ToBytes()), copy);

            var same = WarpEdit.Apply(file, new WarpDraft());

            Assert.Equal(file.Warp.Markers, same.Warp.Markers);
            Assert.Equal(file.Warp.NextMarkerId, same.Warp.NextMarkerId);

            var again = WarpEdit.Apply(
                file,
                new WarpDraft { Markers = [.. file.Warp.Markers.SkipLast(1)] }
            );

            Assert.Equal(
                file.Warp.Markers.SkipLast(1),
                again.Warp.Markers.Take(file.Warp.Markers.Count - 1)
            );
            Assert.Equal(file.Warp.NextMarkerId, again.Warp.NextMarkerId);
            Assert.True(
                File.ReadAllBytes(original).AsSpan().SequenceEqual(File.ReadAllBytes(copy))
            );
        }
    }

    [Fact]
    public void A_real_sidecar_nudged_and_written_changes_the_markers_and_nothing_else_of_the_warp()
    {
        var copies = RealCopies();

        if (copies.Count is 0)
            Assert.Skip("no warped sidecar in the library on this machine");

        foreach (var (copy, _) in copies)
        {
            var before = AnalysisFile.Read(copy);
            var nudged = WarpEdit.Apply(before, new WarpDraft { NudgeMs = 7 });

            nudged.Write(copy);

            var after = AnalysisFile.Read(copy);

            Assert.Equal(before.Warp.Markers.Count, after.Warp.Markers.Count);
            Assert.Equal(
                before.Warp.Markers.Select(marker => marker.Id),
                after.Warp.Markers.Select(marker => marker.Id)
            );
            Assert.Equal(before.Warp.NextMarkerId, after.Warp.NextMarkerId);
            Assert.Equal(before.Warp.TimeSignature, after.Warp.TimeSignature);
            Assert.Equal(
                before.Warp.Markers.Select(m => m.Beat),
                after.Warp.Markers.Select(m => m.Beat)
            );
            Assert.Equal(
                before.Warp.Markers.Select(marker => marker.Seconds + 0.007),
                after.Warp.Markers.Select(marker => marker.Seconds),
                Close
            );
            Assert.Equal(before.Audio.Transients, after.Audio.Transients);
            Assert.Equal(before.Audio.Overview.BinCount, after.Audio.Overview.BinCount);
        }
    }

    private static readonly IEqualityComparer<double> Close = EqualityComparer<double>.Create(
        (a, b) => Math.Abs(a - b) < 1e-9
    );

    /// <summary>Up to <see cref="Sample"/> warped sidecars spread over the library, copied to scratch: (copy, original).</summary>
    private List<(string Copy, string Original)> RealCopies()
    {
        if (!Directory.Exists(Library))
            return [];

        var found = Directory
            .EnumerateFiles(Library, "*.asd", SearchOption.AllDirectories)
            .Where(path => !path.Contains(@"\Backup\", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToList();
        var step = Math.Max(1, found.Count / (Sample * 4));
        List<(string, string)> copies = [];

        foreach (var path in found.Where((_, index) => index % step is 0))
        {
            AnalysisFile read;

            try
            {
                read = AnalysisFile.Read(path);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or FormatException)
            {
                continue;
            }

            if (read.Warp is not { IsWarped: true, Markers.Count: > 1 })
                continue;

            var copy = Path.Combine(_scratch, $"{copies.Count}.asd");

            File.Copy(path, copy);
            copies.Add((copy, path));

            if (copies.Count >= Sample)
                break;
        }

        return copies;
    }

    private string Fixture()
    {
        var copies = RealCopies();

        if (copies.Count is 0)
            Assert.Skip("no warped sidecar in the library on this machine to start the file from");

        return copies[0].Copy;
    }

    private string WriteCopy(AnalysisFile file)
    {
        var path = Path.Combine(_scratch, "written.asd");

        file.Write(path);

        return path;
    }
}
