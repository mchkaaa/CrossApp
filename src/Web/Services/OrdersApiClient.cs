using System.Globalization;
using System.Net;
using Contracts;
using Microsoft.AspNetCore.WebUtilities;

namespace Web.Services;

public sealed class OrdersApiClient(HttpClient http)
{
    private const string BaseOrdersPath = "api/v1/orders";

    public async Task<ApiDataResult<PagedResult<OrderResponseDto>>> ListAsync(
        int page = 1,
        int pageSize = 20,
        string? search = null,
        string? sortBy = null,
        bool desc = false,
        CancellationToken ct = default)
    {
        try
        {
            var query = new Dictionary<string, string?>
            {
                ["page"] = page.ToString(CultureInfo.InvariantCulture),
                ["pageSize"] = pageSize.ToString(CultureInfo.InvariantCulture)
            };

            if (!string.IsNullOrWhiteSpace(search))
            {
                query["search"] = search.Trim();
            }

            if (!string.IsNullOrWhiteSpace(sortBy))
            {
                query["sortBy"] = sortBy.Trim();
                query["desc"] = desc ? "true" : "false";
            }

            var url = QueryHelpers.AddQueryString(BaseOrdersPath, query);
            var data = await http.GetFromJsonAsync<PagedResult<OrderResponseDto>>(url, ct);

            return new ApiDataResult<PagedResult<OrderResponseDto>>(
                true,
                data ?? new PagedResult<OrderResponseDto>([], 0, page, pageSize)
            );
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new ApiDataResult<PagedResult<OrderResponseDto>>(false, Message: "Запит скасовано.");
        }
        catch (HttpRequestException)
        {
            return new ApiDataResult<PagedResult<OrderResponseDto>>(
                false,
                Message: "API недоступний. Перевірте, чи запущено src/Api."
            );
        }
    }

    public async Task<ApiDataResult<OrderResponseDto>> GetByIdAsync(string id, CancellationToken ct = default)
    {
        try
        {
            var response = await http.GetAsync($"{BaseOrdersPath}/{Uri.EscapeDataString(id)}", ct);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                var problem = await TryReadProblemAsync(response, ct);
                return new ApiDataResult<OrderResponseDto>(
                    false,
                    Message: problem?.Detail ?? problem?.Title ?? $"Замовлення '{id}' не знайдено (404)."
                );
            }

            if (!response.IsSuccessStatusCode)
            {
                var failed = await ParseErrorAsync(response, ct);
                return new ApiDataResult<OrderResponseDto>(false, Message: failed.Message, Errors: failed.Errors);
            }

            var dto = await response.Content.ReadFromJsonAsync<OrderResponseDto>(ct);
            return dto is null
                ? new ApiDataResult<OrderResponseDto>(false, Message: "Порожня відповідь сервера.")
                : new ApiDataResult<OrderResponseDto>(true, Data: dto);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new ApiDataResult<OrderResponseDto>(false, Message: "Запит скасовано.");
        }
        catch (HttpRequestException)
        {
            return new ApiDataResult<OrderResponseDto>(
                false,
                Message: "API недоступний. Перевірте, чи запущено src/Api."
            );
        }
    }

    public Task<ApiResult> CreateAsync(SaveOrderRequest request, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Post, BaseOrdersPath, request, ct);

    public Task<ApiResult> UpdateAsync(string id, SaveOrderRequest request, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Put, $"{BaseOrdersPath}/{Uri.EscapeDataString(id)}", request, ct);

    public Task<ApiResult> ConfirmAsync(string id, CancellationToken ct = default) =>
        SendEmptyBodyAsync(HttpMethod.Post, $"{BaseOrdersPath}/{Uri.EscapeDataString(id)}/confirm", ct);

    public Task<ApiResult> DeleteAsync(string id, CancellationToken ct = default) =>
        SendEmptyBodyAsync(HttpMethod.Delete, $"{BaseOrdersPath}/{Uri.EscapeDataString(id)}", ct);

    private async Task<ApiResult> SendAsync<T>(HttpMethod method, string url, T payload, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url)
            {
                Content = JsonContent.Create(payload)
            };

            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                return new ApiResult(true);
            }

            return await ParseErrorAsync(response, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new ApiResult(false, "Операцію скасовано.");
        }
        catch (HttpRequestException)
        {
            return new ApiResult(false, "API недоступний. Перевірте, чи запущено src/Api.");
        }
    }

    private async Task<ApiResult> SendEmptyBodyAsync(HttpMethod method, string url, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            using var response = await http.SendAsync(request, ct);

            if (response.IsSuccessStatusCode)
            {
                return new ApiResult(true);
            }

            return await ParseErrorAsync(response, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new ApiResult(false, "Операцію скасовано.");
        }
        catch (HttpRequestException)
        {
            return new ApiResult(false, "API недоступний. Перевірте, чи запущено src/Api.");
        }
    }

    private static async Task<ValidationProblemResponse?> TryReadProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<ValidationProblemResponse>(ct);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<ApiResult> ParseErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var problem = await TryReadProblemAsync(response, ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new ApiResult(false, problem?.Detail ?? problem?.Title ?? "Запис не знайдено (404).");
        }

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return new ApiResult(false, problem?.Detail ?? problem?.Title ?? "Конфлікт бізнес-правила (409).");
        }

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            return new ApiResult(
                false,
                Message: problem?.Detail ?? problem?.Title ?? "Дані не пройшли перевірку.",
                Errors: problem?.Errors
            );
        }

        return new ApiResult(false, problem?.Detail ?? problem?.Title ?? $"Сервер повернув {(int)response.StatusCode}.");
    }
}
