using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<OrderRow> Orders => Set<OrderRow>();
    public DbSet<OrderLineRow> OrderLines => Set<OrderLineRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var order = modelBuilder.Entity<OrderRow>();
        order.HasKey(o => o.Id);
        order.Property(o => o.Id).HasMaxLength(64);
        order.Property(o => o.CustomerId).IsRequired().HasMaxLength(64);
        order.Property(o => o.IsActive).IsRequired();
        order.Property(o => o.Status).IsRequired();
        order.Property(o => o.Total).IsRequired().HasColumnType("decimal(18,2)");

        order.HasMany(o => o.Lines)  // Одне замовлення може мати багато позицій
            .WithOne(l => l.Order)   // Кожна позиція належить лише одному замовленню
            .HasForeignKey(l => l.OrderId) // Зовнішній ключ у таблиці OrderLines, що вказує на замовлення
            .OnDelete(DeleteBehavior.Cascade); 

        var line = modelBuilder.Entity<OrderLineRow>();
        line.HasKey(l => l.Id);
        line.Property(l => l.OrderId).IsRequired().HasMaxLength(64);
        line.Property(l => l.ProductId).IsRequired().HasMaxLength(64);
        line.Property(l => l.Price).IsRequired().HasColumnType("decimal(18,2)");
        line.Property(l => l.Quantity).IsRequired();
    }
}