using System.Net.Sockets;
using Plataforma.AuthApi.Services.Payments;

namespace Plataforma.AuthApi.Tests;

[TestClass]
public sealed class WooviDiagnosticTests
{
    [TestMethod]
    public void CloudflareRejection_KeepsOnlySafeFields()
    {
        const string body = """
            {"message":"Forbidden. You don't have permission to view this.","status_code":403,"aud":"f192fac4","ray_id":"a63ed2998da271ff","ip_address":"15.235.33.210","is_warp":false}
            """;

        var text = WooviClient.DescribeRejection("/api/v1/charge", 403, body);

        StringAssert.Contains(text, "Woovi HTTP 403 em /api/v1/charge");
        StringAssert.Contains(text, "ray_id: a63ed2998da271ff");
        StringAssert.Contains(text, "ip_address: 15.235.33.210");
        Assert.DoesNotContain("f192fac4", text);
    }

    [TestMethod]
    public void HtmlRejection_UsesPageTitle()
    {
        var text = WooviClient.DescribeRejection("/api/v1/charge", 403, "<html><head><title>Attention Required! | Cloudflare</title></head></html>");

        StringAssert.Contains(text, "página: Attention Required! | Cloudflare");
    }

    [TestMethod]
    public void NetworkFailure_ReportsSocketError()
    {
        var exception = new HttpRequestException("send failed", new SocketException((int)SocketError.ConnectionReset));

        var text = WooviClient.DescribeNetworkFailure("/api/v1/charge", exception);

        StringAssert.Contains(text, "SocketException (ConnectionReset)");
    }

    [TestMethod]
    public void Timeout_IsReportedAsTimeout()
    {
        StringAssert.Contains(WooviClient.DescribeNetworkFailure("/api/v1/charge", new TaskCanceledException()), "tempo esgotado");
    }
}
