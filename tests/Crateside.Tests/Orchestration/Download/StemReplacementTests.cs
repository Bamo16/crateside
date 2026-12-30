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

    public StemReplacementTests()
    {
        _both = [new(At("Song (Vocal - Full).wav"), "v"), new(At("Song.wav"), null)];
        _deletions = new DeletionLog(At("deletions.jsonl"))
        {
            Remove = path =>
            {
                File.Delete(path);
                _recycled++;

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
}
