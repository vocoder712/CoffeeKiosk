namespace CoffeeKiosk.Server.Domain;

public enum OrderStatus { PendingPayment, Paid, Brewing, Completed, BrewFailed, PaymentClosed }

public class Order
{
    public int Id { get; init; }
    public required Guid OrderId { get; init; }
    public required string ProductId { get; init; }
    public required string ProductName { get; init; }
    public required string Recipe { get; init; }
    public required CoffeeOptions Options { get; init; }
    public required int AmountFen { get; init; }
    public OrderStatus Status { get; set; }
    public string? TradeNo { get; set; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }
    public string PickupNumber => $"A{Id:D3}";
}
