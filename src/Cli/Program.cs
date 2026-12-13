using System.Diagnostics;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using Core.Abstractions;
using Core.Configuration; // ДОДАНО: Для класів AppOptions
using Core.Storage;
using CrossApp.Core;
using CrossApp.Core.Domain;
using CrossApp.Core.Events;
using CrossApp.Core.Reports;
using CrossApp.Core.Services;
using Microsoft.Extensions.Configuration; // ДОДАНО: Для конфігурації
// ==========================================
// 1. ІНІЦІАЛІЗАЦІЯ ТА КОНФІГУРАЦІЯ (Лабораторна 9)
// ==========================================
Console.OutputEncoding = System.Text.Encoding.UTF8;

// Читаємо ім'я середовища зі змінних ОС
var envName = Environment.GetEnvironmentVariable("CROSSAPP_ENVIRONMENT") ?? "Development";

// Збираємо стек конфігурації (Лабораторна 9)
var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory) // базовий каталог скомпільованих файлів
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .AddJsonFile($"appsettings.{envName}.json", optional: true)
    .AddUserSecrets(Assembly.GetExecutingAssembly(), optional: true)
    .AddEnvironmentVariables(prefix: "CROSSAPP_")
    .AddCommandLine(args)
    .Build();

// Біндимо налаштування в класи
var options = config.Get<AppOptions>() ?? new AppOptions();

// Підтримка старої змінної середовища
var legacy = Environment.GetEnvironmentVariable("CROSSAPP_DATA_PATH");
var storage = new StorageOptions
{
    DataPath = string.IsNullOrWhiteSpace(legacy) ? options.Storage.DataPath : legacy,
    FileName = options.Storage.FileName
};

// Читаємо Secret
var apiKey = config["Integration:ApiKey"];
var fullDataPath = storage.ResolveFullPath(AppContext.BaseDirectory);

// Виводимо для захисту
Console.WriteLine($"Файл даних: {fullDataPath}");
Console.WriteLine(apiKey is null ? "ApiKey: не заданий" : $"ApiKey: присутній, довжина {apiKey.Length}\n");

IOrderStore store = StoreFactory.Create(args);

var logsFolder = Path.Combine(AppContext.BaseDirectory, "logs");
Directory.CreateDirectory(logsFolder);

var consoleSink = new ConsoleSink();
var fileSink = new FileSink(Path.Combine(logsFolder, "sink_events.log"));

var service = new OrderService(store, consoleSink);

Console.WriteLine($"Сховище: {store.GetType().Name}\n");

// ==========================================
// 2. ПІДПИСКА НА ПОДІЇ
// ==========================================
var logPath = Path.Combine(logsFolder, "app.log");

void OnOrderChanged(object? sender, OrderChangedEventArgs e)
{
    var line = $"{e.At:HH:mm:ss} {e.Kind,-14} {e.OrderId} -> товарів: {e.LinesCount}, сума: {e.Total} {options.Orders.Currency}";
    Console.WriteLine($"[ПОДІЯ] {line}");
    File.AppendAllText(logPath, line + Environment.NewLine);
}

int changes = 0;
service.Changed += (_, _) => changes++;
service.Changed += OnOrderChanged;

// ==========================================
// 3. ДОПОМІЖНИЙ МЕТОД TryDo
// ==========================================
void TryDo(string title, Action action)
{
    Console.WriteLine($"=== {title} ===");
    try
    {
        action();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"БЛОКУВАННЯ / ПОМИЛКА: {ex.Message}");
    }
}

// ==========================================
// 4. СЦЕНАРІЇ РОБОТИ (Лабораторна 6)
// ==========================================
string cid = "CUST-777";
string o1 = "ORD-" + Guid.NewGuid().ToString("N")[..4];
string o2 = "ORD-" + Guid.NewGuid().ToString("N")[..4];
string o3 = "ORD-" + Guid.NewGuid().ToString("N")[..4];
string o4 = "ORD-" + Guid.NewGuid().ToString("N")[..4];

