using System.Text.Json;
using CoffeeKiosk.Server.Domain;
using Microsoft.EntityFrameworkCore;

namespace CoffeeKiosk.Server.Data;

public class KioskDb(DbContextOptions<KioskDb> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Product>().HasData(
            new Product("latte", "经典拿铁", "浓缩咖啡 · 丝滑牛奶", 2200, true),
            new Product("americano", "美式咖啡", "浓缩咖啡 · 纯净水", 1600, false),
            new Product("cappuccino", "卡布奇诺", "浓缩咖啡 · 绵密奶泡", 2400, true));

        var orders = model.Entity<Order>();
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
