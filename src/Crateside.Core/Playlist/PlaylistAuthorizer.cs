using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Services;
using Google.Apis.YouTube.v3;
using Microsoft.Extensions.Options;

namespace Crateside.Core.Playlist;

/// <summary>
/// Holds the OAuth credential that authorizes playlist deletions. A lapsed token is an ordinary
/// state: it expires about weekly for an unapproved app.
/// </summary>
public sealed class PlaylistAuthorizer(
    IOptions<PlaylistOptions> options,
    ProtectedTokenStore tokenStore,
    PlaylistWriteAccess access,
    Google.Apis.Http.IHttpClientFactory? http = null
)
{
    /// <summary>The narrowest scope that permits <c>playlistItems.delete</c>.</summary>
    private static readonly string[] Scopes = [YouTubeService.Scope.Youtube];

    private const string UserKey = "crateside";

    private readonly PlaylistOptions _options = options.Value;
    private readonly Lock _channelGate = new();

    /// <summary>Counts the times the held channel was dropped, so a request in flight across one keeps nothing.</summary>
    private int _consentChanges;

    /// <summary>Whether an OAuth client is configured at all.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_options.ClientId)
        && !string.IsNullOrWhiteSpace(_options.ClientSecret);

    /// <summary>Whether consent has ever been given and a token stored.</summary>
    public bool HasStoredToken => tokenStore.HasStoredToken;

    /// <summary>Whether consent is currently held. False is an ordinary state, not an error.</summary>
    public bool IsAuthorized => IsConfigured && HasStoredToken;

    /// <summary>Whether writing still works, and what happened when it last did not.</summary>
    public PlaylistWriteAccess WriteAccess => access;

    /// <summary>
    /// The stored credential, refreshed if needed, or null when there is none or it cannot be.
    /// Never prompts: that is <see cref="ConsentAsync"/>.
    /// </summary>
    public async Task<UserCredential?> GetCredentialAsync(CancellationToken ct = default)
    {
        if (!IsConfigured || !HasStoredToken)
            return null;

        try
        {
            var flow = new GoogleAuthorizationCodeFlow(
                new GoogleAuthorizationCodeFlow.Initializer
                {
                    ClientSecrets = ClientSecrets,
                    Scopes = Scopes,
                    DataStore = tokenStore,
                }
            );

            if (await flow.LoadTokenAsync(UserKey, ct) is not { } token)
                return null;

            var credential = new UserCredential(flow, UserKey, token);

            if (credential.Token.IsStale)
                await credential.RefreshTokenAsync(ct);

            access.Works();

            return credential;
        }
        catch (Exception ex)
        {
            // A revoked or expired refresh token throws here. It still reads as "no credential"
            // to every caller — but it is not the same as never having consented, and collapsing
            // the two is what made the lapse silent (#34).
            access.Lapsed(ex.Message);

            return null;
        }
    }

    /// <summary>
    /// Runs the interactive consent flow, opening a browser. Only ever called from an explicit
    /// user action.
    /// </summary>
    public async Task<UserCredential> ConsentAsync(CancellationToken ct = default)
    {
        if (!IsConfigured)
            throw new PlaylistUnavailableException("No OAuth client is configured.");

        ForgetChannel();

        try
        {
            return await GoogleWebAuthorizationBroker.AuthorizeAsync(
                ClientSecrets,
                Scopes,
                UserKey,
                ct,
                tokenStore
            );
        }
        finally
        {
            ForgetChannel();
        }
    }

    /// <summary>Forgets the stored token, so the next write needs fresh consent.</summary>
    public async Task SignOutAsync()
    {
        await tokenStore.ClearAsync();
        ForgetChannel();
    }

    /// <summary>The channel as last read from YouTube since consent last changed, or null.</summary>
    public string? HeldChannel { get; private set; }

    /// <summary>
    /// The YouTube channel the stored token belongs to, or null if unknown — the wrong one fails
    /// deletes as a bare 403. Costs 1 quota unit the first time; the answer is then held until
    /// sign-out or a new consent. A failed read is not held.
    /// </summary>
    public async Task<string?> GetAuthorizedChannelAsync(CancellationToken ct = default)
    {
        var asked = Volatile.Read(ref _consentChanges);

        // Checked even when the channel is held, so a lapsed token is still noticed (#34).
        if (await GetCredentialAsync(ct) is not { } credential)
            return null;

        if (HeldChannel is { } held)
            return held;

        try
        {
            using var service = new YouTubeService(
                new BaseClientService.Initializer
                {
                    ApplicationName = "crateside",
                    HttpClientInitializer = credential,
                    HttpClientFactory = http,
                }
            );

            var request = service.Channels.List("snippet");
            request.Mine = true;

            var response = await request.ExecuteAsync(ct);

            var title = response.Items?.FirstOrDefault()?.Snippet?.Title;

            lock (_channelGate)
                if (asked == _consentChanges)
                    HeldChannel = title;

            return title;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void ForgetChannel()
    {
        lock (_channelGate)
        {
            _consentChanges++;
            HeldChannel = null;
        }
    }

    private ClientSecrets ClientSecrets =>
        new() { ClientId = _options.ClientId, ClientSecret = _options.ClientSecret };
}
