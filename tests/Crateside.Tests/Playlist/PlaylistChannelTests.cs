using Crateside.Core.Playlist;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace Crateside.Tests.Playlist;

/// <summary>The channel behind the consent is asked for once, and held until the consent changes.</summary>
public sealed class PlaylistChannelTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "crateside-tests",
        Guid.NewGuid().ToString("n")
    );

    private readonly FakeYouTube _youTube = new();
    private readonly ProtectedTokenStore _tokens;
    private readonly PlaylistAuthorizer _authorizer;

    public PlaylistChannelTests()
    {
        _tokens = new(new EphemeralDataProtectionProvider(), Path.Combine(_root, "tokens"));
        _authorizer = new(
            Options.Create(new PlaylistOptions { ClientId = "id", ClientSecret = "secret" }),
            _tokens,
            new PlaylistWriteAccess(TimeProvider.System),
            _youTube
        );
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Task ConsentStored() => _tokens.StoreAsync("crateside", FakeYouTube.Token());

    [Fact]
    public async Task A_second_read_makes_no_request()
    {
        await ConsentStored();

        Assert.Equal(FakeYouTube.Channel, await _authorizer.GetAuthorizedChannelAsync(Token));
        Assert.Equal(FakeYouTube.Channel, await _authorizer.GetAuthorizedChannelAsync(Token));
        Assert.Equal(FakeYouTube.Channel, _authorizer.HeldChannel);
        Assert.Equal(1, _youTube.Requests);
    }

    [Fact]
    public async Task Signing_out_drops_the_held_channel()
    {
        await ConsentStored();
        await _authorizer.GetAuthorizedChannelAsync(Token);

        await _authorizer.SignOutAsync();

        Assert.Null(_authorizer.HeldChannel);
        Assert.Null(await _authorizer.GetAuthorizedChannelAsync(Token));
    }

    [Fact]
    public async Task A_new_consent_drops_the_held_channel()
    {
        await ConsentStored();
        await _authorizer.GetAuthorizedChannelAsync(Token);

        // With a token already stored the broker answers from it, and opens no browser.
        await _authorizer.ConsentAsync(Token);

        Assert.Null(_authorizer.HeldChannel);
        await _authorizer.GetAuthorizedChannelAsync(Token);
        Assert.Equal(2, _youTube.Requests);
    }

    [Fact]
    public async Task A_failed_read_is_asked_again()
    {
        await ConsentStored();
        _youTube.Failures = 1;

        Assert.Null(await _authorizer.GetAuthorizedChannelAsync(Token));
        Assert.Equal(FakeYouTube.Channel, await _authorizer.GetAuthorizedChannelAsync(Token));
        Assert.Equal(2, _youTube.Requests);
    }

    [Fact]
    public async Task A_read_in_flight_across_a_sign_out_is_not_held()
    {
        await ConsentStored();
        var release = new TaskCompletionSource();
        _youTube.Released = release.Task;

        var read = _authorizer.GetAuthorizedChannelAsync(Token);

        while (_youTube.Requests is 0 && !read.IsCompleted)
            await Task.Delay(10, Token);

        await _authorizer.SignOutAsync();
        release.SetResult();
        await read;

        Assert.Null(_authorizer.HeldChannel);
    }
}
