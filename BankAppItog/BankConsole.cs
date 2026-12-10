using System.Globalization;
using System.Text;
using BankSystem.Core;
using BankSystem.Data;

internal sealed class BankConsole(BankService bank, TrainingClock clock, string exportDirectory)
{
    private User? _user;
    private int UserId => _user!.Id;

    public void Run()
    {
        try
        {
            while (true)
            {
                Console.WriteLine(_user is null
                    ? "\nBANK SYSTEM v1.0.0\n1 Вход | 2 Регистрация | 0 Выход"
                    : $"\nЛичный кабинет: {_user.Name} | ID {UserId} | Активен | " +
                      $"Баланс: {Money(bank.Accounts.List(UserId).Sum(a => a.Balance))} RUB\n" +
                      "1 Счета | 2 Пополнить | 3 Снять | 4 Перевести | 5 История\n" +
                      "6 Вклады | 7 Кредитный калькулятор | 8 Настройки | 9 Выйти из аккаунта | 0 Выход");
                string action = Ask("Действие");
                if (action == "0") return;
                if (_user is null) HandleAuth(action);
                else HandleMain(action);
            }
        }
        catch (EndOfStreamException) { }
    }

    private void HandleAuth(string action)
    {
        switch (action)
        {
            case "1":
                var login = bank.Auth.Login(Ask("Телефон"), AskPin("PIN"));
                Show(login);
                _user = login.Value;
                break;
            case "2":
                string name = Ask("Имя");
                string phone = Ask("Телефон");
                string pin = AskPin("PIN");
                if (TryInt("Возраст", out int age)) Show(bank.Auth.Register(name, phone, pin, age));
                break;
            default:
                Unknown();
                break;
        }
    }

    private void HandleMain(string action)
    {
        switch (action)
        {
            case "1": Accounts(); break;
            case "2": ChangeBalance(false); break;
            case "3": ChangeBalance(true); break;
            case "4": Transfer(); break;
            case "5": History(); break;
            case "6": Savings(); break;
            case "7": Credit(); break;
            case "8": Settings(); break;
            case "9":
                bank.Auth.Logout();
                _user = null;
                Console.WriteLine("Сеанс завершён.");
                break;
            default: Unknown(); break;
        }
    }

    private void Accounts()
    {
        foreach (var account in bank.Accounts.List(UserId))
            Console.WriteLine($"{account.Id} | {account.Name} | {Money(account.Balance)} RUB");
        Console.WriteLine("1 Открыть | 2 Закрыть | 3 Информация | 0 Назад");
        switch (int.Parse(Ask("Действие"), CultureInfo.InvariantCulture))
        {
            case 1:
                var opened = bank.Accounts.CreateAccount(UserId, Ask("Название"));
                Show(opened);
                if (opened.Success) Console.WriteLine($"Счёт {opened.Value!.Id}");
                break;
            case 2:
                if (TryInt("Номер счёта", out int close)) Show(bank.Accounts.CloseAccount(UserId, close));
                break;
            case 3:
                if (TryInt("Номер счёта", out int id))
                    Console.WriteLine(bank.Accounts.GetBalance(UserId, id) is decimal balance
                        ? $"Остаток: {Money(balance)} RUB" : "Счёт недоступен.");
                break;
            case 0: break;
            default: Unknown(); break;
        }
    }

    private void ChangeBalance(bool withdrawal)
    {
        if (!TryInt("Номер счёта", out int id) || !TryMoney("Сумма", out decimal amount)) return;
        if (withdrawal)
        {
            Console.WriteLine($"Комиссия: {Money(WithdrawalService.CalculateCommission(amount))} RUB");
            if (!Confirm("Подтвердить снятие")) return;
        }
        var result = withdrawal ? bank.Withdrawals.Withdraw(UserId, id, amount)
            : bank.Deposits.Deposit(UserId, id, amount);
        ShowTransaction(result);
    }

    private void Transfer()
    {
        if (!TryInt("Счёт отправителя", out int from) || !TryInt("Счёт получателя", out int to) ||
            !TryMoney("Сумма", out decimal amount)) return;

        var quote = bank.Transfers.ValidateTransfer(UserId, from, to, amount);
        if (!quote.Success) { Show(quote); return; }
        var details = quote.Value!;
        Console.WriteLine($"Получатель: {details.Recipient}\nСумма: {Money(details.Amount)} RUB\n" +
            $"Комиссия: {Money(details.Fee)} RUB\nВсего к списанию: {Money(details.Total)} RUB");
        ShowTransaction(bank.Transfers.Transfer(UserId, from, to, amount, Confirm("Подтвердить перевод")));
    }

    private void History()
    {
        Console.WriteLine("1 Все | 2 Пополнения | 3 Снятия | 4 Переводы | 5 По дате | 6 Экспорт CSV | 0 Назад");
        switch (Ask("Фильтр"))
        {
            case "1": PrintHistory(bank.Transactions.GetHistory(UserId)); break;
            case "2": PrintHistory(bank.Transactions.FilterByType(UserId, TransactionType.Deposit)); break;
            case "3": PrintHistory(bank.Transactions.FilterByType(UserId, TransactionType.Withdrawal)); break;
            case "4": PrintHistory(bank.Transactions.FilterByType(UserId, TransactionType.Transfer)); break;
            case "5":
                if (TryDate("С даты YYYY-MM-DD", out var from) && TryDate("По дату YYYY-MM-DD", out var to))
                {
                    if (to < from) Console.WriteLine("Дата окончания должна быть не раньше даты начала.");
                    else PrintHistory(bank.Transactions.FilterByDate(UserId, from, to));
                }
                break;
            case "6":
                try
                {
                    Directory.CreateDirectory(exportDirectory);
                    string path = Path.Combine(exportDirectory, $"history-{UserId}.csv");
                    CsvHistory.Write(path, bank.Transactions.GetHistory(UserId));
                    Console.WriteLine($"Экспорт: {path}");
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Console.WriteLine($"Экспорт не выполнен: {error.Message}");
                }
                break;
            case "0": break;
            default: Unknown(); break;
        }
    }

