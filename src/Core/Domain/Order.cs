using CrossApp.Core.Dto;

namespace CrossApp.Core.Domain;

public enum OrderStatus
{
    Draft,
    Confirmed,
    Cancelled
}

public sealed record OrderLineAmount(decimal Price, int Quantity)
{
    public decimal Subtotal => Price * Quantity;
}

public class Order
{
    public string Id { get; }
    public string CustomerId { get; }
    public bool IsActive { get; set; } = true;
    public OrderStatus Status { get; private set; } = OrderStatus.Draft;
    public decimal Total { get; private set; }

    private Order(string id, string customerId, decimal total)
    {
        if (total < 0m)
        {
            throw new DomainException("Сума замовлення не може бути від'ємною.");
        }

        Id = id;
        CustomerId = customerId;
        Total = total;
    }

    public static Order Create(string id, string customerId, decimal total = 0m)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new DomainException("ID замовлення не може бути порожнім!");
        }

        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new DomainException("ID клієнта не може бути порожнім!");
        }

        return new Order(id.Trim(), customerId.Trim(), total);
    }

    public static decimal CalculateTotal(IEnumerable<OrderLineAmount>? lines)
    {
        if (lines is null)
        {
            return 0m;
        }

        decimal sum = 0m;
        foreach (var line in lines)
        {
            if (line.Price < 0m)
            {
                throw new DomainException("Ціна позиції замовлення не може бути від'ємною.");
            }

            if (line.Quantity <= 0)
            {
                throw new DomainException("Кількість позиції замовлення має бути більшою за нуль.");
            }

            sum += line.Subtotal;
        }

        return sum;
    }

    public void RecalculateTotal(IEnumerable<OrderLineAmount>? lines)
    {
        Total = CalculateTotal(lines);
    }

    public void ChangeStatus(OrderStatus newStatus)
    {
        bool isValidTransition = (Status, newStatus) switch
        {
            (OrderStatus.Draft, OrderStatus.Confirmed) => true,
            (OrderStatus.Draft, OrderStatus.Cancelled) => true,
            (OrderStatus.Confirmed, OrderStatus.Cancelled) => true,
            _ => false
        };

        if (!isValidTransition)
        {
            throw new DomainException($"Неприпустимий перехід статусу замовлення з {Status} у {newStatus}.");
        }

        Status = newStatus;
    }

    public static Order FromDto(OrderDto dto)
    {
        var order = new Order(dto.Id, dto.CustomerId, dto.Total)
        {
            IsActive = dto.IsActive,
            Status = dto.Status
        };
        return order;
    }

    public OrderDto ToDto()
    {
        return new OrderDto(Id, CustomerId, IsActive, Status, Total);
    }
}
