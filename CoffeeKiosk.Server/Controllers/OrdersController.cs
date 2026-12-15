using System.Text.Json;
using CoffeeKiosk.Server.Domain;
using CoffeeKiosk.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeKiosk.Server.Controllers;

[ApiController]
[Route("api")]
public class OrdersController(OrderService orders, IPaymentGateway payments) : ControllerBase
{
    [HttpGet("menu")]
    public Task<Product[]> Menu() => orders.MenuAsync();

    [HttpPost("quotes")]
    public async Task<QuoteResponse> Quote(QuoteRequest request) =>
        new(await orders.QuoteAsync(request));

    [HttpPost("orders")]
    public async Task<OrderResponse> Create(OrderRequest request)
    {
        var order = await orders.CreateAsync(request);
        var url = order.Status == OrderStatus.PendingPayment ? await payments.GetPaymentUrlAsync(order) : null;
        return ToResponse(order, url);
    }

    [HttpGet("orders/{id:guid}")]
    public async Task<OrderResponse> Get(Guid id) => ToResponse(await orders.GetAsync(id));

    private static OrderResponse ToResponse(Order order, string? url = null) =>
        new(order.OrderId, order.ProductName, order.Options, order.AmountFen,
            JsonNamingPolicy.SnakeCaseUpper.ConvertName(order.Status.ToString()), order.PickupNumber, url);
}

public record QuoteResponse(int AmountFen);
public record OrderResponse(Guid OrderId, string ProductName, CoffeeOptions Options, int AmountFen,
    string Status, string PickupNumber, string? PayUrl);