    private void Savings()
    {
        foreach (var entry in bank.Savings.List(UserId))
            Console.WriteLine($"Вклад №{entry.Id} | счёт {entry.AccountId} | {Money(entry.Amount)} RUB | до {entry.MaturesOn:yyyy-MM-dd}");
        Console.WriteLine("1 Открыть | 2 Закрыть | 0 Назад");
        switch (Ask("Действие"))
        {
            case "1":
                Console.WriteLine("Срок и годовая ставка: 3 мес. — 5%; 6 — 7%; 12 — 10%; 24 — 12%.");
                if (TryInt("Счёт", out int account) && TryMoney("Сумма", out decimal amount) &&
                    TryInt("Срок в месяцах", out int months))
                    Show(bank.Savings.OpenDeposit(UserId, account, amount, months));
                break;
            case "2":
                if (TryInt("Номер вклада", out int id))
                {
                    var result = bank.Savings.CloseDeposit(UserId, id);
                    Show(result);
                    if (result.Success) Console.WriteLine($"Возвращено: {Money(result.Value)} RUB");
                }
                break;
            case "0": break;
            default: Unknown(); break;
        }
    }

    private void Credit()
    {
        if (!TryMoney("Сумма кредита", out decimal amount) || !TryInt("Срок в месяцах", out int months)) return;
        var result = bank.Credit.CalculatePayment(amount, months);
        Show(result);
        if (result.Value is { } quote)
            Console.WriteLine($"Итого: {Money(quote.Total)} RUB | переплата: {Money(quote.Overpayment)} RUB " +
                $"| в месяц: {Money(quote.MonthlyPayment)} RUB");
    }

    private void Settings()
    {
        Console.WriteLine($"1 Профиль | 2 Сменить PIN | 3 Учебная дата ({clock.Now:yyyy-MM-dd}) | 0 Назад");
        switch (Ask("Действие"))
        {
            case "1":
                Console.WriteLine($"{_user!.Name} | ID {UserId} | {_user.Phone} | возраст {_user.Age}");
                break;
            case "2": Show(bank.Auth.ChangePin(AskPin("Текущий PIN"), AskPin("Новый PIN"))); break;
            case "3":
                if (TryDate("Учебная дата YYYY-MM-DD", out var date))
                {
                    clock.Set(date.ToDateTime(new TimeOnly(10, 0)));
                    Console.WriteLine($"Учебная дата: {date:yyyy-MM-dd}");
                }
                break;
            case "0": break;
            default: Unknown(); break;
        }
    }

    private static void PrintHistory(IReadOnlyList<Transaction> history)
    {
        if (history.Count == 0) Console.WriteLine("История пуста.");
        foreach (var t in history)
            Console.WriteLine($"{t.Id} | {t.At:yyyy-MM-dd HH:mm} | {t.Type} | {Money(t.Amount)} RUB | " +
                $"комиссия {Money(t.Fee)} | {t.FromAccount?.ToString() ?? "—"} → {t.ToAccount?.ToString() ?? "—"} | {t.Status}");
    }

    private static void ShowTransaction(Outcome<Transaction> result)
    {
        Show(result);
        if (result.Value is { } t) Console.WriteLine($"Номер операции: {t.Id} | Комиссия: {Money(t.Fee)} RUB");
    }

    private static void Show<T>(Outcome<T> result) =>
        Console.WriteLine(result.Success ? result.Message : $"Ошибка: {result.Message}");

    private static void Unknown() => Console.WriteLine("Ошибка: неизвестная команда.");
    private static string Money(decimal amount) => amount.ToString("F2", CultureInfo.InvariantCulture);

    private static string Ask(string prompt)
    {
        Console.Write($"{prompt}: ");
        return Console.ReadLine()?.Trim() ?? throw new EndOfStreamException();
    }

    private static string AskPin(string prompt)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected) return Ask(prompt);
        Console.Write($"{prompt}: ");
        var pin = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); return pin.ToString(); }
            if (key.Key == ConsoleKey.Backspace && pin.Length > 0) { pin.Length--; Console.Write("\b \b"); }
            if (!char.IsControl(key.KeyChar)) { pin.Append(key.KeyChar); Console.Write('*'); }
        }
    }

    private static bool Confirm(string prompt)
    {
        while (true)
        {
            string value = Ask($"{prompt}? (Y/N)").ToUpperInvariant();
            if (value is "Y" or "N") return value == "Y";
            Console.WriteLine("Введите Y или N.");
        }
    }

    private static bool TryInt(string prompt, out int value)
    {
        if (int.TryParse(Ask(prompt), NumberStyles.None, CultureInfo.InvariantCulture, out value)) return true;
        Console.WriteLine("Введите целое неотрицательное число.");
        return false;
    }

    private static bool TryMoney(string prompt, out decimal amount)
    {
        if (decimal.TryParse(Ask(prompt).Replace(',', '.'), NumberStyles.AllowLeadingSign |
            NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount)) return true;
        Console.WriteLine("Введите денежную сумму.");
        return false;
    }

    private static bool TryDate(string prompt, out DateOnly date)
    {
        if (DateOnly.TryParseExact(Ask(prompt), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
            out date) && date.Year is >= 2000 and <= 2099) return true;
        Console.WriteLine("Введите дату в формате YYYY-MM-DD, год от 2000 до 2099.");
        return false;
    }
}
