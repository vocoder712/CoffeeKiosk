using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CoffeeKiosk.Server.Domain;
using CoffeeKiosk.Server.Infrastructure;
using CoffeeKiosk.Server.Services;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CoffeeKiosk.Test;

public class AlipayTests : IDisposable
{
    private readonly RSA application = RSA.Create(2048);
    private readonly RSA platform = RSA.Create(2048);
    private readonly Order order = new()
    {
        OrderId = Guid.NewGuid(), ProductId = "latte", ProductName = "经典拿铁", Recipe = "拿铁",
        Options = new CoffeeOptions("medium", "hot", "half", "standard"), AmountFen = 2200
    };

    public void Dispose()
    {
        application.Dispose();
        platform.Dispose();
    }

    private AlipayClient Client(string method, object result, bool tamper = false)
    {
        var options = new AlipayOptions
        {
            AppId = "test-app", Pid = "test-merchant", SignType = "RSA2", KeyMode = "PublicKey",
            GatewayUrl = "https://openapi-sandbox.dl.alipaydev.com/gateway.do",
            AppPrivateKey = Convert.ToBase64String(application.ExportRSAPrivateKey()),
            AlipayPublicKey = Convert.ToBase64String(platform.ExportSubjectPublicKeyInfo())
        };
        options.Validate();
        var handler = new GatewayHandler(async request =>
        {
            Assert.Equal("?charset=utf-8", request.RequestUri!.Query);
            var form = QueryHelpers.ParseQuery(await request.Content!.ReadAsStringAsync());
            Assert.Equal("alipay.trade." + method, form["method"].ToString());
            var content = string.Join("&", form.Where(f => f.Key != "sign")
                .OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => $"{f.Key}={f.Value}"));
            Assert.True(application.VerifyData(Encoding.UTF8.GetBytes(content),
                Convert.FromBase64String(form["sign"].ToString()), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            using var business = JsonDocument.Parse(form["biz_content"].ToString());
            Assert.Equal(order.OrderId.ToString("N"), business.RootElement.GetProperty("out_trade_no").GetString());
            if (method == "precreate")
            {
                Assert.Equal("22.00", business.RootElement.GetProperty("total_amount").GetString());
                Assert.Equal("FACE_TO_FACE_PAYMENT", business.RootElement.GetProperty("product_code").GetString());
                Assert.Equal("5m", business.RootElement.GetProperty("timeout_express").GetString());
                Assert.Equal(options.Pid, business.RootElement.GetProperty("seller_id").GetString());
                Assert.Equal(order.ProductName, business.RootElement.GetProperty("subject").GetString());
            }

            var raw = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
            var signature = platform.SignData(Encoding.UTF8.GetBytes(raw), HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1);
            if (tamper) raw = raw.Replace("WAIT_BUYER_PAY", "TRADE_SUCCESS");
            return $$"""{"alipay_trade_{{method}}_response":{{raw}},"sign":"{{Convert.ToBase64String(signature)}}"}""";
        });
        return new AlipayClient(new HttpClient(handler), options, NullLogger<AlipayClient>.Instance);
    }

    [Fact]
    public async Task PrecreateSignsExactAmountAndReturnsVerifiedQrCode()
    {
        var client = Client("precreate", new { code = "10000", out_trade_no = order.OrderId.ToString("N"),
            qr_code = "https://qr.alipay.com/test" });
        Assert.Equal("https://qr.alipay.com/test", await client.PrecreateAsync(order));
    }

    [Fact]
    public async Task NoTradeBeforeScanningIsNotAPayment()
    {
        var client = Client("query", new { code = "40004", sub_code = "ACQ.TRADE_NOT_EXIST" });
        Assert.Equal((OrderStatus.PendingPayment, (PaymentReceipt?)null), await client.QueryAsync(order, default));
    }

    [Theory]
    [InlineData("TRADE_SUCCESS", OrderStatus.Paid)]
    [InlineData("TRADE_FINISHED", OrderStatus.Paid)]
    [InlineData("WAIT_BUYER_PAY", OrderStatus.PendingPayment)]
    [InlineData("TRADE_CLOSED", OrderStatus.PaymentClosed)]
    public async Task QueryOnlyProducesReceiptsForPaidTrades(string status, OrderStatus expected)
    {
        var client = Client("query", new { code = "10000", out_trade_no = order.OrderId.ToString("N"),
            trade_status = status, total_amount = "22.00", trade_no = "txn" });
        var result = await client.QueryAsync(order, default);
        Assert.Equal(expected, result.Status);
        Assert.Equal(expected == OrderStatus.Paid ? new PaymentReceipt(order.OrderId, "txn", 2200) : null, result.Receipt);
    }

    [Theory]
    [InlineData(true, false, "22.00")]
    [InlineData(false, true, "22.00")]
    [InlineData(false, false, "21.99")]
    public async Task RejectTamperingAndMismatchedReceipts(bool tamper, bool wrongOrder, string amount)
    {
        var client = Client("query", new { code = "10000", out_trade_no = wrongOrder ? "other" : order.OrderId.ToString("N"),
            trade_status = tamper ? "WAIT_BUYER_PAY" : "TRADE_SUCCESS", total_amount = amount, trade_no = "txn" }, tamper);
        var error = await Assert.ThrowsAsync<OrderException>(() => client.QueryAsync(order, default));
        Assert.Equal(502, error.Status);
    }

    private sealed class GatewayHandler(Func<HttpRequestMessage, Task<string>> send) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            => new(HttpStatusCode.OK) { Content = new StringContent(await send(request), Encoding.UTF8, "application/json") };
    }
}
