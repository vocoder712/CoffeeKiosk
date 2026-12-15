using CoffeeKiosk.Server.Data;
using CoffeeKiosk.Server.Domain;
using CoffeeKiosk.Server.Infrastructure;
using CoffeeKiosk.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://[::]:80", "https://[::]:443");
builder.Services.AddControllers();
builder.Services.AddMemoryCache();
builder.Services.AddOpenApi();
builder.Services.AddDbContext<KioskDb>(options => options.UseSqlite("Data Source=coffee.db"));
builder.Services.AddScoped<OrderService>();
var configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
    "CoffeeKiosk", "config.json");
var useSandbox = File.Exists(configPath);
if (useSandbox)
{
    var alipay = new ConfigurationBuilder().AddJsonFile(configPath).Build()
        .GetRequiredSection("Alipay").Get<AlipayOptions>()!;
    alipay.Validate();
    builder.Services.AddSingleton(alipay);
    builder.Services.AddHttpClient<AlipayClient>(client => client.Timeout = TimeSpan.FromSeconds(12));
    builder.Services.AddScoped<IPaymentGateway, AlipayGateway>();
    builder.Services.AddHostedService<AlipayPoller>();
}
else
{
    builder.Services.AddSingleton<IPaymentGateway, MockPaymentGateway>();
}
builder.Services.AddSingleton<ICoffeeMachine, MockCoffeeMachine>();
builder.Services.AddHostedService<BrewingService>();

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<KioskDb>();
    var created = await db.Database.EnsureCreatedAsync();
    if (!created && useSandbox)
        await db.EnsureSandboxPaymentsAsync();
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
if (!useSandbox)
{
    app.Logger.LogWarning("未找到 {ConfigPath}，启用模拟收银台。", configPath);
    app.MapMockPayments();
}
app.Run();
