using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.AuthApi.Configuration;

namespace Plataforma.AuthApi.Services.Payments;

/// <summary>Request to create a dynamic Pix charge (wallet top-up).</summary>
public sealed record WooviCreateChargeRequest(string CorrelationId, int ValueCents, string Comment, int ExpiresInSeconds);

/// <summary>Charge data returned by Woovi.</summary>
public sealed record WooviCharge(
    string CorrelationId,
    string? GlobalId,
    string? Status,
    int ValueCents,
    string? BrCode,
    string? QrCodeImageUrl,
    string? PaymentLinkUrl,
    DateTimeOffset? ExpiresAt);

/// <summary>Current state of a charge, as Woovi reports it when queried (<c>ACTIVE</c>, <c>COMPLETED</c> or <c>EXPIRED</c>).</summary>
public sealed record WooviChargeState(string CorrelationId, string? Status, int ValueCents, string? TransactionId);

/// <summary>Request to pay a Pix key (wallet withdrawal).</summary>
/// <param name="AutoApprove">
/// <c>true</c>: Woovi sends the Pix at once. <c>false</c>: the payment waits for approval in the Woovi panel.
/// </param>
public sealed record WooviCreatePaymentRequest(
    string CorrelationId,
    int ValueCents,
    string PixKey,
    string PixKeyType,
    string Comment,
    bool AutoApprove = true);

/// <summary>Payment data returned by Woovi.</summary>
public sealed record WooviPayment(string CorrelationId, string? Status, int ValueCents);

/// <summary>
/// Raised when a Woovi call fails.
/// </summary>
/// <remarks>
/// <see cref="StatusCode"/> is set when Woovi answered with an error: the operation was refused.
/// It is <c>null</c> when Woovi was unreachable or timed out: the outcome is unknown.
/// </remarks>
public sealed class WooviApiException(
    string message,
    int? statusCode = null,
    Exception? innerException = null,
    string? diagnostic = null)
    : Exception(message, innerException)
{
    /// <summary>Gets the HTTP status returned by Woovi, or <c>null</c> when there was no answer.</summary>
    public int? StatusCode { get; } = statusCode;

    /// <summary>
    /// Gets a short, secret-free description of the failure (status, Woovi message, Cloudflare ray id, network error),
    /// shown to callers only when <c>Payments:Woovi:ExposeProviderErrors</c> is on.
    /// </summary>
    public string Diagnostic { get; } = diagnostic ?? message;

    /// <summary>Gets whether Woovi explicitly refused the request (so nothing was executed).</summary>
    public bool IsDefiniteRejection => StatusCode is >= 400;
}

/// <summary>
/// Calls the Woovi payments API.
/// </summary>
public interface IWooviClient
{
    /// <summary>Creates a dynamic Pix charge.</summary>
    Task<WooviCharge> CreateChargeAsync(WooviCreateChargeRequest request, CancellationToken cancellationToken);

    /// <summary>Reads the current state of a charge by its correlation ID. Returns <c>null</c> when Woovi does not know it.</summary>
    Task<WooviChargeState?> GetChargeAsync(string correlationId, CancellationToken cancellationToken);

