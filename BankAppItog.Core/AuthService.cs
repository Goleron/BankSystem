using System.Security.Cryptography;

namespace BankSystem.Core;

public sealed class AuthService(IBankStore store)
{
    public int? CurrentUserId { get; private set; }

    public Outcome<int> Register(string name, string phone, string pin, int age)
    {
        name = name.Trim();
        if (name.Length is < 2 or > 50) return Rules.Fail<int>("Имя должно содержать 2–50 символов.");
        if (!Digits(phone, 10)) return Rules.Fail<int>("Телефон должен содержать 10 цифр.");
        if (!Digits(pin, 4) && !Digits(pin, 5)) return Rules.Fail<int>("PIN должен содержать 4 цифры.");
        if (age is < 17 or > 120) return Rules.Fail<int>("Недопустимый возраст.");

        var state = store.State;
        int id = state.NextUserId++;
        state.Users.Add(new() { Id = id, Name = name, Phone = phone, Age = age, PinHash = HashPin(pin) });
        state.Accounts.Add(new() { Id = state.NextAccountId++, UserId = id, Name = "Основной" });
        store.Save();
        return Rules.Ok(id, "Аккаунт создан.");
    }

    public Outcome<User> Login(string phone, string pin)
    {
        CurrentUserId = null;
        var user = store.State.Users.Find(u => u.Phone == phone);
        if (user is null) return Rules.Fail<User>("Неверный телефон или PIN.");
        if (user.Blocked) return Rules.Fail<User>("Аккаунт заблокирован.");
        if (!MatchesPin(pin, user.PinHash))
        {
            user.FailedLogins++;
            if (user.FailedLogins >= 4) user.Blocked = true;
            store.Save();
            return Rules.Fail<User>(user.Blocked ? "Аккаунт заблокирован." : "Неверный телефон или PIN.");
        }

        user.FailedLogins = 0;
        CurrentUserId = user.Id;
        store.Save();
        return Rules.Ok(user, "Авторизация выполнена успешно.");
    }

    public Outcome<int> ChangePin(string previousPin, string newPin)
    {
        var user = store.State.Users.Find(u => u.Id == CurrentUserId && !u.Blocked);
        if (user is null || !MatchesPin(previousPin, user.PinHash))
            return Rules.Fail<int>("Неверный текущий PIN.");
        if (!Digits(newPin, 4) || newPin.StartsWith('0'))
            return Rules.Fail<int>("Новый PIN должен содержать 4 цифры.");
        user.PinHash = HashPin(newPin);
        store.Save();
        return Rules.Ok(user.Id, "PIN изменён.");
    }

    public void Logout() => CurrentUserId = null;

    private static bool Digits(string text, int length) =>
        text.Length == length && text.All(char.IsAsciiDigit);

    internal static string HashPin(string pin)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return Convert.ToHexString(salt) + Convert.ToHexString(hash);
    }

    private static bool MatchesPin(string pin, string stored)
    {
        byte[] value = Convert.FromHexString(stored);
        byte[] actual = Rfc2898DeriveBytes.Pbkdf2(pin, value.AsSpan(0, 16),
            100_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(value.AsSpan(16), actual);
    }
}
