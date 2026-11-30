using CrossApp.Core.Domain;

namespace Api.Contracts;

//віддає клієнту
public sealed record OrderLineDto(string ProductId, decimal Price, int Quantity); //один товар у замовленні

public sealed record OrderResponseDto(  //сервер віддає клієнту
    string Id,
    string CustomerId,
    bool IsActive,
    string Status,
    decimal Total,
    IReadOnlyList<OrderLineDto> Lines
);

public sealed record PagedResult<T>( //обгортка для пагінації
    IReadOnlyList<T> Items,
    int Total,
    int Page,
    int PageSize
);

public static class OrderMappings  //із домену в DTO
{
    public static OrderResponseDto ToApiDto(this Order order, IReadOnlyList<OrderLineDto>? lines = null) =>
        new(
            order.Id,
            order.CustomerId,
            order.IsActive,
            order.Status.ToString(),
            order.Total,
            lines ?? []
        );
}