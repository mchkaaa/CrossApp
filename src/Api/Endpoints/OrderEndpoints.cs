using System.Collections.Concurrent;
using System.Security.Cryptography;
using Api.Contracts;
using Api.Validation;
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

    // Метод розширення, який підключає всі маршрути замовлень у Program.cs
    public static void MapOrders(this WebApplication app)
    {
        // Спільний префікс для всіх маршрутів + групування 
        var group = app.MapGroup("/api/orders").WithTags("Orders");

        // 1. GET /api/orders — список з пагінацією та пошуком
        // Параметри page, pageSize, search, customerId ASP.NET Core бере з рядка запиту
        group.MapGet("/", (
            IOrderStore store,
            int page = 1,
            int pageSize = 20,
            string? search = null,
            string? customerId = null) =>
        {
            page = Math.Max(1, page); 
            pageSize = Math.Clamp(pageSize, 1, 100); // розмір сторінки в межах від 1 до 100

            IEnumerable<Order> query = store.List();

            // Фільтрація за ID клієнта 
            if (!string.IsNullOrWhiteSpace(customerId))
            {
                var cid = customerId.Trim();
                query = query.Where(o => o.CustomerId.Equals(cid, StringComparison.OrdinalIgnoreCase));
            }

            // Пошук за ID замовлення, клієнтом або статусом
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(o =>
                    o.Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    o.CustomerId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    o.Status.ToString().Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            var filtered = query.ToList();
            var total = filtered.Count; // загальна кількість знайдених записів (для пагінації на клієнті)

            // Беремо потрібну сторінку і перетворюємо доменні об'єкти в DTO
            var items = filtered
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(o => o.ToApiDto(OrderLinesCache.GetValueOrDefault(o.Id)))
                .ToList();

            return TypedResults.Ok(new PagedResult<OrderResponseDto>(items, total, page, pageSize));
        });

        // 2. GET /api/orders/{id} — отримання одного замовлення за ID з маршруту
        group.MapGet("/{id}", Results<Ok<OrderResponseDto>, NotFound> (string id, IOrderStore store) =>
        {
            var found = store.GetById(id);
            return found is not null
                ? TypedResults.Ok(found.ToApiDto(OrderLinesCache.GetValueOrDefault(found.Id))) // 200 OK
                : TypedResults.NotFound(); // 404 Not Found
        });

        // Додатковий маршрут: повертає лише ID та пораховану суму конкретного замовлення
        group.MapGet("/{id}/total", Results<Ok<object>, NotFound> (string id, IOrderStore store) =>
        {
            var found = store.GetById(id);
            if (found is null)
                return TypedResults.NotFound();

            return TypedResults.Ok<object>(new { id = found.Id, total = found.Total });
        });

        // 3. POST /api/orders — створення нового замовлення (request береться з JSON-тіла)
        group.MapPost("/", Results<Created<OrderResponseDto>, ValidationProblem> (
            SaveOrderRequest request, IOrderStore store) =>
        {
            // Генеруємо унікальний ID формату ORD-XXXXXX
            var id = "ORD-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(3)).ToUpperInvariant();
            var total = request.CalculateTotal();

            // Створюємо доменну сутність Order через фабричний метод Core
            var created = Order.Create(id, request.CustomerId.Trim(), total);
            created.IsActive = request.IsActive;

            var lines = request.Lines!
                .Select(l => new OrderLineDto(l.ProductId.Trim(), l.Price, l.Quantity))
                .ToList();

            store.Add(created);
            OrderLinesCache[created.Id] = lines;

            // Повертаємо 201 Created, заголовок Location та створений DTO
            return TypedResults.Created($"/api/orders/{created.Id}", created.ToApiDto(lines));
        })
        .AddEndpointFilter<ValidationFilter<SaveOrderRequest>>(); // перед виконанням перевіряє JSON через FluentValidation (400 при помилці)

        // 4. PUT /api/orders/{id} — повне оновлення замовлення (ідемпотентна операція)
        group.MapPut("/{id}", Results<Ok<OrderResponseDto>, NotFound, ValidationProblem> (
            string id, SaveOrderRequest request, IOrderStore store) =>
        {
            var existing = store.GetById(id);
            if (existing is null)
                return TypedResults.NotFound(); // 404, якщо такого замовлення немає

            var total = request.CalculateTotal();
            var replacement = Order.Create(existing.Id, request.CustomerId.Trim(), total);
            replacement.IsActive = request.IsActive;

            var lines = request.Lines!
                .Select(l => new OrderLineDto(l.ProductId.Trim(), l.Price, l.Quantity))
                .ToList();

            store.Update(replacement);
            OrderLinesCache[replacement.Id] = lines;

            return TypedResults.Ok(replacement.ToApiDto(lines)); // 200 OK
        })
        .AddEndpointFilter<ValidationFilter<SaveOrderRequest>>(); // валідація вхідного DTO до входу в метод

        // Додатковий маршрут: підтвердження замовлення (переводить статус Draft -> Confirmed)
        group.MapPost("/{id}/confirm", Results<Ok<OrderResponseDto>, NotFound> (string id, IOrderStore store) =>
        {
            var existing = store.GetById(id);
            if (existing is null)
                return TypedResults.NotFound();

            // Якщо статус вже не Draft, кидаємо DomainException -> DomainExceptionHandler перетворить його на 409 Conflict
            if (existing.Status != OrderStatus.Draft)
                throw new DomainException($"Неможливо підтвердити замовлення {id} у статусі {existing.Status}.");

            existing.ChangeStatus(OrderStatus.Confirmed);
            store.Update(existing);

            return TypedResults.Ok(existing.ToApiDto(OrderLinesCache.GetValueOrDefault(existing.Id)));
        });

        // 5. DELETE /api/orders/{id} — видалення замовлення
        group.MapDelete("/{id}", Results<NoContent, NotFound> (string id, IOrderStore store) =>
        {
            var removed = store.Remove(id);
            if (!removed)
                return TypedResults.NotFound(); // 404, якщо вже видалено або не існувало

            OrderLinesCache.TryRemove(id, out _);
            return TypedResults.NoContent(); // 204 No Content (успішно видалено, тіло відповіді порожнє)
        });
    }
}