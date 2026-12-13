using Web.Components;
using Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Реєструємо Razor Components та інтерактивний режим Server (.NET 10)
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Читаємо базову адресу API з appsettings.json / змінних середовища (жодних хардкодів у .razor)
var apiBaseUrl = builder.Configuration["Api:BaseUrl"]
    ?? throw new InvalidOperationException("Не задано ключ конфігурації Api:BaseUrl.");

// Реєструємо типізований HttpClient для OrdersApiClient з базовою адресою API з конфігурації
builder.Services.AddHttpClient<OrdersApiClient>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
