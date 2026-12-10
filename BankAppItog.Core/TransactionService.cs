namespace BankSystem.Core;

public sealed class TransactionService(IBankStore store)
{
    public IReadOnlyList<Transaction> GetHistory(int userId) =>
        Rules.Active(store.State, userId)
            ? store.State.Transactions.Where(t => t.OwnerId == userId || t.RecipientId == userId)
                .OrderByDescending(t => t.At).ThenByDescending(t => t.Id, StringComparer.Ordinal).ToArray()
            : [];

    public IReadOnlyList<Transaction> FilterByType(int userId, TransactionType type) =>
        GetHistory(userId).Where(t => t.Type == (type == TransactionType.Withdrawal
            ? TransactionType.Deposit : type)).ToArray();

    public IReadOnlyList<Transaction> FilterByDate(int userId, DateOnly from, DateOnly to) =>
        GetHistory(userId).Where(t => DateOnly.FromDateTime(t.At) >= from &&
            DateOnly.FromDateTime(t.At) < to).ToArray();
}
