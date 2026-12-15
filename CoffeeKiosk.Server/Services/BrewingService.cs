namespace CoffeeKiosk.Server.Services;

public interface ICoffeeMachine
{
    Task<bool> BrewAsync(Guid commandId, string recipe, Domain.CoffeeOptions options);
}

public class BrewingService(IServiceScopeFactory scopes, ICoffeeMachine machine) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await using var scope = scopes.CreateAsyncScope();
            await BrewNextAsync(scope.ServiceProvider.GetRequiredService<OrderService>(), machine);
        }
    }

    public static async Task BrewNextAsync(OrderService orders, ICoffeeMachine machine)
    {
        var order = await orders.ClaimAsync();
        if (order == null) return;
        var success = await machine.BrewAsync(order.OrderId, order.Recipe, order.Options);
        await orders.FinishAsync(order.OrderId, success);
    }
}
