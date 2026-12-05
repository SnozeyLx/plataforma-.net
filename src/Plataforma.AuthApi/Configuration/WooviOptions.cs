using Microsoft.Extensions.Options;

namespace Plataforma.AuthApi.Configuration;

/// <summary>
/// Server-side configuration for Pix through Woovi (top-up charges and withdrawal payouts).
/// </summary>
/// <remarks>
/// The AppID is a secret: it only exists in the API environment and is never sent to the browser.
/// Pix stays disabled while <see cref="AppId"/> is empty.
/// </remarks>
public sealed class WooviOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Payments:Woovi";

    /// <summary>Environment name Woovi reports for sandbox events.</summary>
    public const string TestingEnvironment = "TESTING";

    /// <summary>Environment name Woovi reports for production events.</summary>
    public const string ProductionEnvironment = "PRODUCTION";

    /// <summary>Gets or sets the Woovi AppID sent in the <c>Authorization</c> header.</summary>
    public string AppId { get; set; } = string.Empty;

    /// <summary>Gets or sets the Woovi API base URL (sandbox by default).</summary>
    public string BaseUrl { get; set; } = "https://api.woovi-sandbox.com";

    /// <summary>Gets or sets the path used to create Pix charges (top-ups).</summary>
    public string ChargePath { get; set; } = "/api/v1/charge";

    /// <summary>Gets or sets the path used to create Pix payments (withdrawals).</summary>
    public string PaymentPath { get; set; } = "/api/v1/payment";

    /// <summary>Gets or sets the path that publishes the webhook signing public keys.</summary>
    public string WebhookPublicKeysPath { get; set; } = "/api/v1/webhook/public-keys";

    /// <summary>Gets or sets optional pinned PEM public key(s). When set, the published keys are not fetched.</summary>
    public string WebhookPublicKeyPem { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the environment accepted from webhook events (<c>TESTING</c> or <c>PRODUCTION</c>).
    /// Empty disables the check.
    /// </summary>
    public string ExpectedEnvironment { get; set; } = string.Empty;

    /// <summary>Gets or sets how long a top-up Pix charge stays payable, in seconds.</summary>
    public int ChargeExpiresInSeconds { get; set; } = 900;

    /// <summary>Gets or sets the timeout for calls to the Woovi API, in seconds.</summary>
    public int RequestTimeoutSeconds { get; set; } = 15;

    /// <summary>Gets or sets the text shown to the payer in their bank app.</summary>
    public string ChargeComment { get; set; } = "Recarga de carteira na plataforma";

    /// <summary>
    /// Gets or sets whether error responses include the real Woovi failure (HTTP status, Woovi message,
    /// Cloudflare ray id and IP, or the network error). Never includes the AppID. For debugging only.
    /// </summary>
    public bool ExposeProviderErrors { get; set; }

    /// <summary>
    /// Gets or sets how often, in seconds, open top-ups are checked directly at Woovi, so a paid Pix is
    /// credited even when the webhook does not arrive. <c>0</c> disables the check (webhook only).
    /// </summary>
    public int ReconcileIntervalSeconds { get; set; } = 15;

    /// <summary>Gets whether Pix can be used.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(AppId);
}

/// <summary>
/// Validates <see cref="WooviOptions"/> on startup.
/// </summary>
public sealed class WooviOptionsValidator : IValidateOptions<WooviOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, WooviOptions options)
    {
        var failures = new List<string>();

        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttps && !baseUri.IsLoopback))
        {
            failures.Add("Payments:Woovi:BaseUrl must be an absolute HTTPS URL.");
        }

        if (!options.ChargePath.StartsWith('/')
            || !options.PaymentPath.StartsWith('/')
            || !options.WebhookPublicKeysPath.StartsWith('/'))
        {
            failures.Add("Payments:Woovi paths must start with '/'.");
        }

        if (options.ChargeExpiresInSeconds is < 60 or > 86_400)
        {
            failures.Add("Payments:Woovi:ChargeExpiresInSeconds must be between 60 and 86400.");
        }

        if (options.RequestTimeoutSeconds is < 1 or > 100)
        {
            failures.Add("Payments:Woovi:RequestTimeoutSeconds must be between 1 and 100.");
        }

        if (!string.IsNullOrEmpty(options.ExpectedEnvironment)
            && options.ExpectedEnvironment is not (WooviOptions.TestingEnvironment or WooviOptions.ProductionEnvironment))
        {
            failures.Add("Payments:Woovi:ExpectedEnvironment must be empty, TESTING or PRODUCTION.");
        }

        if (options.ReconcileIntervalSeconds is not 0 and (< 5 or > 3600))
        {
            failures.Add("Payments:Woovi:ReconcileIntervalSeconds must be 0 (disabled) or between 5 and 3600.");
        }

        if (string.IsNullOrWhiteSpace(options.ChargeComment) || options.ChargeComment.Length > 140)
        {
            failures.Add("Payments:Woovi:ChargeComment must have between 1 and 140 characters.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
