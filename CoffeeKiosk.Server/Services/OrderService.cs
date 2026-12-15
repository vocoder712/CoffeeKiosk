using CoffeeKiosk.Server.Data;
using CoffeeKiosk.Server.Domain;
using Microsoft.EntityFrameworkCore;
using static CoffeeKiosk.Server.Domain.OrderStatus;

namespace CoffeeKiosk.Server.Services;

public record PaymentReceipt(Guid OrderId, string TradeNo, int AmountFen);

public class OrderService(KioskDb db)
{
    public Task<Product[]> MenuAsync() => db.Products.AsNoTracking()
        .Where(p => p.Available).OrderByDescending(p => p.Id).ToArrayAsync();

    private async Task<Product> AvailableAsync(string id) =>
        await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.Available)
        ?? throw new OrderException(409, "这款咖啡暂时售罄，请重新选择。");

    public async Task<int> QuoteAsync(QuoteRequest request) =>
        PriceCalculator.Calculate(await AvailableAsync(request.ProductId), request.Options);

    private Task<Order?> FindAsync(Guid id) =>
        db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.OrderId == id);

    public async Task<Order> GetAsync(Guid id) =>
        await FindAsync(id) ?? throw new OrderException(404, "找不到该订单。");

    public async Task<Order> CreateAsync(OrderRequest request)
    {
        if (request.RequestId == Guid.Empty)
            throw new OrderException(400, "缺少请求号。");

        // SQLite acquires the write lock before the decision to reuse or insert an order.
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await FindAsync(request.RequestId) is { } existing)
            return Match(existing, request);

        var product = await AvailableAsync(request.ProductId);
        var amount = PriceCalculator.Calculate(product, request.Options);
        if (amount != request.QuotedAmountFen)
            throw new OrderException(409, "价格已变化，请重新确认报价。");

        var order = new Order
        {
            OrderId = request.RequestId,
            ProductId = product.Id,
            ProductName = product.Name,
            Recipe = product.Recipe,
            Options = request.Options,
            AmountFen = amount
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return order;
    }

    private static Order Match(Order order, OrderRequest request)
    {
        if (order.ProductId != request.ProductId || order.Options != request.Options ||
            order.AmountFen != request.QuotedAmountFen)
            throw new OrderException(409, "该请求号已用于另一份订单。");
        return order;
    }

    public async Task<bool> ConfirmPaymentAsync(PaymentReceipt receipt)
    {
        var candidates = db.Orders.Where(o => o.OrderId == receipt.OrderId && o.AmountFen == receipt.AmountFen);
        // Guard the trade number and state in the same SQL statement.
        var updated = await candidates
            .Where(o => o.Status == PendingPayment && !db.Orders.Any(other => other.TradeNo == receipt.TradeNo))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, Paid)
                .SetProperty(o => o.TradeNo, receipt.TradeNo)
                .SetProperty(o => o.PaidAt, DateTime.UtcNow));
        return updated == 1 || await candidates.AnyAsync(o => o.TradeNo == receipt.TradeNo && o.Status != PendingPayment);
    }

    public async Task<Order?> ClaimAsync()
    {
        var order = await db.Orders.AsNoTracking().Where(o => o.Status == Paid)
            .OrderBy(o => o.PaidAt).ThenBy(o => o.Id).FirstOrDefaultAsync();
        if (order == null) return null;
        var claimed = await db.Orders.Where(o => o.Id == order.Id && o.Status == Paid)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, Brewing));
        if (claimed == 0) return null;
        order.Status = Brewing;
        return order;
    }

    public Task<int> ClosePaymentAsync(Guid id) =>
        db.Orders.Where(o => o.OrderId == id && o.Status == PendingPayment)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, PaymentClosed));

    public Task<int> FinishAsync(Guid id, bool success) =>
        db.Orders.Where(o => o.OrderId == id && o.Status == Brewing)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, success ? Completed : BrewFailed));
}