TryDo("Сценарій 1: Успішне створення замовлень", () =>
{
    service.CreateOrder(o1, cid);
    service.CreateOrder(o2, cid);
});

TryDo("Сценарій 2: Відписка", () =>
{
    service.Changed -= OnOrderChanged;
    service.CreateOrder(o3, cid);
});

TryDo("Сценарій 3: Відмова (Перевищення ліміту)", () =>
{
    service.CreateOrder(o4, cid);
});

TryDo("Сценарій 4: Action для імпорту", () =>
{
    service.ImportOrders(CliProgramDefaults.ImportData, errorMsg => Console.WriteLine($"[ПОМИЛКА ІМПОРТУ]: {errorMsg}"));
});

// ==========================================
// 5. ДЕМОНСТРАЦІЯ ВІДКЛАДЕНОГО ВИКОНАННЯ (Лабораторна 7)
// ==========================================
Console.WriteLine("\n=== Демо відкладеного виконання ===");
var sourceList = store.List().ToList();

var query = sourceList.Where(o => o.Total > 1000m);
Console.WriteLine($"Дорогих замовлень до змін: {query.Count()}");

sourceList.Add(Order.Create("ORD-DEMO", "CUST-001", 5000m));
Console.WriteLine($"Дорогих замовлень після змін: {query.Count()}");

var snapshot = query.ToList();
sourceList.Clear();
Console.WriteLine($"У знімку лишилось: {snapshot.Count}\n");

// ==========================================
// 6. ЗВІТИ ТА ІМПОРТ ЧЕРЕЗ CLI
// ==========================================
var items = store.List();
var command = args.FirstOrDefault() ?? "report-top";

