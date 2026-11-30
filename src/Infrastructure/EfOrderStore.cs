using Core.Abstractions;
using CrossApp.Core.Domain;
using CrossApp.Core.Dto;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure;

public sealed class EfOrderStore(AppDbContext db) : IOrderStore
{
    private static Order ToDomain(OrderRow row)
    {
        var validOrder = Order.Create(row.Id, row.CustomerId, row.Total);
        return Order.FromDto(new OrderDto(
            validOrder.Id,
            validOrder.CustomerId,
            row.IsActive,
            row.Status,
            validOrder.Total));
    }

    private static OrderRow ToRow(Order item) => new()
    {
        Id = item.Id,
        CustomerId = item.CustomerId,
        IsActive = item.IsActive,
        Status = item.Status,
        Total = item.Total
    };

    public IReadOnlyList<Order> List() =>
        db.Orders
            .AsNoTracking()
            .Include(o => o.Lines)
            .OrderBy(o => o.Id)
            .AsEnumerable()
            .Select(ToDomain)
            .ToList();

    public Order? GetById(string id) =>
        db.Orders
            .AsNoTracking()
            .Include(o => o.Lines)
            .SingleOrDefault(o => o.Id == id) is { } row
            ? ToDomain(row)
            : null;

    public void Add(Order item)
    {
        db.Orders.Add(ToRow(item));
        db.SaveChanges();
    }

    public void Update(Order item)
    {
        var row = db.Orders.Single(o => o.Id == item.Id);
        row.CustomerId = item.CustomerId;
        row.IsActive = item.IsActive;
        row.Status = item.Status;
        row.Total = item.Total;
        db.SaveChanges();
    }

    public bool Remove(string id)
    {
        var row = db.Orders.SingleOrDefault(o => o.Id == id);
        if (row is null)
            return false;

        db.Orders.Remove(row);
        db.SaveChanges();
        return true;
    }

    public IReadOnlyList<Order> Find(Func<Order, bool> predicate) =>
        db.Orders
            .AsNoTracking()
            .Include(o => o.Lines)
            .AsEnumerable()
            .Select(ToDomain)
            .Where(predicate)
            .ToList();
}