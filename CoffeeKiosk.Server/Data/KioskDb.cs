using System.Text.Json;
using CoffeeKiosk.Server.Domain;
using Microsoft.EntityFrameworkCore;

namespace CoffeeKiosk.Server.Data;

public class KioskDb(DbContextOptions<KioskDb> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<SandboxPayment> SandboxPayments => Set<SandboxPayment>();

    // EnsureCreated does not add tables to existing kiosk databases.
    public Task EnsureSandboxPaymentsAsync() => Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS SandboxPayments (
            Id INTEGER PRIMARY KEY REFERENCES Orders(Id) ON DELETE CASCADE,
            QrCode TEXT NOT NULL,
            ExpiresAt TEXT NOT NULL
        )
        """);

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Product>().HasData(
            new Product("latte", "经典拿铁", "浓缩咖啡 · 丝滑牛奶", 2200, true),
            new Product("americano", "美式咖啡", "浓缩咖啡 · 纯净水", 1600, false),
            new Product("cappuccino", "卡布奇诺", "浓缩咖啡 · 绵密奶泡", 2400, true));

        var orders = model.Entity<Order>();
        model.Entity<SandboxPayment>().HasOne(p => p.Order).WithOne()
            .HasForeignKey<SandboxPayment>(p => p.Id);
        orders.HasOne<Product>().WithMany().HasForeignKey(o => o.ProductId);
        orders.HasIndex(o => o.OrderId).IsUnique();
        orders.HasIndex(o => o.TradeNo).IsUnique();
        orders.HasIndex(o => new { o.Status, o.PaidAt });
        orders.Property(o => o.Status).HasConversion<string>();
        orders.Property(o => o.Options).HasConversion(
            value => JsonSerializer.Serialize(value, JsonSerializerOptions.Default),
            json => JsonSerializer.Deserialize<CoffeeOptions>(json, JsonSerializerOptions.Default)!);
    }
}

public class SandboxPayment
{
    public int Id { get; init; }
    public Order Order { get; init; } = null!;
    public required string QrCode { get; init; }
    public required DateTime ExpiresAt { get; init; }
}
