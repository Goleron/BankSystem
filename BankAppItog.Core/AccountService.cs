namespace BankSystem.Core;

public sealed class AccountService(IBankStore store)
{
    public IReadOnlyList<BankAccount> List(int userId) =>
        Rules.Active(store.State, userId)
            ? store.State.Accounts.Where(a => a.UserId == userId).ToArray()
            : [];

    public decimal? GetBalance(int userId, int accountId) =>
        Rules.OwnedAccount(store.State, userId, accountId)?.Balance;

    public Outcome<BankAccount> CreateAccount(int userId, string name)
    {
        if (!Rules.Active(store.State, userId)) return Rules.Fail<BankAccount>("Клиент недоступен.");
        if (name.Trim().Length is < 2 or > 30) return Rules.Fail<BankAccount>("Длина названия 2–30 символов.");
        if (List(userId).Count >= 4) return Rules.Fail<BankAccount>("Достигнут лимит счетов.");
        var account = new BankAccount { Id = store.State.NextAccountId++, UserId = userId, Name = name.Trim() };
        store.State.Accounts.Add(account);
        store.Save();
        return Rules.Ok(account);
    }

    public Outcome<int> CloseAccount(int userId, int accountId)
    {
        var account = Rules.OwnedAccount(store.State, userId, accountId);
        if (account is null) return Rules.Fail<int>("Счёт недоступен.");
        if (account.Balance < 0 || store.State.Savings.Any(x => x.AccountId == accountId))
            return Rules.Fail<int>("Счёт нельзя закрыть.");
        store.State.Accounts.Remove(account);
        store.Save();
        return Rules.Ok(accountId, "Счёт закрыт.");
    }
}
