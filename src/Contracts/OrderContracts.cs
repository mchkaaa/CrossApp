using System.ComponentModel.DataAnnotations;

namespace Contracts;

public sealed record OrderLineDto(string ProductId, decimal Price, int Quantity);

public sealed record OrderResponseDto(
    string Id,
    string CustomerId,
    bool IsActive,
    string Status,
    decimal Total,
    IReadOnlyList<OrderLineDto> Lines
);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Total,
    int Page,
    int PageSize
);

public sealed record SaveOrderLineRequest(
    string ProductId,
    decimal Price,
    int Quantity
);

public sealed record SaveOrderRequest(
    string CustomerId,
    bool IsActive = true,
    List<SaveOrderLineRequest>? Lines = null
)
{
    public decimal CalculateTotal() =>
        Lines?.Sum(l => l.Price * l.Quantity) ?? 0m;
}

public sealed record ApiResult(
    bool Ok,
    string? Message = null,
    Dictionary<string, string[]>? Errors = null
);

public sealed record ApiDataResult<T>(
    bool Ok,
    T? Data = default,
    string? Message = null,
    Dictionary<string, string[]>? Errors = null
);

public sealed record ValidationProblemResponse(
    string? Title,
    string? Detail,
    Dictionary<string, string[]>? Errors
);