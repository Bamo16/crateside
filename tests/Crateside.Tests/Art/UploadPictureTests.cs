using Crateside.Core.Art;
using Crateside.Core.Orchestration.Loop;

namespace Crateside.Tests.Art;

public sealed class UploadPictureTests
{
    // As stemforge-cli 0.8.0 printed them on 2026-12-28, the path shortened.
    private const string Saved =
        """{"succeeded":true,"path":"C:\\x\\a.pic","width":1280,"height":720,"source":"video","reason":null,"error":null}""";

    private const string Gone =
        """{"succeeded":false,"path":null,"width":null,"height":null,"source":null,"reason":"Failed","error":"That URL isn\u0027t supported, or the video no longer exists."}""";

    private const string Bare =
        """{"succeeded":false,"path":null,"width":null,"height":null,"source":null,"reason":"NoPicture","error":"The video has no cover picture."}""";

    [Theory]
    [InlineData(Saved, true)]
    [InlineData(Bare, false)]
    [InlineData(Gone, null)]
    [InlineData("""{"succeeded":false,"reason":"SomethingNew"}""", null)]
    [InlineData("Error: Unknown command 'cover'.", null)]
    [InlineData("", null)]
    public void The_command_says_whether_there_is_a_picture(string output, bool? expected) =>
        Assert.Equal(expected, UploadPicture.Read(output));

    [Fact]
    public async Task The_picture_the_command_writes_is_the_one_kept()
    {
        var ct = TestContext.Current.CancellationToken;
        var folder = Directory.CreateTempSubdirectory("crateside-cover-");
        var path = Path.Combine(folder.FullName, "a.upload");
        var runner = new FakeCover(Saved);

        try
        {
            Assert.True(await new UploadPicture(runner).SaveAsync("-abcdefghij", path, ct));
            Assert.Equal("video picture", await File.ReadAllTextAsync(path, ct));
            Assert.Equal("cover", runner.Arguments[0]);
            Assert.EndsWith("watch?v=-abcdefghij", runner.Arguments[1]);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_track_that_is_not_a_video_is_not_asked_about()
    {
        var runner = new FakeCover(Saved);

        var saved = await new UploadPicture(runner).SaveAsync(
            "import:abc",
            "unused",
            TestContext.Current.CancellationToken
        );

        Assert.False(saved);
        Assert.Empty(runner.Arguments);
    }

    private sealed class FakeCover(string output) : IProcessRunner
    {
        public IReadOnlyList<string> Arguments { get; private set; } = [];

        public async Task<ProcessOutcome> RunAsync(ProcessRequest request, CancellationToken ct)
        {
            Arguments = request.Arguments;
            await File.WriteAllTextAsync(request.Arguments[2], "video picture", ct);

            return new ProcessOutcome
            {
                ExitCode = 0,
                StandardOutput = output,
                StandardError = "",
            };
        }
    }
}