    /// <summary>Creates a Pix payment to a key (auto-approved or pending in the Woovi panel). Confirmation arrives by webhook.</summary>
    Task<WooviPayment> CreatePaymentAsync(WooviCreatePaymentRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc />
public sealed class WooviClient(
    HttpClient httpClient,
    IOptions<WooviOptions> configuredOptions,
    ILogger<WooviClient> logger) : IWooviClient
{
    private readonly WooviOptions options = configuredOptions.Value;

    /// <inheritdoc />
    public async Task<WooviCharge> CreateChargeAsync(WooviCreateChargeRequest request, CancellationToken cancellationToken)
    {
        var body = await SendAsync(
            HttpMethod.Post,
            options.ChargePath,
            new
            {
                correlationID = request.CorrelationId,
                value = request.ValueCents,
                comment = request.Comment,
                expiresIn = request.ExpiresInSeconds
            },
            request.CorrelationId,
            cancellationToken);

        var charge = ParseCharge(body)
            ?? throw new WooviApiException("Woovi returned an unreadable charge.");

        // Defensive: never show the player a charge that is not exactly the one requested.
        if (!string.Equals(charge.CorrelationId, request.CorrelationId, StringComparison.Ordinal)
            || charge.ValueCents != request.ValueCents)
        {
            logger.LogError(
                "Woovi returned charge {ReturnedCorrelationId}/{ReturnedValue} for {CorrelationId}/{Value}.",
                charge.CorrelationId,
                charge.ValueCents,
                request.CorrelationId,
                request.ValueCents);
            throw new WooviApiException("Woovi returned a charge that does not match the request.");
        }

        if (string.IsNullOrWhiteSpace(charge.BrCode))
        {
            throw new WooviApiException("Woovi returned a charge without a Pix payload.");
        }

        return charge;
    }

    /// <inheritdoc />
    public async Task<WooviChargeState?> GetChargeAsync(string correlationId, CancellationToken cancellationToken)
    {
        string body;
        try
        {
            body = await SendAsync(
                HttpMethod.Get,
                $"{options.ChargePath.TrimEnd('/')}/{Uri.EscapeDataString(correlationId)}",
                payload: null,
                correlationId,
                cancellationToken);
        }
        catch (WooviApiException exception) when (exception.StatusCode == 404)
        {
            return null;
        }

        return ParseChargeState(body)
            ?? throw new WooviApiException("Woovi returned an unreadable charge.");
    }

    /// <inheritdoc />
    public async Task<WooviPayment> CreatePaymentAsync(WooviCreatePaymentRequest request, CancellationToken cancellationToken)
    {
        var body = await SendAsync(
            HttpMethod.Post,
            options.PaymentPath,
            new
            {
                value = request.ValueCents,
                destinationAlias = request.PixKey,
                destinationAliasType = request.PixKeyType,
                correlationID = request.CorrelationId,
                comment = request.Comment,
                autoApprove = request.AutoApprove
            },
            request.CorrelationId,
            cancellationToken);

        // The payment was accepted (2xx). If the body is odd, the outcome is still "sent": the webhook settles it.
        return ParsePayment(body) ?? new WooviPayment(request.CorrelationId, null, request.ValueCents);
    }

    /// <summary>
    /// Reads a charge from <c>{ "charge": { ... } }</c> or a bare charge object.
    /// </summary>
    internal static WooviCharge? ParseCharge(string json)
    {
        using var document = TryParse(json);
        if (document is null)
        {
            return null;
        }

        var root = document.RootElement;
        var charge = root.TryGetProperty("charge", out var nested) && nested.ValueKind == JsonValueKind.Object ? nested : root;
        var correlationId = GetString(charge, "correlationID") ?? GetString(root, "correlationID");
        var value = GetInt(charge, "value");
        if (correlationId is null || value is null)
        {
            return null;
        }

        var brCode = GetString(charge, "brCode") ?? GetString(root, "brCode");
        if (brCode is null
            && GetObject(charge, "paymentMethods") is { } methods
            && GetObject(methods, "pix") is { } pix)
        {
            brCode = GetString(pix, "brCode");
        }

        return new WooviCharge(
            correlationId,
            GetString(charge, "globalID"),
            GetString(charge, "status"),
            value.Value,
            brCode,
            GetString(charge, "qrCodeImage"),
            GetString(charge, "paymentLinkUrl"),
            GetString(charge, "expiresDate") is { } text
                && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var expires)
                ? expires
                : null);
    }

    /// <summary>
    /// Reads a charge's state from <c>{ "charge": { ... } }</c> or a bare charge object.
    /// </summary>
    internal static WooviChargeState? ParseChargeState(string json)
    {
        using var document = TryParse(json);
        if (document is null)
        {
            return null;
        }

        var root = document.RootElement;
        var charge = root.TryGetProperty("charge", out var nested) && nested.ValueKind == JsonValueKind.Object ? nested : root;
        var correlationId = GetString(charge, "correlationID");
        var value = GetInt(charge, "value");
        return correlationId is null || value is null
            ? null
            : new WooviChargeState(correlationId, GetString(charge, "status"), value.Value, GetString(charge, "transactionID"));
    }

    /// <summary>
    /// Reads a payment from <c>{ "payment": { ... } }</c>.
    /// </summary>
    internal static WooviPayment? ParsePayment(string json)
    {
        using var document = TryParse(json);
        if (document is null || GetObject(document.RootElement, "payment") is not { } payment)
        {
            return null;
        }

        var correlationId = GetString(payment, "correlationID");
        var value = GetInt(payment, "value");
        return correlationId is null || value is null
            ? null
            : new WooviPayment(correlationId, GetString(payment, "status"), value.Value);
    }

    internal static string? GetString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(propertyName, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// Reads an integer that Woovi may send as a JSON number or a numeric string.
    /// </summary>
    internal static int? GetInt(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt32(out var number) => number,
            JsonValueKind.String when int.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null
        };
    }

    internal static JsonElement? GetObject(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(propertyName, out var value)
        && value.ValueKind == JsonValueKind.Object
            ? value
            : null;

    private async Task<string> SendAsync(HttpMethod method, string path, object? payload, string correlationId, CancellationToken cancellationToken)
    {
        if (!options.IsConfigured)
        {
            throw new WooviApiException("Woovi AppID is not configured.", statusCode: 503);
        }

        using var message = new HttpRequestMessage(
            method,
            new Uri(new Uri(options.BaseUrl.TrimEnd('/') + "/"), path.TrimStart('/')));
        // Woovi expects the raw AppID, without a scheme such as "Bearer".
        message.Headers.TryAddWithoutValidation("Authorization", options.AppId);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (payload is not null)
        {
            message.Content = JsonContent.Create(payload);
        }

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(message, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Woovi request to {Path} failed for {CorrelationId}.", path, correlationId);
            throw new WooviApiException(
                "Woovi API is unreachable.",
                innerException: exception,
                diagnostic: DescribeNetworkFailure(path, exception));
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Woovi rejected {Path} for {CorrelationId} with HTTP {StatusCode}: {Body}",
                    path,
                    correlationId,
                    (int)response.StatusCode,
                    body.Length <= 500 ? body : body[..500]);
                throw new WooviApiException(
                    $"Woovi rejected the request ({(int)response.StatusCode}).",
                    (int)response.StatusCode,
                    diagnostic: DescribeRejection(path, (int)response.StatusCode, body));
            }

            return body;
        }
    }

