using System.Text;
using System.Text.Json;
using BankSystem.Core;

namespace BankSystem.Data;

public sealed class JsonBankStore : IBankStore, IDisposable
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _path;
    private readonly FileStream _sessionLock;
    private readonly Dictionary<int, decimal> _loadedBalances;

    public JsonBankStore(string path, bool reset = false)
    {
        _path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _sessionLock = new FileStream(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            State = !reset && File.Exists(_path)
                ? JsonSerializer.Deserialize<BankState>(File.ReadAllText(_path), Options)
                    ?? throw new JsonException("В файле нет состояния банка.")
                : BankSeed.Create();
            _loadedBalances = State.Accounts.ToDictionary(account => account.Id, account => account.Balance);
            if (reset || !File.Exists(_path)) Save();
        }
        catch
        {
            _sessionLock.Dispose();
            throw;
        }
    }

    public BankState State { get; }

    public void Save()
    {
        var snapshot = new BankState
        {
            Users = State.Users,
            Accounts = State.Accounts.Select(account => new BankAccount
            {
                Id = account.Id, UserId = account.UserId, Name = account.Name,
                Balance = _loadedBalances.GetValueOrDefault(account.Id)
            }).ToList(),
            Transactions = State.Transactions,
            Savings = State.Savings,
            NextUserId = State.NextUserId,
            NextAccountId = State.NextAccountId,
            NextTransactionId = State.NextTransactionId,
            NextDepositId = State.NextDepositId
        };
        string temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(snapshot, Options), Encoding.UTF8);
        File.Move(temporary, _path, overwrite: true);
    }

    public void Dispose() => _sessionLock.Dispose();
}

public static class CsvHistory
{
    public static void Write(string path, IEnumerable<Transaction> transactions)
    {
        using var output = new StreamWriter(path, false, new UTF8Encoding(true));
        output.WriteLine("id,date,type,amount,fee,from_account,to_account,status");
        foreach (var t in transactions)
            output.WriteLine(FormattableString.Invariant(
                $"{t.Id},{t.At:yyyy-MM-dd HH:mm:ss},{t.Type},{t.Amount:F2},{t.Fee:F2},{t.FromAccount},{t.ToAccount},{t.Status}"));
    }
}
