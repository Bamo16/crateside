using Crateside.Core.Naming;
using Crateside.Core.Orchestration.Download;
using Crateside.Core.Orchestration.Loop;

namespace Crateside.Tests.Orchestration.Download;

/// <summary>Every stemforge-cli call that can name a file asks for YouTube Music's English title, whatever StemForge's own setting is.</summary>
public sealed class EnglishNamesTests
{
    private const string Url = "https://www.youtube.com/watch?v=abcdefghijk";

    private sealed class Recording : IProcessRunner
    {
        public List<IReadOnlyList<string>> Calls { get; } = [];

        public Task<ProcessOutcome> RunAsync(ProcessRequest request, CancellationToken ct = default)
        {
            Calls.Add(request.Arguments);

            return Task.FromResult(
                new ProcessOutcome
                {
                    ExitCode = 1,
                    StandardOutput = string.Empty,
                    StandardError = "not run",
                }
            );
        }
    }

    [Fact]
    public async Task A_download_asks_for_the_English_name()
    {
        var runner = new Recording();

        await new DownloadRunner(runner).RunAsync(
            Url,
            "out",
            "flac",
            TestContext.Current.CancellationToken
        );

        Assert.Equal(
            [
                "download",
                Url,
                "--json",
                "--format",
                "flac",
                "--output",
                "out",
                "--metadata-language",
                "en",
            ],
            Assert.Single(runner.Calls)
        );
    }

    [Fact]
    public async Task A_track_named_by_StemForges_own_setting_is_fetched_again_without_forcing_English()
    {
        var file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");

        try
        {
            var names = new ResolvedNameStore(file);
            names.Save(
                "abcdefghijk",
                new ResolvedName { DisplayTitle = "Original", BaseName = "Original" }
            );

            var runner = new Recording();

            await new DownloadRunner(runner, names: names).RunAsync(
                Url,
                "out",
                "flac",
                TestContext.Current.CancellationToken
            );

            Assert.DoesNotContain("--metadata-language", Assert.Single(runner.Calls));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task The_probe_and_the_name_lookup_ask_for_it_too_so_they_predict_the_file()
    {
        var probe = new Recording();
        var name = new Recording();

        await new SourceProbe(probe).ReadAsync(Url, TestContext.Current.CancellationToken);
        await new NameResolver(name).ResolveAsync(Url, TestContext.Current.CancellationToken);

        string[] expected =
        [
            "download",
            Url,
            "--list-formats",
            "--json",
            "--metadata-language",
            "en",
        ];

        Assert.Equal(expected, Assert.Single(probe.Calls));
        Assert.Equal(expected, Assert.Single(name.Calls));
    }
}
