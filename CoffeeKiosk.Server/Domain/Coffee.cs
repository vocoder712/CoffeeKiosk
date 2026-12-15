namespace CoffeeKiosk.Server.Domain;

public record Product(string Id, string Name, string Recipe, int BasePriceFen,
    bool SupportsMilk, bool Available = true);

public record CoffeeOptions(string Size, string Temperature, string Sugar, string? Milk);
public record QuoteRequest(string ProductId, CoffeeOptions Options);
public record OrderRequest(Guid RequestId, string ProductId, CoffeeOptions Options, int QuotedAmountFen);

public static class PriceCalculator
{
    public static int Calculate(Product product, CoffeeOptions options)
    {
        if (options.Size is not ("medium" or "large") ||
            options.Temperature is not ("hot" or "iced") ||
            options.Sugar is not ("none" or "half" or "full") ||
            (product.SupportsMilk ? options.Milk is not ("less" or "standard" or "extra") : options.Milk != null))
        {
            throw new OrderException(400, "所选规格不适用于这款咖啡。");
        }

        return product.BasePriceFen + (options.Size == "large" ? 300 : 0);
    }
}

public class OrderException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}
