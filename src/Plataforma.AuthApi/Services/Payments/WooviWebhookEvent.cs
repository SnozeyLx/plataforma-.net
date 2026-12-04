using System.Text.Json;

namespace Plataforma.AuthApi.Services.Payments;

/// <summary>
/// The fields of a Woovi webhook that wallet processing needs. Payer and recipient personal data are not read.
/// </summary>
/// <param name="EventType">Woovi event name.</param>
/// <param name="Environment">Reported environment (<c>TESTING</c>/<c>PRODUCTION</c>).</param>
/// <param name="ChargeCorrelationId">Our deposit id, for charge events.</param>
/// <param name="ChargeStatus">Charge status (ACTIVE, COMPLETED, EXPIRED).</param>
/// <param name="ChargeValueCents">Charge value.</param>
/// <param name="PixValueCents">Amount actually received, for charge payments.</param>
/// <param name="TransactionId">Provider transaction / end-to-end id.</param>
/// <param name="RefundCorrelationId">Refund identifier, for refund events.</param>
/// <param name="RefundValueCents">Refunded amount, when present.</param>
/// <param name="PaymentCorrelationId">Our withdrawal id, for payout (movement) events.</param>
/// <param name="PaymentValueCents">Payout value.</param>
/// <param name="FailureReason">Why a payout failed, when reported.</param>
/// <param name="IsTestPing">Whether this is the registration test request.</param>
public sealed record WooviWebhookEvent(
    string EventType,
    string? Environment,
    string? ChargeCorrelationId,
    string? ChargeStatus,
    int? ChargeValueCents,
    int? PixValueCents,
    string? TransactionId,
    string? RefundCorrelationId,
    int? RefundValueCents,
    string? PaymentCorrelationId,
    int? PaymentValueCents,
    string? FailureReason,
    bool IsTestPing)
{
    /// <summary>Charge fully paid.</summary>
    public const string ChargeCompleted = "OPENPIX:CHARGE_COMPLETED";

    /// <summary>Charge paid by someone other than the charge customer (no customer is sent, so treated as paid).</summary>
    public const string ChargeCompletedNotSameCustomer = "OPENPIX:CHARGE_COMPLETED_NOT_SAME_CUSTOMER_PAYER";

    /// <summary>Charge expired without payment.</summary>
    public const string ChargeExpired = "OPENPIX:CHARGE_EXPIRED";

    /// <summary>Refund of a charge sent to the payer was confirmed.</summary>
    public const string RefundSentConfirmed = "PIX_TRANSACTION_REFUND_SENT_CONFIRMED";

    /// <summary>Legacy refund event (deprecated by Woovi, still handled).</summary>
    public const string LegacyRefundReceived = "OPENPIX:TRANSACTION_REFUND_RECEIVED";

    /// <summary>A payout (withdrawal) was confirmed by the bank.</summary>
    public const string MovementConfirmed = "OPENPIX:MOVEMENT_CONFIRMED";

    /// <summary>A payout failed during bank processing.</summary>
    public const string MovementFailed = "OPENPIX:MOVEMENT_FAILED";

    /// <summary>A pending payout was removed.</summary>
    public const string MovementRemoved = "OPENPIX:MOVEMENT_REMOVED";

    /// <summary>
    /// Parses a webhook body. Returns <c>null</c> when it is not a JSON object with an event type.
    /// </summary>
    public static WooviWebhookEvent? Parse(ReadOnlySpan<byte> body)
    {
        JsonDocument document;
        try
        {
            var reader = new Utf8JsonReader(body);
            if (!JsonDocument.TryParseValue(ref reader, out var parsed))
            {
                return null;
            }

            document = parsed!;
        }
        catch (JsonException)
        {
            return null;
        }

        // Some Woovi deliveries (e.g. the webhook registration test) arrive double-encoded:
        // a JSON string whose content is the event object. Unwrap it once. The signature is
        // always checked against the raw bytes, so this only changes how the payload is read.
        if (document.RootElement.ValueKind == JsonValueKind.String)
        {
            var inner = document.RootElement.GetString();
            document.Dispose();
            if (string.IsNullOrWhiteSpace(inner))
            {
                return null;
            }

            try
            {
                document = JsonDocument.Parse(inner);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var eventType = WooviClient.GetString(root, "event") ?? WooviClient.GetString(root, "evento");
            if (string.IsNullOrWhiteSpace(eventType))
            {
                return null;
            }

            var charge = WooviClient.GetObject(root, "charge");
            var pix = WooviClient.GetObject(root, "pix");
            var refund = WooviClient.GetObject(root, "refund");
            var payment = WooviClient.GetObject(root, "payment");
            var transaction = WooviClient.GetObject(root, "transaction");
            var error = WooviClient.GetObject(root, "error");
            var account = WooviClient.GetObject(root, "account");

            string? Read(JsonElement? element, string name) => element is { } e ? WooviClient.GetString(e, name) : null;
            int? ReadInt(JsonElement? element, string name) => element is { } e ? WooviClient.GetInt(e, name) : null;

            return new WooviWebhookEvent(
                EventType: eventType.Trim(),
                Environment: Read(account, "environment"),
                ChargeCorrelationId: Read(charge, "correlationID"),
                ChargeStatus: Read(charge, "status"),
                ChargeValueCents: ReadInt(charge, "value"),
                PixValueCents: ReadInt(pix, "value"),
                TransactionId: Read(pix, "transactionID") ?? Read(pix, "endToEndId")
                    ?? Read(transaction, "endToEndId") ?? Read(charge, "transactionID"),
                RefundCorrelationId: Read(refund, "correlationID") ?? Read(refund, "endToEndId"),
                RefundValueCents: ReadInt(refund, "value"),
                PaymentCorrelationId: Read(payment, "correlationID"),
                PaymentValueCents: ReadInt(payment, "value"),
                FailureReason: Read(error, "description") ?? Read(transaction, "providerRejectedReason"),
                // Woovi sends { "data_criacao": "...", "event": "..." } when a webhook is registered.
                IsTestPing: root.TryGetProperty("data_criacao", out _) && charge is null && pix is null && payment is null);
        }
    }
}
