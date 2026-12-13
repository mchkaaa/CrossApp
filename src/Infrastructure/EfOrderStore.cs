using Core.Abstractions;
using CrossApp.Core.Domain;
using CrossApp.Core.Dto;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure;

public sealed class EfOrderStore(AppDbContext db) : IOrderStore
{
    // Перетворюємо рядок з таблиці БД (OrderRow) на доменну сутність Order
    private static Order ToDomain(OrderRow row)
    {
        // Перевіряємо доменні правила для Id, CustomerId і Total через фабричний метод
        var validOrder = Order.Create(row.Id, row.CustomerId, row.Total);

        // Збираємо повний OrderDto (додаємо IsActive і Status з рядка БД) і відновлюємо Order
        return Order.FromDto(new OrderDto(
            validOrder.Id,
            validOrder.CustomerId,
            row.IsActive,
            row.Status,
            validOrder.Total));
    }

    // Перетворюємо доменну сутність Order назад на рядок таблиці OrderRow для запису в БД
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
            .Include(o => o.Lines)  // Підвантажуємо пов'язані позиції замовлення (1:N) разом із замовленням
            .OrderBy(o => o.Id)  // LINQ to Entities: сортування виконується в SQL на боці бази даних
            .AsEnumerable()  // Межа переходу: далі працюємо вже з колекцією в пам'яті C#, а не з SQL
            .Select(ToDomain)  // LINQ to Objects: перетворюємо кожен OrderRow у доменну сутність Order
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
        row.CustomerId = item.CustomerId; // з домену в рядок бд
        row.IsActive = item.IsActive;
        row.Status = item.Status;
        row.Total = item.Total;
        db.SaveChanges(); //перекладає ці зміни в SQL-запит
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
            .AsEnumerable()  // Переходимо в пам'ять C#
            .Select(ToDomain)  // Перетворюємо кожен OrderRow у доменний Order
            .Where(predicate) // Фільтруємо вже у пам'яті за переданою умовою-предикатом
            .ToList();
}
