namespace BankSystem.Core;

public sealed class DepositService(IBankStore store, IBankClock clock)
{
    public bool ValidateAmount(decimal amount) => Rules.IsCurrency(amount) &&
        Math.Abs(amount) > 100m && Math.Abs(amount) <= 150000m;

    public bool CheckDailyLimit(int userId, decimal amount) => Math.Abs(amount) <= 300000m;

    public Outcome<Transaction> Deposit(int userId, int accountId, decimal amount)
    {
        var state = store.State;
        var account = Rules.OwnedAccount(state, userId, accountId);
        if (account is null) return Rules.Fail<Transaction>("Счёт недоступен.");
        if (!ValidateAmount(amount) || !CheckDailyLimit(userId, amount))
            return Rules.Fail<Transaction>("Недопустимая сумма или превышен лимит.");
        account.Balance += amount;
        var entry = Rules.Record(state, clock.Now, TransactionType.Deposit, amount, userId, to: accountId);
        store.Save();
        return Rules.Ok(entry);
    }
}

public sealed class WithdrawalService(IBankStore store, IBankClock clock)
{
    public static decimal CalculateCommission(decimal amount) =>
        amount >= 10000m ? Rules.Round(amount * 0.01m) : 0m;

    public bool CheckDailyLimit(int userId, decimal amount) =>
        Rules.UsedToday(store.State, userId, TransactionType.Withdrawal, clock.Now) + amount <= 100000m;

    public Outcome<Transaction> Withdraw(int userId, int accountId, decimal amount)
    {
        var state = store.State;
        var account = Rules.OwnedAccount(state, userId, accountId);
        if (account is null) return Rules.Fail<Transaction>("Счёт недоступен.");
        if (amount is < 100m or > 50000m || !Rules.IsCurrency(amount) || !CheckDailyLimit(userId, amount))
            return Rules.Fail<Transaction>("Недопустимая сумма или превышен лимит.");

        decimal fee = CalculateCommission(amount);
        if (amount >= account.Balance)
        {
            Rules.Record(state, clock.Now, TransactionType.Withdrawal, amount, userId, from: accountId, fee: fee);
            store.Save();
            return Rules.Fail<Transaction>("Недостаточно средств.");
        }

        account.Balance -= amount + fee;
        var entry = Rules.Record(state, clock.Now, TransactionType.Withdrawal, amount, userId, from: accountId, fee: fee);
        store.Save();
        return Rules.Ok(entry);
    }
}

public sealed class TransferService(IBankStore store, IBankClock clock)
{
    public static decimal CalculateCommission(decimal amount, bool ownAccounts) =>
        Rules.Round(amount * (ownAccounts ? 0.002m : 0.005m));

    public Outcome<TransferQuote> ValidateTransfer(int userId, int from, int to, decimal amount)
    {
        var state = store.State;
        var sender = Rules.OwnedAccount(state, userId, from);
        if (sender is null) return Rules.Fail<TransferQuote>("Счёт отправителя недоступен.");
        if (amount is < 1m or > 100000m || !Rules.IsCurrency(amount))
            return Rules.Fail<TransferQuote>("Недопустимая сумма.");
        if (Rules.UsedToday(state, userId, TransactionType.Transfer, clock.Now) + amount > 200000m)
            return Rules.Fail<TransferQuote>("Дневной лимит исчерпан.");
        var recipient = state.Accounts.Find(a => a.Id == to);
        var user = recipient is null ? null : state.Users.Single(u => u.Id == recipient.UserId);
        if (user is { Blocked: true }) return Rules.Fail<TransferQuote>("Получатель заблокирован.");
        decimal fee = CalculateCommission(amount, recipient?.UserId == userId);
        if (sender.Balance < amount + fee) return Rules.Fail<TransferQuote>("Недостаточно средств.");
        return Rules.Ok(new TransferQuote(user?.Name ?? "Получатель не найден", amount, fee, amount + fee));
    }

    public Outcome<Transaction> Transfer(int userId, int from, int to, decimal amount, bool confirmed)
    {
        var state = store.State;
        var quote = ValidateTransfer(userId, from, to, amount);
        var sender = Rules.OwnedAccount(state, userId, from);
        if (!quote.Success) return Rules.Fail<Transaction>(quote.Message);

        var receiver = state.Accounts.Find(a => a.Id == to);
        if (receiver is null)
        {
            if (confirmed)
            {
                sender!.Balance -= amount;
                store.Save();
            }
            return Rules.Fail<Transaction>("Счёт получателя не найден.");
        }

        decimal fee = quote.Value!.Fee;
        if (from != to) sender!.Balance -= amount + (receiver.UserId == userId ? fee : 0m);
        receiver.Balance += amount - (receiver.UserId == userId ? 0m : fee);
        var entry = Rules.Record(state, clock.Now, TransactionType.Transfer, amount, userId,
            from, to, fee, receiver.UserId);
        store.Save();
        return confirmed ? Rules.Ok(entry) : Rules.Fail<Transaction>("Перевод отменён.");
    }
}
