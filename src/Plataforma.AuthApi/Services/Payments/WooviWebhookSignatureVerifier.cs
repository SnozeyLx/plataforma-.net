using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.AuthApi.Configuration;

namespace Plataforma.AuthApi.Services.Payments;

/// <summary>Result of checking a webhook signature.</summary>
public enum WebhookSignatureStatus
{
    /// <summary>The signature matches a trusted Woovi key.</summary>
    Valid,

    /// <summary>The request has no signature header.</summary>
    Missing,

    /// <summary>The signature does not match any trusted key.</summary>
    Invalid,

    /// <summary>No trusted key could be obtained; the sender should retry later.</summary>
    KeysUnavailable
}

/// <summary>Supplies the PEM public keys Woovi uses to sign webhooks.</summary>
public interface IWooviWebhookKeyProvider
{
    /// <summary>
    /// Gets the trusted keys. <paramref name="forceRefresh"/> asks for a fresh copy (key rotation), subject to throttling.
    /// </summary>
    Task<IReadOnlyList<string>> GetKeysAsync(bool forceRefresh, CancellationToken cancellationToken);
}

/// <summary>Verifies the <c>x-webhook-signature</c> header sent by Woovi.</summary>
public interface IWooviWebhookSignatureVerifier
{
    /// <summary>Checks a base64 RSA-SHA256 signature over the raw request body.</summary>
    Task<WebhookSignatureStatus> VerifyAsync(ReadOnlyMemory<byte> rawBody, string? signatureHeader, CancellationToken cancellationToken);
}

