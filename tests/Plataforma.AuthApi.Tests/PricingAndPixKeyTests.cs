using Plataforma.AuthApi.Services;
using Plataforma.AuthApi.Services.Wallets;

namespace Plataforma.AuthApi.Tests;

/// <summary>
/// Price rules must match the portal's getEffectivePriceCents (web/plataforma-web/src/lib/store-catalog.ts).
/// </summary>
[TestClass]
public sealed class PricingAndPixKeyTests
{
    [TestMethod]
    [DataRow(7990, 0, 7990)]
    [DataRow(11990, 25, 8993)] // 8992.5 rounds up
    [DataRow(10, 15, 9)] // 8.5 rounds up; 0.85 is not exact in binary floating point
    [DataRow(1999, 15, 1699)]
    [DataRow(1, 50, 1)]
    [DataRow(1000, 100, 0)]
    [DataRow(1000, 150, 0)]
    [DataRow(1000, -10, 1000)]
    [DataRow(0, 20, 0)]
    public void EffectivePrice_UsesIntegerHalfUpRounding(int priceCents, int discountPercent, int expected) =>
        Assert.AreEqual(expected, StorePricing.GetEffectivePriceCents(priceCents, discountPercent));

    [TestMethod]
    [DataRow(2500, 15, 375)]
    [DataRow(1290, 15, 194)] // 193.5 rounds up
    [DataRow(1, 15, 0)]
    public void MarketFee_IsRoundedHalfUp(int price, int percent, int expected) =>
        Assert.AreEqual(expected, StorePricing.GetMarketFeeCents(price, percent));

    [TestMethod]
    [DataRow("CPF", "123.456.789-09", "12345678909")]
    [DataRow("CNPJ", "11.222.333/0001-81", "11222333000181")]
    [DataRow("CNPJ", "12.ABC.345/01DE-35", "12ABC34501DE35")] // alphanumeric (Receita example)
    [DataRow("CNPJ", "12.abc.345/01de-35", "12ABC34501DE35")]
    [DataRow("EMAIL", " Jogador@Example.com ", "jogador@example.com")]
    [DataRow("PHONE", "(11) 91234-5678", "+5511912345678")]
    [DataRow("PHONE", "+55 11 91234-5678", "+5511912345678")]
    [DataRow("random", "8F1C2D3E-1111-4222-8333-444455556666", "8f1c2d3e-1111-4222-8333-444455556666")]
    public void ValidKeys_AreNormalized(string type, string key, string expected)
    {
        var (normalized, _, error) = PixKey.Normalize(type, key);

        Assert.IsNull(error);
        Assert.AreEqual(expected, normalized);
    }

    [TestMethod]
    [DataRow("CPF", "123.456.789-00")]
    [DataRow("CPF", "111.111.111-11")]
    [DataRow("CNPJ", "11.222.333/0001-80")]
    [DataRow("CNPJ", "12.ABC.345/01DE-36")]
    [DataRow("CNPJ", "12.ABC.345/01DE-3A")]
    [DataRow("EMAIL", "sem-arroba")]
    [DataRow("PHONE", "123")]
    [DataRow("RANDOM", "não-é-uuid")]
    [DataRow("BOLETO", "123")]
    public void InvalidKeys_AreRejected(string type, string key) =>
        Assert.IsNotNull(PixKey.Normalize(type, key).Error);

    [TestMethod]
    public void Masks_HideMostOfTheKey()
    {
        Assert.AreEqual("***.456.789-**", PixKey.Mask("CPF", "12345678909"));
        Assert.AreEqual("j***@example.com", PixKey.Mask("EMAIL", "jogador@example.com"));
        Assert.AreEqual("+55 ** *****-5678", PixKey.Mask("PHONE", "+5511912345678"));
    }
}
