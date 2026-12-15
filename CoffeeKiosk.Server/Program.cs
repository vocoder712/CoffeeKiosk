using CoffeeKiosk.Server.Data;
using CoffeeKiosk.Server.Domain;
using CoffeeKiosk.Server.Infrastructure;
using CoffeeKiosk.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://0.0.0.0:80", "https://0.0.0.0:443");
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddDbContext<KioskDb>(options => options.UseSqlite("Data Source=coffee.db"));
builder.Services.AddScoped<OrderService>();
builder.Services.AddSingleton<IPaymentGateway, MockPaymentGateway>();
builder.Services.AddSingleton<ICoffeeMachine, MockCoffeeMachine>();
builder.Services.AddHostedService<BrewingService>();

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<KioskDb>();
    await db.Database.EnsureCreatedAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    var dist = Path.GetFullPath("../CoffeeKiosk.Client/dist", app.Environment.ContentRootPath);
    Directory.CreateDirectory(dist);
    app.Environment.WebRootFileProvider = new PhysicalFileProvider(dist);
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (OrderException error)
    {
        context.Response.StatusCode = error.Status;
        await context.Response.WriteAsJsonAsync(new { error = error.Message });
    }
});

app.MapControllers();
if (app.Services.GetRequiredService<IPaymentGateway>() is MockPaymentGateway)
    app.MapMockPayments();
app.Run();
