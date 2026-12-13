using System.Collections.Concurrent;
using System.Security.Cryptography;
using Api.Contracts;
using Api.Validation;
using Contracts;
using Core.Abstractions;
using CrossApp.Core;
using CrossApp.Core.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Api.Endpoints;

public static class OrderEndpoints
{
    // Потокобезпечний словник у пам'яті для збереження позицій товарів кожного замовлення
    private static readonly ConcurrentDictionary<string, List<OrderLineDto>> OrderLinesCache =
        new(StringComparer.OrdinalIgnoreCase);

    // Метод розширення, який підключає всі маршрути замовлень до маршрутизатора (наприклад, групи /api/v1)
    public static IEndpointRouteBuilder MapOrders(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/orders").WithTags("Orders");

        // 1. GET /api/v1/orders — список з пагінацією, пошуком та сортуванням
        group.MapGet("/", (
            IOrderStore store,
            CancellationToken ct,
            int page = 1,
            int pageSize = 20,
            string? search = null,
            string? customerId = null,
            string? sortBy = null,
            bool desc = false) =>
        {
            ct.ThrowIfCancellationRequested();

            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 100);

            IEnumerable<Order> query = store.List();

            if (!string.IsNullOrWhiteSpace(customerId))
            {
                var cid = customerId.Trim();
                query = query.Where(o => o.CustomerId.Equals(cid, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(o =>
                    o.Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    o.CustomerId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    o.Status.ToString().Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            query = sortBy?.Trim().ToLowerInvariant() switch
            {
                "id" => desc ? query.OrderByDescending(o => o.Id) : query.OrderBy(o => o.Id),
                "customer" or "customerid" => desc
                    ? query.OrderByDescending(o => o.CustomerId)
                    : query.OrderBy(o => o.CustomerId),
                "status" => desc
                    ? query.OrderByDescending(o => o.Status.ToString())
                    : query.OrderBy(o => o.Status.ToString()),
                "total" => desc ? query.OrderByDescending(o => o.Total) : query.OrderBy(o => o.Total),
                _ => desc ? query.OrderByDescending(o => o.Id) : query.OrderBy(o => o.Id)
            };

            ct.ThrowIfCancellationRequested();

            var filtered = query.ToList();
            var total = filtered.Count;

            var items = filtered
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(o => o.ToApiDto(OrderLinesCache.GetValueOrDefault(o.Id)))
                .ToList();

            return TypedResults.Ok(new PagedResult<OrderResponseDto>(items, total, page, pageSize));
        });

        // 2. GET /api/v1/orders/{id} — отримання одного замовлення за ID з маршруту
        group.MapGet("/{id}", Results<Ok<OrderResponseDto>, NotFound> (string id, IOrderStore store) =>
        {
            var found = store.GetById(id);
            return found is not null
                ? TypedResults.Ok(found.ToApiDto(OrderLinesCache.GetValueOrDefault(found.Id)))
                : TypedResults.NotFound();
        });

        // Додатковий маршрут: повертає лише ID та пораховану в Core суму конкретного замовлення
        group.MapGet("/{id}/total", Results<Ok<object>, NotFound> (string id, IOrderStore store) =>
        {
            var found = store.GetById(id);
            if (found is null)
            {
                return TypedResults.NotFound();
            }

            return TypedResults.Ok<object>(new { id = found.Id, total = found.Total });
        });

        // 3. POST /api/v1/orders — створення нового замовлення (підрахунок суми виконує Core)
        group.MapPost("/", Results<Created<OrderResponseDto>, ValidationProblem> (
            SaveOrderRequest request, IOrderStore store) =>
        {
            var id = "ORD-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(3)).ToUpperInvariant();
            var domainLines = request.Lines?
                .Select(l => new OrderLineAmount(l.Price, l.Quantity))
                .ToList();

            var total = Order.CalculateTotal(domainLines);
            var created = Order.Create(id, request.CustomerId.Trim(), total);
            created.IsActive = request.IsActive;

            var lines = request.Lines!
                .Select(l => new OrderLineDto(l.ProductId.Trim(), l.Price, l.Quantity))
                .ToList();

            store.Add(created);
            OrderLinesCache[created.Id] = lines;

            return TypedResults.Created($"/api/v1/orders/{created.Id}", created.ToApiDto(lines));
        })
        .AddEndpointFilter<ValidationFilter<SaveOrderRequest>>();

        // 4. PUT /api/v1/orders/{id} — повне оновлення замовлення (підрахунок суми виконує Core)
        group.MapPut("/{id}", Results<Ok<OrderResponseDto>, NotFound, ValidationProblem> (
            string id, SaveOrderRequest request, IOrderStore store) =>
        {
            var existing = store.GetById(id);
            if (existing is null)
            {
                return TypedResults.NotFound();
            }

            var domainLines = request.Lines?
                .Select(l => new OrderLineAmount(l.Price, l.Quantity))
                .ToList();

            var total = Order.CalculateTotal(domainLines);
            var replacement = Order.Create(existing.Id, request.CustomerId.Trim(), total);
            replacement.IsActive = request.IsActive;

            var lines = request.Lines!
                .Select(l => new OrderLineDto(l.ProductId.Trim(), l.Price, l.Quantity))
                .ToList();

            store.Update(replacement);
            OrderLinesCache[replacement.Id] = lines;

            return TypedResults.Ok(replacement.ToApiDto(lines));
        })
        .AddEndpointFilter<ValidationFilter<SaveOrderRequest>>();

        // Додатковий маршрут: підтвердження замовлення (переводить статус Draft -> Confirmed)
        group.MapPost("/{id}/confirm", Results<Ok<OrderResponseDto>, NotFound> (string id, IOrderStore store) =>
        {
            var existing = store.GetById(id);
            if (existing is null)
            {
                return TypedResults.NotFound();
            }

            if (existing.Status != OrderStatus.Draft)
            {
                throw new DomainException($"Неможливо підтвердити замовлення {id} у статусі {existing.Status}.");
            }

            existing.ChangeStatus(OrderStatus.Confirmed);
            store.Update(existing);

            return TypedResults.Ok(existing.ToApiDto(OrderLinesCache.GetValueOrDefault(existing.Id)));
        });

        // 5. DELETE /api/v1/orders/{id} — видалення замовлення
        group.MapDelete("/{id}", Results<NoContent, NotFound> (string id, IOrderStore store) =>
        {
            var removed = store.Remove(id);
            if (!removed)
            {
                return TypedResults.NotFound();
            }

            OrderLinesCache.TryRemove(id, out _);
            return TypedResults.NoContent();
        });

        return routes;
    }
}