Console.WriteLine($"=== КОМАНДА: {command} ===");
switch (command)
{
    // ==========================================
    // ЛАБОРАТОРНА 9: ЕКСПОРТ (Вивід збереженого файлу)
    // ==========================================
    case "--export":
    case "export":
        {
            var exportList = items.ToList();
            Console.WriteLine($"Експортовано {exportList.Count} записів.");

            // 1. Гарантуємо, що папка існує (програма сама створить C:\Temp\MyData)
            var dir = Path.GetDirectoryName(fullDataPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            // 2. Серіалізуємо дані в JSON та записуємо (експортуємо) у файл
            var optionsJson = new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
            var jsonText = JsonSerializer.Serialize(exportList, optionsJson);
            File.WriteAllText(fullDataPath, jsonText);

            // 3. Виводимо результат у консоль
            Console.WriteLine($"{fullDataPath}:");
            Console.WriteLine(jsonText);
            break;
        }

    // ==========================================
    // ЛАБОРАТОРНА 8 + 9: АСИНХРОННИЙ ІМПОРТ З КОНФІГУРАЦІЄЮ
    // ==========================================
    case "--file":
    case "import":
        {
            using var userCts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                userCts.Cancel();
            };

            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(userCts.Token, timeoutCts.Token);

            // Тепер беремо шлях із конфігурації
            var dataPath = fullDataPath;

            Console.WriteLine("Починаємо імпорт (натисніть Ctrl+C для скасування)...");

            var progress = new Progress<int>(p =>
            {
                Console.Write($"\r[Імпорт] Завантажено записів: {p}");
            });

            try
            {
                var importer = new JsonOrderImporter();
                var added = await service.ImportAsync(importer, dataPath, progress, linkedCts.Token);
                Console.WriteLine($"\nУспішно завершено. Разом додано: {added}");
            }
            catch (OperationCanceledException)
            {
                if (timeoutCts.IsCancellationRequested)
                {
                    Console.WriteLine("\nІмпорт скасовано автоматично: перевищено ліміт часу (30 сек).");
                }
                else
                {
                    Console.WriteLine("\nІмпорт скасовано користувачем (Ctrl+C).");
                }
            }
            catch (DomainException ex)
            {
                Console.WriteLine($"\nДані відхилено: {ex.Message}");
            }
            catch (FileNotFoundException)
            {
                Console.WriteLine($"\nФайл не знайдено: {dataPath}");
            }

            break;
        }

    // ==========================================
    // ЗВІТИ LINQ
    // ==========================================
    case "report-top":
        PrintOrders(ReportService.TopByTotal(items, 5), options.Orders.Currency);
        break;
    case "report-expensive":
        PrintOrders(ReportService.ExpensiveOrders(items, 1000m), options.Orders.Currency);
        break;
    case "report-groups":
        foreach (var g in ReportService.ByStatus(items))
        {
            Console.WriteLine($"Статус: {g.Status,-10} | позицій: {g.Count,3} | сумарно: {g.TotalSum} {options.Orders.Currency}");
        }

        break;
    case "report-sum":
        var t = ReportService.Totals(items);
        Console.WriteLine($"Позицій {t.Items}, всього {t.TotalSum} {options.Orders.Currency}, середній чек {t.Average:F2} {options.Orders.Currency}, макс {t.Max} {options.Orders.Currency}");
        break;

    case "report-bonus":
        Console.WriteLine("\n--- ЗАВДАННЯ 1: GroupJoin (Клієнти × Замовлення) ---");
        Core.Domain.Customer[] customers =
        [
          new("CUST-001"),
          new("CUST-002"),
          new("CUST-999")
        ];
        foreach (var c in ReportService.CustomerStats(customers, items))
        {
            Console.WriteLine($"Клієнт: {c.CustomerId,-10} | Замовлень: {c.OrdersCount,2} | Сума: {c.TotalSum,6} {options.Orders.Currency}");
        }

        Console.WriteLine("\n--- ЗАВДАННЯ 3: Синтаксис запитів (from ... group) ---");
        foreach (var g in ReportService.ByStatusQuerySyntax(items))
        {
            Console.WriteLine($"Статус: {g.Status,-10} | позицій: {g.Count,3} | сумарно: {g.TotalSum} {options.Orders.Currency}");
        }

        Console.WriteLine("\n--- ЗАВДАННЯ 4: Вимір часу Stopwatch (100 000 записів) ---");
        var rand = Random.Shared;
        var massiveData = Enumerable.Range(1, 100_000)
            .Select(i => Order.Create($"O-{i}", $"C-{rand.Next(1, 100)}", rand.Next(10, 5000)))
            .ToList();

        var sw = Stopwatch.StartNew();
        var sum1 = massiveData.Where(o => o.Total > 1000).Sum(o => o.Total);
        sw.Stop();
        Console.WriteLine($"Без ToList в середині: {sw.ElapsedMilliseconds} мс (Сума: {sum1})");

        sw.Restart();
        var sum2 = massiveData.ToList().Where(o => o.Total > 1000).ToList().Sum(o => o.Total);
        sw.Stop();
        Console.WriteLine($"З ToList в середині:   {sw.ElapsedMilliseconds} мс (Сума: {sum2})");
        break;

    default:
        Console.WriteLine("Команди: import | export | report-top | report-expensive | report-groups | report-sum | report-bonus");
        break;
}

// Допоміжний метод для виводу таблиці (додали валюту)
static void PrintOrders(IReadOnlyList<CrossApp.Core.Reports.OrderLine> lines, string currency)
{
    foreach (var l in lines)
    {
        Console.WriteLine($" {l.OrderId,-10} Клієнт: {l.CustomerId,-12} Сума: {l.Total,8} {currency}  Статус: {l.Status}");
    }
}

// ==========================================
// 7. ОГОЛОШЕННЯ КЛАСІВ (Має бути в самому кінці файлу!)
// ==========================================
internal static class CliProgramDefaults
{
    internal static readonly string[] ImportData = ["ORD-999", string.Empty, "ORD-777"];
}

internal sealed class ConsoleSink : INotificationSink
{
    public void Notify(string message) => Console.WriteLine($"[ConsoleSink] {message}");
}

internal sealed class FileSink(string filePath) : INotificationSink
{
    public void Notify(string message) => File.AppendAllText(filePath, $"[FileSink] {message}\n");
}
