using CrossApp.Core;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Api.Infrastructure;

// Клас-обробник винятків (реалізує стандартний інтерфейс ASP.NET Core IExceptionHandler)
// Отримує IProblemDetailsService з DI для формування красивої JSON-відповіді
public sealed class DomainExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    // Метод викликається автоматично щоразу, коли в програмі вилітає будь-яка помилка (exception)
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // Перевіряємо, чи це саме наша бізнес-помилка (DomainException).
        // Якщо ні (наприклад, впала база чи мережа) — повертаємо false, і помилка піде далі як 500
        if (exception is not DomainException domainEx)
            return false;

        // Встановлюємо HTTP-код відповіді 409 Conflict (конфлікт бізнес-логіки)
        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;

        // Формуємо та відправляємо клієнту стандартизований JSON у форматі ProblemDetails
        // Повертаємо true — це сигнал системі, що помилку успішно оброблено
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Порушення бізнес-правила (Domain Conflict)", // загальна назва помилки
                Detail = domainEx.Message, // конкретний текст помилки з домену (без технічного stack trace)
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.10" // посилання на стандарт HTTP 409
            }
        });
    }
}