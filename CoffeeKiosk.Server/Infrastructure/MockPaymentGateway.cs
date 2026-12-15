using CoffeeKiosk.Server.Domain;
using CoffeeKiosk.Server.Services;

namespace CoffeeKiosk.Server.Infrastructure;

public class MockPaymentGateway : IPaymentGateway
{
    public Task<string> GetPaymentUrlAsync(Order order) =>
        Task.FromResult($"/?pay={order.OrderId}");
}

public static class MockPaymentEndpoints
{
    public static void MapMockPayments(this WebApplication app)
    {
        app.MapPost("/api/mock-payments/{id:guid}/pay", async (Guid id, OrderService orders) =>
        {
            var order = await orders.GetAsync(id);
            var receipt = new PaymentReceipt(id, $"mock-{id:N}", order.AmountFen);
            return await orders.ConfirmPaymentAsync(receipt)
                ? Results.NoContent()
                : Results.Conflict(new { error = "交易信息不一致，请核对订单。" });
        });
    }
}
