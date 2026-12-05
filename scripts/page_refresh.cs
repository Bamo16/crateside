// Looks brief 31's verdicts' pages up again, Hooktheory contributors included (#214).
//
//     dotnet run scripts/page_refresh.cs -- TARGETS.json OUT.jsonl
//
// TARGETS.json is what `scripts/verdict_basis.py --targets` writes. Each track's pages are appended
// to OUT.jsonl as one line; a run that stops resumes where it left off. One request a second to each
// host; it stops at the first site that cannot be reached or answers 403, 429 or a server error.
// Writes nothing else: no run, no verdict, no working set.
#:project ../src/Crateside.Core/Crateside.Core.csproj
// The app runs without AOT, and Hooktheory's page reader relies on that.
#:property PublishAot=false

using Crateside.Core;
using Crateside.Core.Orchestration.Verdict;

if (args is not [var targetsPath, var outPath])
{
    Console.Error.WriteLine("usage: dotnet run scripts/page_refresh.cs -- TARGETS.json OUT.jsonl");

    return 2;
}

var spacing = new HostSpacing(TimeProvider.System, TimeSpan.FromSeconds(1))
{
    InnerHandler = new HttpClientHandler(),
};
using var client = new HttpClient(spacing) { Timeout = TimeSpan.FromSeconds(15) };
client.DefaultRequestHeaders.UserAgent.ParseAdd(CratesideHttp.UserAgent);

var targets = PageRefresh.ReadTargets(targetsPath);
var refresh = new PageRefresh(new SourcePages(new OneClient(client)), spacing, TimeProvider.System);
var outcome = await refresh.RunAsync(targets, outPath);

switch (outcome)
{
    case PageRefreshOutcome.Finished(var refreshed):
        Console.WriteLine($"refreshed {refreshed} of {targets.Count}");

        return 0;
    case PageRefreshOutcome.Stopped(var refreshed, var trackKey, var error):
        Console.Error.WriteLine($"stopped at {trackKey} after {refreshed}: {error}");

        return 1;
    default:
        return 3;
}

internal sealed class OneClient(HttpClient client) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => client;
}
