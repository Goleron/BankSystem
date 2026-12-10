namespace BankSystem.Core;

public sealed class BankState
{
    public List<User> Users { get; set; } = [];
    public List<BankAccount> Accounts { get; set; } = [];
    public List<Transaction> Transactions { get; set; } = [];
    public List<SavingsDeposit> Savings { get; set; } = [];
    public int NextUserId { get; set; } = 1006;
    public int NextAccountId { get; set; } = 10007;
    public int NextTransactionId { get; set; } = 1;
    public int NextDepositId { get; set; } = 1;
}

public sealed class User
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Phone { get; init; } = "";
    public int Age { get; init; }
    public string PinHash { get; set; } = "";
    public bool Blocked { get; set; }
    public int FailedLogins { get; set; }
}

public sealed class BankAccount
{
    public int Id { get; init; }
    public int UserId { get; init; }
    public string Name { get; init; } = "";
    public decimal Balance { get; set; }
}

public enum TransactionType { Deposit, Withdrawal, Transfer, SavingsOpen, SavingsClose }

public sealed record Transaction(string Id, DateTime At, TransactionType Type, decimal Amount,
    decimal Fee, int? FromAccount, int? ToAccount, int OwnerId, int? RecipientId, string Status);
public sealed record SavingsDeposit(int Id, int UserId, int AccountId, decimal Amount,
    int Months, DateOnly OpenedOn, DateOnly MaturesOn);
public sealed record Outcome<T>(bool Success, string Message, T? Value = default);
public sealed record TransferQuote(string Recipient, decimal Amount, decimal Fee, decimal Total);
public sealed record CreditQuote(decimal Total, decimal Overpayment, decimal MonthlyPayment);

public interface IBankStore
{
    BankState State { get; }
    void Save();
}

public sealed class MemoryBankStore(BankState? initialState = null) : IBankStore
{
    public BankState State { get; } = initialState ?? BankSeed.Create();
    public void Save() { }
}

public interface IBankClock
{
    DateTime Now { get; }
}

public sealed class TrainingClock(DateTime now) : IBankClock
{
    public DateTime Now { get; private set; } = now;
    public void Set(DateTime time) => Now = time;
}

public static class BankSeed
{
    public static BankState Create()
    {
        var state = new BankState();
        Add(1001, "Иван Иванов", "9001234567", "1234", 31, 10001, 25000m);
        state.Accounts.Add(new() { Id = 10002, UserId = 1001, Name = "Накопительный", Balance = 10000m });
        Add(1002, "Алексей Петров", "9001234568", "2345", 38, 10003, 175000m);
        Add(1003, "Мария Соколова", "9001234569", "3456", 27, 10004, 10000m);
        Add(1004, "Ольга Орлова", "9001234570", "4567", 46, 10005, 38000m, blocked: true);
        Add(1005, "Антон Ким", "9001234571", "5678", 22, 10006, 0m);
        return state;

        void Add(int userId, string name, string phone, string pin, int age, int accountId,
            decimal balance, bool blocked = false)
        {
            state.Users.Add(new() { Id = userId, Name = name, Phone = phone, Age = age,
                PinHash = AuthService.HashPin(pin), Blocked = blocked });
            state.Accounts.Add(new() { Id = accountId, UserId = userId, Name = "Основной", Balance = balance });
        }
    }
}

public sealed class BankService
{
    public BankService(IBankStore store, IBankClock clock)
    {
        Auth = new(store);
        Accounts = new(store);
        Deposits = new(store, clock);
        Withdrawals = new(store, clock);
        Transfers = new(store, clock);
        Transactions = new(store);
        Savings = new(store, clock);
        Credit = new();
    }

    public AuthService Auth { get; }
    public AccountService Accounts { get; }
    public DepositService Deposits { get; }
    public WithdrawalService Withdrawals { get; }
    public TransferService Transfers { get; }
    public TransactionService Transactions { get; }
    public SavingsService Savings { get; }
    public CreditCalculator Credit { get; }
}

internal static class Rules
{
    public static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    public static bool IsCurrency(decimal amount) => decimal.Round(amount, 2) == amount;
    public static Outcome<T> Ok<T>(T value, string message = "Выполнено.") => new(true, message, value);
    public static Outcome<T> Fail<T>(string message) => new(false, message);
    public static bool Active(BankState state, int userId) =>
        state.Users.Any(user => user.Id == userId && !user.Blocked);
    public static BankAccount? OwnedAccount(BankState state, int userId, int accountId) =>
        Active(state, userId) ? state.Accounts.Find(a => a.Id == accountId && a.UserId == userId) : null;

    public static decimal UsedToday(BankState state, int userId, TransactionType type, DateTime now) =>
        state.Transactions.Where(t => t.OwnerId == userId && t.Type == type &&
            t.At.Date == now.Date && t.Status == "SUCCESS").Sum(t => t.Amount);

    public static Transaction Record(BankState state, DateTime now, TransactionType type, decimal amount,
        int userId, int? from = null, int? to = null, decimal fee = 0, int? recipient = null)
    {
        var transaction = new Transaction($"TX-{state.NextTransactionId++:D6}", now, type,
            amount, fee, from, to, userId, recipient, "SUCCESS");
        state.Transactions.Add(transaction);
        return transaction;
    }
}
