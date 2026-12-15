using CoffeeKiosk.Server.Domain;

namespace CoffeeKiosk.Server.Services;

public interface IPaymentGateway
{
    /// <summary>Return the payment URL for this order, reusing an existing payment on retry.</summary>
    Task<string> GetPaymentUrlAsync(Order order);
}
