using CoffeeKiosk.Server.Domain;
using CoffeeKiosk.Server.Services;

namespace CoffeeKiosk.Server.Infrastructure;

public class MockCoffeeMachine(ILogger<MockCoffeeMachine> logger) : ICoffeeMachine
{
    public async Task<bool> BrewAsync(Guid commandId, string recipe, CoffeeOptions options)
    {
        logger.LogInformation("制作 {CommandId} {Recipe} {Options}", commandId, recipe, options);
        await Task.Delay(TimeSpan.FromSeconds(6));
        return true;
    }
}
