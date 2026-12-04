using Api.Contracts;
using Api.Endpoints;
using Api.Infrastructure;
using Api.Validation;
using Contracts;
using Core.Abstractions;
using FluentValidation;
using Infrastructure;
using Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

// Створюємо будівельник вебзастосунку та ініціалізуємо DI-контейнер (builder.Services)
var builder = WebApplication.CreateBuilder(args);

// Додаємо генерацію специфікації OpenAPI (опис усіх маршрутів для документації)
builder.Services.AddOpenApi();

// Вмикаємо стандартний формат помилок ProblemDetails (RFC 9457)
builder.Services.AddProblemDetails();

// Реєструємо наш обробник винятків: перетворює DomainException на 409 Conflict
builder.Services.AddExceptionHandler<DomainExceptionHandler>();

// Реєструємо валідатор FluentValidation як Scoped (створюється на кожен HTTP-запит)
builder.Services.AddScoped<IValidator<SaveOrderRequest>, SaveOrderRequestValidator>();

// Налаштовуємо CORS-політику для Web-клієнта
var webOrigin = builder.Configuration["Cors:WebOrigin"] ?? "http://localhost:5090";
builder.Services.AddCors(options =>
{
    options.AddPolicy("web", policy =>
        policy.WithOrigins(webOrigin)
              .AllowAnyHeader()
              .AllowAnyMethod());
});

// Беремо рядок підключення з конфігурації та будуємо шлях до БД від ContentRootPath
var rawConnectionString = builder.Configuration.GetConnectionString("AppDb") ?? "Data Source=data/app.db";
var csb = new SqliteConnectionStringBuilder(rawConnectionString);
if (!Path.IsPathRooted(csb.DataSource))
{
    var fullPath = Path.Combine(builder.Environment.ContentRootPath, csb.DataSource);
    Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
    csb.DataSource = fullPath;
}

// Реєструємо DbContext (Scoped за замовчуванням у AddDbContext) та сховище на EF Core
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(csb.ConnectionString, b => b.MigrationsAssembly("Infrastructure")));
builder.Services.AddScoped<IOrderStore, EfOrderStore>();

// Збираємо готовий застосунок із налаштованими сервісами
var app = builder.Build();

// Вмикаємо перехоплення винятків (викликає наш DomainExceptionHandler)
app.UseExceptionHandler();

// Перетворює порожні відповіді з кодами помилок (наприклад, 404 Not Found) на стандартний JSON ProblemDetails
app.UseStatusCodePages();

// Підключаємо CORS до мапінгу маршрутів
app.UseCors("web");

// Документацію та інтерактивний інтерфейс Scalar вмикаємо ТІЛЬКИ в режимі розробки (заради безпеки)
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();            // віддає JSON-схему API (/openapi/v1.json)
    app.MapScalarApiReference(); // відкриває візуальну сторінку тестування (/scalar/v1)

    // Застосовуємо міграції автоматично в режимі розробки
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
}

// Службовий маршрут-«пульс» для перевірки, чи живий сервер (повертає 200 OK)
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// Підключаємо всі маршрути замовлень (/api/orders) із нашого файлу OrderEndpoints.cs
app.MapOrders();

// Запускаємо вебсервер
app.Run();

// Робимо клас Program публічним, щоб інтеграційні тести (WebApplicationFactory<Program>) могли запускати API у пам'яті
public partial class Program { }