using System.ComponentModel.DataAnnotations;
using Contracts;

namespace Web.Models;

public sealed class OrderLineFormModel
{
    [Required(ErrorMessage = "ID товару обов'язковий.")]
    [StringLength(64, ErrorMessage = "Максимум 64 символи.")]
    public string ProductId { get; set; } = "";

    [Range(0.01, 1_000_000, ErrorMessage = "Ціна має бути більшою за 0.")]
    public decimal Price { get; set; } = 1m;

    [Range(1, 100_000, ErrorMessage = "Кількість має бути не менше 1.")]
    public int Quantity { get; set; } = 1;
}

public sealed class OrderFormModel
{
    public string? Id { get; set; }

    [Required(ErrorMessage = "ID клієнта обов'язковий.")]
    [StringLength(64, ErrorMessage = "Максимум 64 символи.")]
    public string CustomerId { get; set; } = "";

    public bool IsActive { get; set; } = true;

    public List<OrderLineFormModel> Lines { get; set; } =
    [
        new OrderLineFormModel()
    ];

    public decimal CalculatedTotal => Lines.Sum(l => l.Price * l.Quantity);

    public SaveOrderRequest ToRequest() =>
        new(
            CustomerId: CustomerId.Trim(),
            IsActive: IsActive,
            Lines: Lines.Select(l => new SaveOrderLineRequest(
                ProductId: l.ProductId.Trim(),
                Price: l.Price,
                Quantity: l.Quantity
            )).ToList()
        );

    public static OrderFormModel FromDto(OrderResponseDto dto) =>
        new()
        {
            Id = dto.Id,
            CustomerId = dto.CustomerId,
            IsActive = dto.IsActive,
            Lines = dto.Lines.Count > 0
                ? dto.Lines.Select(l => new OrderLineFormModel
                {
                    ProductId = l.ProductId,
                    Price = l.Price,
                    Quantity = l.Quantity
                }).ToList()
                : [new OrderLineFormModel()]
        };
}
