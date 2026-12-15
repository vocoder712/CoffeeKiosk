using CoffeeKiosk.Server.Data;
using CoffeeKiosk.Server.Domain;
using CoffeeKiosk.Server.Infrastructure;
using CoffeeKiosk.Server.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static CoffeeKiosk.Server.Domain.OrderStatus;

namespace CoffeeKiosk.Test;

public class OrderTests : IDisposable
{
    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly KioskDb db;
    private readonly OrderService orders;
    private readonly OrderRequest request = new(Guid.NewGuid(), "latte",
        new CoffeeOptions("large", "hot", "half", "standard"), 2500);

    public OrderTests()
    {
        connection.Open();
        db = new KioskDb(new DbContextOptionsBuilder<KioskDb>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
        orders = new OrderService(db);
    }

    public void Dispose()
    {
        db.Dispose();
        connection.Dispose();
    }

    [Theory]
    [InlineData("latte", "medium", "standard", 2200)]
    [InlineData("latte", "large", "extra", 2500)]
    [InlineData("americano", "medium", null, 1600)]
    [InlineData("cappuccino", "large", "less", 2700)]
    public async Task QuoteUsesMenuAndCupSize(string product, string size, string? milk, int expected)
    {
        var options = new CoffeeOptions(size, "iced", "full", milk);
        Assert.Equal(expected, await orders.QuoteAsync(new QuoteRequest(product, options)));
    }

    [Fact]
    public async Task MilkIsInvalidForAmericano()
    {
        var error = await Assert.ThrowsAsync<OrderException>(() =>
            orders.QuoteAsync(new QuoteRequest("americano", request.Options)));
        Assert.Equal(400, error.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RecheckPriceAndAvailabilityBeforeInsert(bool available)
    {
        await db.Products.Where(p => p.Id == request.ProductId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Available, available)
                .SetProperty(p => p.BasePriceFen, available ? 2300 : 2200));
        Assert.Equal(available, (await orders.MenuAsync()).Any(p => p.Id == request.ProductId));
        var error = await Assert.ThrowsAsync<OrderException>(() => orders.CreateAsync(request));
        Assert.Equal(409, error.Status);
        Assert.Empty(db.Orders);
    }

    [Fact]
    public async Task RequestIdIsBoundToOneSelection()
    {
        var order = await orders.CreateAsync(request);
        Assert.Equal(order.Id, (await orders.CreateAsync(request)).Id);
        await Assert.ThrowsAsync<OrderException>(() => orders.CreateAsync(
            request with { Options = request.Options with { Sugar = "none" } }));
        Assert.Single(db.Orders);
        Assert.Equal($"/?pay={order.OrderId}", await new MockPaymentGateway().GetPaymentUrlAsync(order));
        Assert.Null(await orders.ClaimAsync());
    }

    [Fact]
    public async Task OnlyMatchingPaymentsAreAccepted()
    {
        var order = await orders.CreateAsync(request);
        var payment = new PaymentReceipt(order.OrderId, "txn", 2500);
        Assert.False(await orders.ConfirmPaymentAsync(payment with { OrderId = Guid.NewGuid() }));
        Assert.False(await orders.ConfirmPaymentAsync(payment with { AmountFen = 2499 }));
        Assert.False(await orders.ConfirmPaymentAsync(payment with { AmountFen = 2501 }));
        Assert.Equal(PendingPayment, (await orders.GetAsync(order.OrderId)).Status);
        Assert.True(await orders.ConfirmPaymentAsync(payment));
        Assert.False(await orders.ConfirmPaymentAsync(payment with { TradeNo = "other" }));
        var other = await orders.CreateAsync(request with { RequestId = Guid.NewGuid() });
        Assert.False(await orders.ConfirmPaymentAsync(payment with { OrderId = other.OrderId }));
    }

    [Theory]
    [InlineData(true, Completed)]
    [InlineData(false, BrewFailed)]
    public async Task ReplaysNeverBrewTwice(bool success, OrderStatus expected)
    {
        var order = await orders.CreateAsync(request);
        var payment = new PaymentReceipt(order.OrderId, "txn", order.AmountFen);
        var machine = new RecordingMachine(success);
        Assert.True(await orders.ConfirmPaymentAsync(payment));
        Assert.True(await orders.ConfirmPaymentAsync(payment));
        await BrewingService.BrewNextAsync(orders, machine);
        Assert.True(await orders.ConfirmPaymentAsync(payment));
        await BrewingService.BrewNextAsync(orders, machine);
        Assert.Equal(0, await orders.FinishAsync(order.OrderId, !success));
        Assert.Equal((order.OrderId, order.Recipe, order.Options), Assert.Single(machine.Calls));
        var result = await orders.GetAsync(order.OrderId);
        Assert.Equal(expected, result.Status);
        Assert.Equal(payment.TradeNo, result.TradeNo);
    }

    private class RecordingMachine(bool success) : ICoffeeMachine
    {
        public List<(Guid, string, CoffeeOptions)> Calls { get; } = [];

        public Task<bool> BrewAsync(Guid id, string recipe, CoffeeOptions options)
        {
            Calls.Add((id, recipe, options));
            return Task.FromResult(success);
        }
    }
}
