using System.Globalization;
using System.Text;
using BankSystem.Core;
using BankSystem.Data;

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = Encoding.UTF8;
string storagePath = Path.Combine(AppContext.BaseDirectory, "Storage", "bank.json");
DateTime start = new(2026, 12, 10, 10, 0, 0);
bool reset = false;
for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--data" when i + 1 < args.Length:
            storagePath = args[++i];
            break;
        case "--date" when i + 1 < args.Length && DateTime.TryParseExact(
            args[i + 1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            && date.Year is >= 2000 and <= 2099:
            start = date.AddHours(10);
            i++;
            break;
        case "--reset":
            reset = true;
            break;
        default:
            Console.WriteLine("Параметры: [--data путь] [--date YYYY-MM-DD] [--reset]");
            return 2;
    }
}

JsonBankStore store;
try
{
    store = new JsonBankStore(storagePath, reset);
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
{
    Console.WriteLine($"Не удалось открыть хранилище: {error.Message}");
    return 2;
}

using (store)
{
    var clock = new TrainingClock(start);
    var app = new BankConsole(new BankService(store, clock), clock,
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(storagePath))!, "Exports"));
    app.Run();
}
return 0;
