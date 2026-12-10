namespace BankSystem.Core;

public sealed class SavingsService(IBankStore store, IBankClock clock)
{
    public static decimal? AnnualRate(int months) => months switch
    {
        3 => 5m, 6 => 7m, 12 => 10m, 24 => 12m, _ => null
    };

    public static decimal? CalculateInterest(decimal amount, int months) =>
        AnnualRate(months) is decimal rate ? Rules.Round(amount * rate / 100m) : null;

    public IReadOnlyList<SavingsDeposit> List(int userId) =>
        Rules.Active(store.State, userId)
            ? store.State.Savings.Where(d => d.UserId == userId).ToArray() : [];

    public Outcome<SavingsDeposit> OpenDeposit(int userId, int accountId, decimal amount, int months)
    {
        var state = store.State;
        var account = Rules.OwnedAccount(state, userId, accountId);
        var today = DateOnly.FromDateTime(clock.Now);
        if (account is null || amount is < 5000m or > 1000000m ||
            !Rules.IsCurrency(amount) || AnnualRate(months) is null || List(userId).Count >= 3)
            return Rules.Fail<SavingsDeposit>("Проверьте счёт, сумму, срок и число активных вкладов.");

        var deposit = new SavingsDeposit(state.NextDepositId++, userId, accountId, amount,
            months, today, today.AddMonths(months));
        account.Balance -= amount;
        state.Savings.Add(deposit);
        Rules.Record(state, clock.Now, TransactionType.SavingsOpen, amount, userId, from: accountId);
        store.Save();
        return Rules.Ok(deposit, $"Вклад №{deposit.Id} открыт.");
    }

    public Outcome<decimal> CloseDeposit(int userId, int depositId)
    {
        var state = store.State;
        var deposit = List(userId).FirstOrDefault(d => d.Id == depositId);
        if (deposit is null) return Rules.Fail<decimal>("Вклад недоступен.");
        var account = state.Accounts.Single(a => a.Id == deposit.AccountId);
        decimal returned = deposit.Amount + CalculateInterest(deposit.Amount, deposit.Months)!.Value;
        account.Balance += returned;
        state.Savings.Remove(deposit);
        Rules.Record(state, clock.Now, TransactionType.SavingsClose, returned, userId, to: account.Id);
        store.Save();
        return Rules.Ok(returned, "Вклад закрыт.");
    }
}

public sealed class CreditCalculator
{
    public bool ValidateParameters(decimal amount, int months) =>
        amount is >= 10000m and <= 3000000m && Rules.IsCurrency(amount) &&
        (months == 0 || months is >= 6 and < 60);

    public decimal CalculateOverpayment(decimal amount, int months) =>
        Rules.Round(amount * 0.15m * months / 12m);

    public Outcome<CreditQuote> CalculatePayment(decimal amount, int months)
    {
        if (!ValidateParameters(amount, months)) return Rules.Fail<CreditQuote>("Недопустимая сумма или срок.");
        decimal overpayment = CalculateOverpayment(amount, months);
        decimal total = amount + overpayment;
        return Rules.Ok(new CreditQuote(total, overpayment, Rules.Round(total / months)));
    }
}