/// <inheritdoc />
public sealed class WooviWebhookSignatureVerifier(
    IWooviWebhookKeyProvider keyProvider,
    ILogger<WooviWebhookSignatureVerifier> logger) : IWooviWebhookSignatureVerifier
{
    /// <summary>Name of the header carrying the signature.</summary>
    public const string SignatureHeaderName = "x-webhook-signature";

    /// <inheritdoc />
    public async Task<WebhookSignatureStatus> VerifyAsync(
        ReadOnlyMemory<byte> rawBody,
        string? signatureHeader,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader))
        {
            return WebhookSignatureStatus.Missing;
        }

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(signatureHeader.Trim());
        }
        catch (FormatException)
        {
            return WebhookSignatureStatus.Invalid;
        }

        IReadOnlyList<string> keys;
        try
        {
            keys = await keyProvider.GetKeysAsync(forceRefresh: false, cancellationToken);
        }
        catch (WooviApiException exception)
        {
            logger.LogError(exception, "Woovi webhook public keys are unavailable.");
            return WebhookSignatureStatus.KeysUnavailable;
        }

        if (Matches(keys, rawBody.Span, signature))
        {
            return WebhookSignatureStatus.Valid;
        }

        // Woovi may have rotated its key: try once more with a fresh list (the provider throttles refreshes).
        try
        {
            var refreshed = await keyProvider.GetKeysAsync(forceRefresh: true, cancellationToken);
            if (!ReferenceEquals(refreshed, keys) && Matches(refreshed, rawBody.Span, signature))
            {
                return WebhookSignatureStatus.Valid;
            }
        }
        catch (WooviApiException exception)
        {
            logger.LogWarning(exception, "Could not refresh Woovi webhook public keys.");
        }

        return WebhookSignatureStatus.Invalid;
    }

    private bool Matches(IReadOnlyList<string> pemKeys, ReadOnlySpan<byte> body, byte[] signature)
    {
        foreach (var pem in pemKeys)
        {
            using var rsa = RSA.Create();
            try
            {
                rsa.ImportFromPem(pem);
            }
            catch (ArgumentException exception)
            {
                logger.LogError(exception, "A configured Woovi webhook public key is not valid PEM.");
                continue;
            }

            if (rsa.VerifyData(body, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Fetches and caches Woovi's published webhook public keys, or returns pinned keys from configuration.
/// </summary>
public sealed class WooviWebhookKeyProvider(
    IHttpClientFactory httpClientFactory,
    IOptions<WooviOptions> configuredOptions,
    TimeProvider timeProvider,
    ILogger<WooviWebhookKeyProvider> logger) : IWooviWebhookKeyProvider, IDisposable
{
    /// <summary>Named HTTP client used to download the keys.</summary>
    public const string HttpClientName = "WooviWebhookKeys";

    private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan MinimumForcedRefreshInterval = TimeSpan.FromMinutes(1);

    private readonly WooviOptions options = configuredOptions.Value;
    private readonly SemaphoreSlim refreshLock = new(1, 1);
    private IReadOnlyList<string>? pinnedKeys;
    private IReadOnlyList<string>? cachedKeys;
    private DateTimeOffset cachedAt;

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetKeysAsync(bool forceRefresh, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(options.WebhookPublicKeyPem))
        {
            return pinnedKeys ??= SplitPemBlocks(options.WebhookPublicKeyPem);
        }

        if (!NeedsRefresh(forceRefresh))
        {
            return cachedKeys!;
        }

        await refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (!NeedsRefresh(forceRefresh))
            {
                return cachedKeys!;
            }

            try
            {
                var keys = await DownloadKeysAsync(cancellationToken);
                cachedKeys = keys;
                cachedAt = timeProvider.GetUtcNow();
                return keys;
            }
            catch (WooviApiException) when (cachedKeys is not null)
            {
                // Recommended by Woovi: keep using the last known keys instead of rejecting webhooks.
                logger.LogWarning("Keeping cached Woovi webhook keys after a failed refresh.");
                cachedAt = timeProvider.GetUtcNow() - CacheLifetime + MinimumForcedRefreshInterval;
                return cachedKeys;
            }
        }
        finally
        {
            refreshLock.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => refreshLock.Dispose();

    /// <summary>
    /// Reads <c>{ "public_keys": [ { "key": "-----BEGIN PUBLIC KEY-----..." } ] }</c>. Every listed key is trusted (rotation).
    /// </summary>
    internal static IReadOnlyList<string> ParsePublicKeys(JsonElement root)
    {
        if (!root.TryGetProperty("public_keys", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return list.EnumerateArray()
            .Select(entry => WooviClient.GetString(entry, "key"))
            .Where(pem => pem is not null && pem.Contains("BEGIN PUBLIC KEY", StringComparison.Ordinal))
            .Select(pem => pem!)
            .ToArray();
    }

    private bool NeedsRefresh(bool forceRefresh)
    {
        if (cachedKeys is null)
        {
            return true;
        }

        var age = timeProvider.GetUtcNow() - cachedAt;
        return forceRefresh ? age >= MinimumForcedRefreshInterval : age >= CacheLifetime;
    }

    private async Task<IReadOnlyList<string>> DownloadKeysAsync(CancellationToken cancellationToken)
    {
        var uri = new Uri(new Uri(options.BaseUrl.TrimEnd('/') + "/"), options.WebhookPublicKeysPath.TrimStart('/'));
        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var response = await client.GetAsync(uri, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new WooviApiException("Woovi public keys request failed.", (int)response.StatusCode);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var keys = ParsePublicKeys(document.RootElement);
            if (keys.Count == 0)
            {
                throw new WooviApiException("Woovi published no webhook public keys.");
            }

            logger.LogInformation("Loaded {KeyCount} Woovi webhook public key(s).", keys.Count);
            return keys;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new WooviApiException("Woovi public keys could not be downloaded.", innerException: exception);
        }
    }

    private static IReadOnlyList<string> SplitPemBlocks(string pemText)
    {
        const string end = "-----END PUBLIC KEY-----";
        return pemText.Replace("\\n", "\n", StringComparison.Ordinal)
            .Split(end, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(block => block.Contains("BEGIN PUBLIC KEY", StringComparison.Ordinal))
            .Select(block => block + "\n" + end)
            .ToArray();
    }
}
