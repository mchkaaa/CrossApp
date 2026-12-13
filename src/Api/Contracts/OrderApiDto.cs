using Contracts;
using CrossApp.Core.Domain;

namespace Api.Contracts;

public static class OrderMappings
{
    public static OrderResponseDto ToApiDto(this Order order, IReadOnlyList<OrderLineDto>? lines = null) =>
        new(
            Id: order.Id,
            CustomerId: order.CustomerId,
            IsActive: order.IsActive,
            Status: order.Status.ToString(),
            Total: order.Total,
            Lines: lines ?? []
        );
}