    /// <summary>Summarizes a Woovi error answer with only non-secret fields.</summary>
    internal static string DescribeRejection(string path, int statusCode, string body)
    {
        var parts = new List<string> { $"Woovi HTTP {statusCode} em {path}" };
        using var document = TryParse(body);
        if (document is not null)
        {
            var root = document.RootElement;
            foreach (var field in new[] { "error", "message", "ray_id", "ip_address" })
            {
                var value = GetString(root, field);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    parts.Add($"{field}: {Truncate(value, 200)}");
                }
            }
        }
        else if (!string.IsNullOrWhiteSpace(body))
        {
            // Non-JSON answers are usually an HTML page from a proxy (Cloudflare); its title is enough.
            var title = System.Text.RegularExpressions.Regex.Match(body, "<title>(.*?)</title>", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
            parts.Add(title.Success ? $"página: {Truncate(title.Groups[1].Value.Trim(), 200)}" : "resposta não-JSON");
        }

        return string.Join(" | ", parts);
    }

    /// <summary>Summarizes a network failure (DNS, TLS, timeout, connection reset).</summary>
    internal static string DescribeNetworkFailure(string path, Exception exception)
    {
        if (exception is TaskCanceledException)
        {
            return $"Woovi sem resposta em {path}: tempo esgotado";
        }

        var innermost = exception;
        while (innermost.InnerException is not null)
        {
            innermost = innermost.InnerException;
        }

        var socketError = innermost is System.Net.Sockets.SocketException socket ? $" ({socket.SocketErrorCode})" : string.Empty;
        return $"Falha de rede ao chamar a Woovi em {path}: {innermost.GetType().Name}{socketError}: {Truncate(innermost.Message, 200)}";
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max] + "…";

    private static JsonDocument? TryParse(string json)
    {
        try
        {
            var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }

            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
