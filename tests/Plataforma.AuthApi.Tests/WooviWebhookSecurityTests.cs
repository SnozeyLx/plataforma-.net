using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Plataforma.AuthApi.Configuration;
using Plataforma.AuthApi.Services.Payments;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace Plataforma.AuthApi.Tests;

[TestClass]
public sealed class WooviWebhookSecurityTests
{
    private static readonly byte[] Body = Encoding.UTF8.GetBytes(
        """{"event":"OPENPIX:CHARGE_COMPLETED","charge":{"correlationID":"abc","value":5000,"status":"COMPLETED"}}""");

    [TestMethod]
    public async Task ValidSignature_IsAccepted()
    {
        using var key = RSA.Create(2048);
        Assert.AreEqual(WebhookSignatureStatus.Valid, await Verifier(new FakeKeyProvider(Pem(key))).VerifyAsync(Body, Sign(key, Body), default));
    }

    [TestMethod]
    public async Task TamperedBody_IsRejected()
    {
        using var key = RSA.Create(2048);
        var signature = Sign(key, Body);
        var tampered = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Body).Replace("5000", "500000"));

        Assert.AreEqual(WebhookSignatureStatus.Invalid, await Verifier(new FakeKeyProvider(Pem(key))).VerifyAsync(tampered, signature, default));
    }

    [TestMethod]
    public async Task SignatureFromAnotherKey_IsRejected()
    {
        using var trusted = RSA.Create(2048);
        using var attacker = RSA.Create(2048);

        Assert.AreEqual(WebhookSignatureStatus.Invalid, await Verifier(new FakeKeyProvider(Pem(trusted))).VerifyAsync(Body, Sign(attacker, Body), default));
    }

    [TestMethod]
    public async Task MissingOrMalformedSignature_IsRejected()
    {
        using var key = RSA.Create(2048);
        var verifier = Verifier(new FakeKeyProvider(Pem(key)));

        Assert.AreEqual(WebhookSignatureStatus.Missing, await verifier.VerifyAsync(Body, null, default));
        Assert.AreEqual(WebhookSignatureStatus.Invalid, await verifier.VerifyAsync(Body, "not base64!", default));
    }

    [TestMethod]
    public async Task RotatedKey_IsPickedUpOnRefresh()
    {
        using var oldKey = RSA.Create(2048);
        using var newKey = RSA.Create(2048);
        var provider = new FakeKeyProvider(Pem(oldKey)) { RefreshedKeys = [Pem(newKey)] };

        Assert.AreEqual(WebhookSignatureStatus.Valid, await Verifier(provider).VerifyAsync(Body, Sign(newKey, Body), default));
        Assert.AreEqual(1, provider.ForcedRefreshes);
    }

    [TestMethod]
    public async Task UnavailableKeys_AskWooviToRetry()
    {
        var status = await Verifier(new FakeKeyProvider { Unavailable = true }).VerifyAsync(Body, Convert.ToBase64String([1, 2]), default);

        Assert.AreEqual(WebhookSignatureStatus.KeysUnavailable, status);
    }

    [TestMethod]
    public async Task PinnedPem_SupportsSeveralKeysAndEscapedNewlines()
    {
        using var first = RSA.Create(2048);
        using var second = RSA.Create(2048);
        var provider = new WooviWebhookKeyProvider(
            new NoHttpClientFactory(),
            OptionsFactory.Create(new WooviOptions { AppId = "x", WebhookPublicKeyPem = (Pem(first) + "\n" + Pem(second)).Replace("\n", "\\n") }),
            TimeProvider.System,
            NullLogger<WooviWebhookKeyProvider>.Instance);

        Assert.HasCount(2, await provider.GetKeysAsync(false, default));
        Assert.AreEqual(WebhookSignatureStatus.Valid, await Verifier(provider).VerifyAsync(Body, Sign(second, Body), default));
    }

    [TestMethod]
    public void PublishedKeyList_IsParsed()
    {
        using var key = RSA.Create(2048);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            public_keys = new object[] { new { key = Pem(key), is_current = true }, new { key = "lixo" } }
        }));

        Assert.HasCount(1, WooviWebhookKeyProvider.ParsePublicKeys(document.RootElement));
    }

    [TestMethod]
    public void ChargeCompletedPayload_IsParsedWithoutPayerData()
    {
        var parsed = Parse("""
            {"event":"OPENPIX:CHARGE_COMPLETED",
             "charge":{"status":"COMPLETED","value":"5000","correlationID":"dep-1"},
             "pix":{"value":5000,"transactionID":"pix-tx","payer":{"name":"Fulano","taxID":{"taxID":"00000000000"}}},
             "account":{"environment":"TESTING"}}
            """);

        Assert.AreEqual("dep-1", parsed.ChargeCorrelationId);
        Assert.AreEqual(5000, parsed.ChargeValueCents);
        Assert.AreEqual(5000, parsed.PixValueCents);
        Assert.AreEqual("pix-tx", parsed.TransactionId);
        Assert.AreEqual("TESTING", parsed.Environment);
    }

    [TestMethod]
    public void OfficialPayoutPayloads_AreParsed()
    {
        // Shapes from developers.woovi.com (webhook payment payload examples).
        var confirmed = Parse("""
            {"event":"OPENPIX:MOVEMENT_CONFIRMED","account":{"accountId":"x"},
             "payment":{"value":30,"status":"CONFIRMED","destinationAlias":"06882328684","correlationID":"wd-1"},
             "transaction":{"correlationID":"other","value":30,"endToEndId":"E2311","time":"2023-03-16T12:42:47.526Z"},
             "destination":{"name":"Fulano","taxID":{"taxID":"06882328684","type":"BR:CPF"}}}
            """);
        var failed = Parse("""
            {"event":"OPENPIX:MOVEMENT_FAILED",
             "payment":{"value":30,"status":"FAILED","correlationID":"wd-1"},
             "transaction":{"value":30,"providerRejectedReason":"AC03 - Pagamento rejeitado"},
             "error":{"code":"PAY_PIX_KEY_ERROR","description":"Falha ao Pagar Chave Pix"}}
            """);
        var removed = Parse("""{"event":"OPENPIX:MOVEMENT_REMOVED","payment":{"correlationID":"wd-1"}}""");

        Assert.AreEqual("wd-1", confirmed.PaymentCorrelationId);
        Assert.AreEqual(30, confirmed.PaymentValueCents);
        Assert.AreEqual("E2311", confirmed.TransactionId);
        Assert.AreEqual("Falha ao Pagar Chave Pix", failed.FailureReason);
        Assert.AreEqual("wd-1", removed.PaymentCorrelationId);
    }

    [TestMethod]
    public void RegistrationPing_IsRecognized() =>
        Assert.IsTrue(Parse("""{"data_criacao":"2024-01-23T20:32:14.429Z","event":"OPENPIX:CHARGE_COMPLETED"}""").IsTestPing);

    [TestMethod]
    public void ChargeLookupAnswer_IsParsed()
    {
        // Shape of GET /api/v1/charge/{id} (developers.woovi.com).
        var state = WooviClient.ParseChargeState("""
            {"charge":{"status":"COMPLETED","value":5000,"correlationID":"dep-1","transactionID":"tx-9","globalID":"Q2hhcmdl"}}
            """);

        Assert.IsNotNull(state);
        Assert.AreEqual("dep-1", state.CorrelationId);
        Assert.AreEqual("COMPLETED", state.Status);
        Assert.AreEqual(5000, state.ValueCents);
        Assert.AreEqual("tx-9", state.TransactionId);
        Assert.IsNull(WooviClient.ParseChargeState("""{"charge":{"status":"ACTIVE"}}"""));
    }

    [TestMethod]
    public void DoubleEncodedRegistrationPing_IsRecognized()
    {
        // Exact body Woovi sent when registering the production webhook (a JSON string wrapping the object).
        var parsed = Parse("""
            "{\"data_criacao\":\"2026-12-04T01:53:55.549Z\",\"evento\":\"teste_webhook\",\"event\":\"OPENPIX:CHARGE_CREATED\"}"
            """);

        Assert.IsTrue(parsed.IsTestPing);
        Assert.AreEqual("OPENPIX:CHARGE_CREATED", parsed.EventType);
    }

    [TestMethod]
    public void InvalidBodies_AreNotParsed()
    {
        Assert.IsNull(WooviWebhookEvent.Parse(Encoding.UTF8.GetBytes("{not json")));
        Assert.IsNull(WooviWebhookEvent.Parse(Encoding.UTF8.GetBytes("\"\"")));
        Assert.IsNull(WooviWebhookEvent.Parse(Encoding.UTF8.GetBytes("\"not json\"")));
        Assert.IsNull(WooviWebhookEvent.Parse(Encoding.UTF8.GetBytes("\"\\\"still a string\\\"\"")));
        Assert.IsNull(WooviWebhookEvent.Parse(Encoding.UTF8.GetBytes("""{"charge":{}}""")));
    }

    private static WooviWebhookEvent Parse(string json) => WooviWebhookEvent.Parse(Encoding.UTF8.GetBytes(json))!;

    private static WooviWebhookSignatureVerifier Verifier(IWooviWebhookKeyProvider provider) =>
        new(provider, NullLogger<WooviWebhookSignatureVerifier>.Instance);

    private static string Pem(RSA key) => key.ExportSubjectPublicKeyInfoPem();

    private static string Sign(RSA key, byte[] body) =>
        Convert.ToBase64String(key.SignData(body, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

    private sealed class FakeKeyProvider(params string[] keys) : IWooviWebhookKeyProvider
    {
        public IReadOnlyList<string>? RefreshedKeys { get; init; }

        public bool Unavailable { get; init; }

        public int ForcedRefreshes { get; private set; }

        public Task<IReadOnlyList<string>> GetKeysAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            if (Unavailable)
            {
                throw new WooviApiException("unavailable");
            }

            if (forceRefresh)
            {
                ForcedRefreshes++;
                return Task.FromResult(RefreshedKeys ?? (IReadOnlyList<string>)keys);
            }

            return Task.FromResult<IReadOnlyList<string>>(keys);
        }
    }

    private sealed class NoHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("Pinned keys must not download.");
    }
}
