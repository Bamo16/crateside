using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Jobs;
using Crateside.Core.Samples;

namespace Crateside.Tests.Orchestration.Download;

/// <summary>What else can happen to a file while new audio is put in its place (ADR 0128).</summary>
public sealed class StemReplacementTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly DeletionLog _deletions;
    private readonly Replacement[] _both;
    private int _recycled;
    private int _stopAt;
    private int _failAt;
    private Action<string>? _removed;

    public StemReplacementTests()
    {
        _both = [new(At("Song (Vocal - Full).wav"), "v"), new(At("Song.wav"), null)];
        _deletions = new DeletionLog(At("deletions.jsonl"))
        {
            Remove = path =>
            {
                File.Delete(path);
                _recycled++;
                _removed?.Invoke(path);

                if (_recycled == _stopAt)
                    throw new OperationCanceledException("stopped");

                if (_recycled == _failAt)
                    throw new IOException("the disk said no");
            },
            Refusal = _ => null,
        };

        foreach (var one in _both)
            Write(one.Path, "251");

        Write(At("new.wav"), "141");
        File.WriteAllBytes($"{First}.asd", [1, 2, 3]);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string First => _both[0].Path;

    private string At(string name) => Path.Combine(_directory, name);

    private void Write(string path, string format)
    {
        Directory.CreateDirectory(_directory);
        TestWav.Write(path, 0.1, _ => 0.1);
        using var file = TagLib.File.Create(path);
        file.Tag.Comment =
            $"stemforge/1 | source: https://youtu.be/x3U22KHsrqE | format-id: {format}";
        file.Save();
    }

    /// <param name="meanwhile">Runs once the first file has been made ready and before any is replaced.</param>
    private string? Apply(Action? meanwhile = null) =>
        StemReplacement.Apply(
            _both,
            one =>
            {
                if (one == _both[1])
                    meanwhile?.Invoke();

                return At("new.wav");
            },
            At("tagging"),
            _deletions
        );

    private void AssertNothingBeside() =>
        Assert.Empty(Directory.EnumerateFiles(_directory, "*.tmp", SearchOption.AllDirectories));

    [Fact]
    public void A_file_renamed_meanwhile_keeps_its_new_name_and_nothing_takes_the_old_one()
    {
        var renamed = At("Renamed (Vocal - Full).wav");

        var problem = Apply(() =>
        {
            File.Move(First, renamed);
            File.Move($"{First}.asd", $"{renamed}.asd");
        });

        Assert.NotNull(problem);
        Assert.False(File.Exists(First));
        Assert.True(File.Exists(renamed));
        Assert.False(StemReplacement.IsDone(_both[1].Path));
        AssertNothingBeside();
    }

    [Fact]
    public void A_file_tagged_meanwhile_keeps_what_was_written()
    {
        Assert.NotNull(
            Apply(() =>
            {
                using var file = TagLib.File.Create(First);
                file.Tag.Title = "Named meanwhile";
                file.Save();
            })
        );

        Assert.Equal("Named meanwhile", StemTagReader.Read(First)!.Title);
        AssertNothingBeside();

        Assert.Null(Apply());
        Assert.Equal("Named meanwhile", StemTagReader.Read(First)!.Title);
    }

    [Fact]
    public void A_file_moved_away_after_a_stop_is_not_made_again_where_it_was()
    {
        _stopAt = 2;
        Assert.Throws<OperationCanceledException>(() => Apply());
        var filed = At("Filed (Vocal - Full).wav");
        File.Move(First, filed);

        StemReplacement.Restore(_both);

        Assert.False(File.Exists(First));
        Assert.True(File.Exists(filed));
        Assert.True(File.Exists(_both[1].Path));
        AssertNothingBeside();
    }

    [Fact]
    public void An_old_file_put_back_arrived_when_it_did()
    {
        var arrived = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

        foreach (var one in _both)
            File.SetCreationTimeUtc(one.Path, arrived);

        _failAt = 2;
        Assert.NotNull(Apply());

        Assert.All(_both, one => Assert.False(StemReplacement.IsDone(one.Path)));
        Assert.All(_both, one => Assert.Equal(arrived, File.GetCreationTimeUtc(one.Path)));
    }

    private static string OldCopy(string path) => $"{path}.premium-old.tmp";

    private static FileStream Hold(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read);

    private static void Rename(string path, string title)
    {
        using var file = TagLib.File.Create(path);
        file.Tag.Title = title;
        file.Save();
    }

    private void RestoreAll() => StemReplacement.RestoreAll([_directory]);

    private void AssertNewAudioAsEdited()
    {
        Assert.All(_both, one => Assert.True(StemReplacement.IsDone(one.Path)));
        Assert.Equal("Edited since", StemTagReader.Read(First)!.Title);
    }

    /// <summary>A finished swap whose old copies both refuse to be deleted.</summary>
    private void ApplyKeepingBothOldCopies()
    {
        FileStream? first = null;
        FileStream? second = null;
        _removed = path =>
        {
            if (path == _both[1].Path)
                second = Hold(OldCopy(path));
        };

        Assert.Null(Apply(() => first = Hold(OldCopy(First))));
        first!.Dispose();
        second!.Dispose();
        _removed = null;
    }

    [Fact]
    public void A_finished_swap_is_not_undone_by_an_old_copy_that_could_not_be_deleted()
    {
        FileStream? held = null;
        Assert.Null(Apply(() => held = Hold(OldCopy(First))));
        Assert.True(File.Exists(OldCopy(First)));
        Rename(First, "Edited since");

        RestoreAll();
        StemReplacement.Restore(_both);
        AssertNewAudioAsEdited();

        held!.Dispose();
        RestoreAll();

        AssertNewAudioAsEdited();
        AssertNothingBeside();
    }

    // What a stop leaves depends on how far it got, so each state is made from the fullest one.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_stop_while_tidying_a_finished_swap_does_not_undo_it(int tidied)
    {
        ApplyKeepingBothOldCopies();
        File.Delete(OldCopy(_both[tidied].Path));
        Rename(First, "Edited since");

        RestoreAll();

        AssertNewAudioAsEdited();
        AssertNothingBeside();
    }

    [Fact]
    public void A_stop_between_the_two_records_of_a_finished_swap_does_not_undo_it()
    {
        ApplyKeepingBothOldCopies();
        File.Delete($"{_both[1].Path}.premium-done.tmp");
        Rename(First, "Edited since");

        RestoreAll();

        AssertNewAudioAsEdited();
        AssertNothingBeside();
    }

    [Fact]
    public void A_record_left_by_an_earlier_swap_does_not_keep_a_later_stopped_one()
    {
        ApplyKeepingBothOldCopies();

        foreach (var one in _both)
        {
            File.Delete(OldCopy(one.Path));
            Write(one.Path, "251");
        }

        _stopAt = _recycled + 2;
        Assert.Throws<OperationCanceledException>(() => Apply());

        RestoreAll();

        Assert.All(_both, one => Assert.False(StemReplacement.IsDone(one.Path)));
        AssertNothingBeside();
    }

    [Fact]
    public void A_stop_with_some_files_swapped_is_undone_in_full()
    {
        _stopAt = 2;
        Assert.Throws<OperationCanceledException>(() => Apply());

        RestoreAll();

        Assert.All(_both, one => Assert.False(StemReplacement.IsDone(one.Path)));
        AssertNothingBeside();
    }
}
