using CrossApp.Core.Domain;

namespace Infrastructure.Persistence;

public sealed class OrderRow
{
    public string Id { get; set; } = "";
    public string CustomerId { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public OrderStatus Status { get; set; } = OrderStatus.Draft;
    public decimal Total { get; set; }
    public List<OrderLineRow> Lines { get; set; } = [];
}
