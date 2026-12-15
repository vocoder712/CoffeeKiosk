using CoffeeKiosk.Server.Data;
using CoffeeKiosk.Server.Domain;
using CoffeeKiosk.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CoffeeKiosk.Server.Infrastructure;

public class AlipayGateway(KioskDb db, AlipayClient client) : IPaymentGateway
{
    // One kiosk process. A retry must reuse the QR code from the first request.
    private static readonly SemaphoreSlim Precreate = new(1, 1);

    public async Task<string> GetPaymentUrlAsync(Order order)
    {
        await Precreate.WaitAsync();
        try
        {
            var existing = await db.SandboxPayments.FindAsync(order.Id);
            if (existing != null) return existing.QrCode;

            var expiresAt = DateTime.UtcNow.AddMinutes(AlipayClient.PaymentMinutes);
            var qr = await client.PrecreateAsync(order);
            db.SandboxPayments.Add(new SandboxPayment
            {
                Id = order.Id,
                QrCode = qr,
                ExpiresAt = expiresAt
            });
            await db.SaveChangesAsync();
            return qr;
        }
        finally
        {
            Precreate.Release();
        }
    }
}

public class AlipayPoller(IServiceScopeFactory scopes, IMemoryCache warnings, ILogger<AlipayPoller> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<KioskDb>();
            var pending = await db.SandboxPayments.AsNoTracking().Include(p => p.Order)
                .Where(p => p.Order.Status == OrderStatus.PendingPayment).ToListAsync(stoppingToken);
            if (pending.Count == 0) continue;

            var client = scope.ServiceProvider.GetRequiredService<AlipayClient>();
            var orders = scope.ServiceProvider.GetRequiredService<OrderService>();
            foreach (var payment in pending)
            {
                var id = payment.Order.OrderId;
                try
                {
                    var (status, receipt) = await client.QueryAsync(payment.Order, stoppingToken);
                    warnings.Remove(id);
                    if (receipt != null)
                    {
                        if (!await orders.ConfirmPaymentAsync(receipt))
                            logger.LogError("订单 {OrderId} 的支付宝交易与已有付款冲突。", id);
                    }
                    else if (status == OrderStatus.PaymentClosed || DateTime.UtcNow > payment.ExpiresAt.AddMinutes(1))
                    {
                        await orders.ClosePaymentAsync(id);
                    }
                }
                catch (OrderException ex)
                {
                    warnings.Set(id, "暂时无法核实支付结果，正在自动查询。若已付款，请勿重复支付。", TimeSpan.FromMinutes(1));
                    logger.LogWarning("订单 {OrderId} 查单未成功：{Reason}", id, ex.Message);
                }
            }
        }
    }
}
