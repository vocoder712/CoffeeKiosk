using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CoffeeKiosk.Server.Domain;
using CoffeeKiosk.Server.Services;

namespace CoffeeKiosk.Server.Infrastructure;

public sealed class AlipayOptions
{
    public required string AppId { get; init; }
    public required string Pid { get; init; }
    public required string GatewayUrl { get; init; }
    public required string AppPrivateKey { get; init; }
    public required string AlipayPublicKey { get; init; }
    public required string SignType { get; init; }
    public required string KeyMode { get; init; }

    public void Validate()
    {
        if (GatewayUrl != "https://openapi-sandbox.dl.alipaydev.com/gateway.do" ||
            SignType != "RSA2" || KeyMode != "PublicKey")
            throw new InvalidOperationException("支付配置仅支持支付宝沙箱、RSA2 和 PublicKey。");
        ArgumentException.ThrowIfNullOrWhiteSpace(AppId);
        ArgumentException.ThrowIfNullOrWhiteSpace(Pid);
        using var rsa = RSA.Create();
        rsa.ImportRSAPrivateKey(Convert.FromBase64String(AppPrivateKey), out _);
        rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(AlipayPublicKey), out _);
    }
}

public class AlipayClient(HttpClient http, AlipayOptions options, ILogger<AlipayClient> logger)
{
    public const int PaymentMinutes = 5;

    private static string ChinaTime(DateTimeOffset instant) =>
        instant.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    public async Task<string> PrecreateAsync(Order order)
    {
        var result = await CallAsync("alipay.trade.precreate", new
        {
            out_trade_no = order.OrderId.ToString("N"),
            seller_id = options.Pid,
            product_code = "FACE_TO_FACE_PAYMENT",
            subject = order.ProductName,
            total_amount = (order.AmountFen / 100m).ToString("F2", CultureInfo.InvariantCulture),
            timeout_express = $"{PaymentMinutes}m"
        }, CancellationToken.None);
        CheckOrder(result, order);
        return Field(result, "qr_code");
    }

    public async Task<(OrderStatus Status, PaymentReceipt? Receipt)> QueryAsync(
        Order order, CancellationToken cancellationToken)
    {
        var result = await CallAsync("alipay.trade.query", new { out_trade_no = order.OrderId.ToString("N") },
            cancellationToken);
        if (result.TryGetProperty("sub_code", out var sub) && sub.GetString() == "ACQ.TRADE_NOT_EXIST")
            return (OrderStatus.PendingPayment, null);

        CheckOrder(result, order);
        switch (Field(result, "trade_status"))
        {
            case "WAIT_BUYER_PAY":
                return (OrderStatus.PendingPayment, null);
            case "TRADE_CLOSED":
                return (OrderStatus.PaymentClosed, null);
            case "TRADE_SUCCESS":
            case "TRADE_FINISHED":
                var tradeNo = Field(result, "trade_no");
                if (!decimal.TryParse(Field(result, "total_amount"), NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var amount) || amount != order.AmountFen / 100m)
                    throw new OrderException(502, "支付宝交易号或实付金额不匹配。");
                return (OrderStatus.Paid, new PaymentReceipt(order.OrderId, tradeNo, order.AmountFen));
            default:
                throw new OrderException(502, "支付宝返回未知交易状态。");
        }
    }

    private static void CheckOrder(JsonElement result, Order order)
    {
        if (Field(result, "out_trade_no") != order.OrderId.ToString("N"))
            throw new OrderException(502, "支付宝返回的商户订单号不匹配。");
    }

    private static string Field(JsonElement result, string name)
    {
        if (!result.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
            throw new OrderException(502, $"支付宝响应缺少有效的 {name}。");
        return value.GetString()!;
    }

    private async Task<JsonElement> CallAsync(string method, object business, CancellationToken token)
    {
        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["app_id"] = options.AppId,
            ["method"] = method,
            ["format"] = "JSON",
            ["charset"] = "utf-8",
            ["sign_type"] = options.SignType,
            ["timestamp"] = ChinaTime(DateTimeOffset.UtcNow),
            ["version"] = "1.0",
            ["biz_content"] = JsonSerializer.Serialize(business)
        };
        var text = string.Join("&", fields.Select(pair => $"{pair.Key}={pair.Value}"));
        using var rsa = RSA.Create();
        rsa.ImportRSAPrivateKey(Convert.FromBase64String(options.AppPrivateKey), out _);
        fields["sign"] = Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(text),
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

        using var form = new FormUrlEncodedContent(fields);
        form.Headers.ContentType!.CharSet = "utf-8";
        try
        {
            using var response = await http.PostAsync(options.GatewayUrl + "?charset=utf-8", form, token);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty(method.Replace('.', '_') + "_response", out var result) ||
                result.ValueKind != JsonValueKind.Object)
                throw new OrderException(502, "支付宝沙箱响应缺少交易报文。");
            var code = Field(result, "code");
            var subCode = result.TryGetProperty("sub_code", out var sub) ? sub.GetString() : null;
            if (code != "10000" && !(method == "alipay.trade.query" && subCode == "ACQ.TRADE_NOT_EXIST"))
            {
                var reason = result.TryGetProperty("sub_msg", out var msg) ? msg.GetString() : null;
                response.Headers.TryGetValues("Alipay-Trace-Id", out var traces);
                logger.LogWarning("支付宝 {Method} code={Code} subCode={SubCode} reason={Reason} trace={Trace}",
                    method, code, subCode, reason, traces?.FirstOrDefault());
                throw new OrderException(502, $"支付宝沙箱请求失败（{subCode ?? code}）。");
            }

            // The signature covers the exact JSON substring including its original spacing.
            rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(options.AlipayPublicKey), out _);
            if (!root.TryGetProperty("sign", out var sign) || sign.ValueKind != JsonValueKind.String ||
                !sign.TryGetBytesFromBase64(out var signature) ||
                !rsa.VerifyData(Encoding.UTF8.GetBytes(result.GetRawText()), signature,
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                throw new OrderException(502, "支付宝响应验签失败。");
            return result.Clone();
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new OrderException(504, "支付宝沙箱请求超时。");
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("支付宝 {Method} 请求失败，网络错误 {Error}，HTTP {Status}", method, ex.HttpRequestError, ex.StatusCode);
            throw new OrderException(502, "无法连接支付宝沙箱。");
        }
        catch (JsonException)
        {
            throw new OrderException(502, "支付宝沙箱响应格式错误。");
        }
    }
}
