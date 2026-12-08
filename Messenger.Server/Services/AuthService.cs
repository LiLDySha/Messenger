using System.Security.Cryptography; // Подключает генерацию соли и токенов, а также вычисление и сравнение хешей.
using System.Text; // Подключает кодирование пароля в байты UTF-8.
using Microsoft.EntityFrameworkCore; // Подключает асинхронные запросы и сохранение данных через EF Core.
using Messenger.Server.Data; // Подключает сущности базы и AppDbContext.
using Messenger.Shared.Contracts; // Подключает DTO пользователя и ответа входа.
namespace Messenger.Server.Services; // Помещает сервис аутентификации в пространство имён сервисов.

public sealed class AuthService(IDbContextFactory<AppDbContext> contextFactory) // Объявляет сервис, получающий фабрику контекста базы данных.
{ // Начинает тело класса AuthService.
    private const int Iterations = 210_000; // Задаёт число итераций PBKDF2 для вычисления хеша пароля.
    public async Task<UserDto> RegisterAsync(string userName, string password, CancellationToken cancellationToken = default) // Регистрирует пользователя и возвращает его публичные данные.
    { // Начинает метод регистрации.
        var normalizedName = userName?.Trim() ?? string.Empty; // Убирает пробелы по краям логина и заменяет null пустой строкой.
        if (normalizedName.Length == 0 || normalizedName.Length > 32 || string.IsNullOrWhiteSpace(password)) // Проверяет длину логина и наличие пароля.
        { // Начинает обработку некорректных регистрационных данных.
            throw new ApiException(400, "Логин должен содержать от 1 до 32 символов, а пароль — быть непустым."); // Возвращает клиенту ошибку валидации с кодом 400.
        } // Завершает проверку регистрационных данных.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для этой операции.
        var nameIsTaken = await db.Users.AnyAsync(user => user.UserName == normalizedName, cancellationToken); // Проверяет, занят ли выбранный логин.
        if (nameIsTaken) // Проверяет результат поиска совпадающего логина.
        { // Начинает обработку занятого логина.
            throw new ApiException(409, "Это имя пользователя уже занято."); // Возвращает HTTP 409 при повторном логине.
        } // Завершает обработку занятого логина.
        var salt = RandomNumberGenerator.GetBytes(16); // Генерирует случайную соль для пароля.
        var hash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, 32); // Вычисляет PBKDF2-SHA256-хеш пароля.
        var user = new User { UserName = normalizedName, PasswordSalt = Convert.ToBase64String(salt), PasswordHash = Convert.ToBase64String(hash), CreatedAt = DateTime.UtcNow }; // Создаёт пользователя, сохраняя соль и хеш вместо пароля.
        db.Users.Add(user); // Добавляет новую учётную запись в контекст EF Core.
        try // Начинает сохранение с обработкой возможной гонки регистраций.
        { // Начинает блок сохранения пользователя.
            await db.SaveChangesAsync(cancellationToken); // Сохраняет пользователя и получает созданный базой идентификатор.
        } // Завершает блок сохранения пользователя.
        catch (DbUpdateException) // Перехватывает конфликт уникального индекса при одновременной регистрации одинакового логина.
        { // Начинает обработку конфликта сохранения.
            throw new ApiException(409, "Это имя пользователя уже занято."); // Возвращает понятную ошибку вместо необработанной ошибки базы.
        } // Завершает обработку конфликта сохранения.
        return new UserDto(user.Id, user.UserName, false); // Возвращает идентификатор и имя пользователя без пароля и хеша.
    } // Завершает метод регистрации.
    public async Task<LoginResponse> LoginAsync(string userName, string password, CancellationToken cancellationToken = default) // Проверяет пароль и создаёт сессию пользователя.
    { // Начинает метод входа.
        var normalizedName = userName?.Trim() ?? string.Empty; // Убирает пробелы по краям логина перед поиском.
        if (string.IsNullOrWhiteSpace(password)) // Проверяет, что пароль не пустой.
        { // Начинает обработку пустого пароля.
            throw new ApiException(401, "Неверный логин или пароль."); // Возвращает общую ошибку авторизации.
        } // Завершает проверку пароля.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для входа.
        var user = await db.Users.SingleOrDefaultAsync(item => item.UserName == normalizedName, cancellationToken); // Ищет пользователя по логину.
        if (user is null || !VerifyPassword(password, user.PasswordSalt, user.PasswordHash)) // Проверяет наличие пользователя и правильность пароля.
        { // Начинает обработку неверных учётных данных.
            throw new ApiException(401, "Неверный логин или пароль."); // Возвращает одинаковый ответ для неизвестного логина и неверного пароля.
        } // Завершает проверку учётных данных.
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)); // Генерирует случайный токен сессии из 32 криптографических байт.
        var now = DateTime.UtcNow; // Получает текущее время UTC для записи сессии.
        db.Sessions.Add(new Session { Token = token, UserId = user.Id, CreatedAt = now, ExpiresAt = now.AddDays(30) }); // Создаёт сессию со сроком действия 30 дней.
        user.LastSeenAt = now; // Обновляет время последней активности пользователя.
        await db.SaveChangesAsync(cancellationToken); // Сохраняет сессию и обновлённое время активности.
        return new LoginResponse(token, new UserDto(user.Id, user.UserName, false)); // Возвращает токен и публичные данные пользователя.
    } // Завершает метод входа.
    public async Task<int?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default) // Проверяет токен и возвращает идентификатор пользователя.
    { // Начинает метод проверки токена.
        if (string.IsNullOrWhiteSpace(token)) // Проверяет, что передан непустой токен.
        { // Начинает обработку пустого токена.
            return null; // Возвращает null, если токен не передан.
        } // Завершает обработку пустого токена.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для проверки сессии.
        var now = DateTime.UtcNow; // Получает текущее время UTC для проверки срока сессии.
        var session = await db.Sessions.SingleOrDefaultAsync(item => item.Token == token && item.ExpiresAt > now, cancellationToken); // Ищет действующую сессию с таким токеном.
        return session?.UserId; // Возвращает ID владельца действующей сессии либо null.
    } // Завершает метод проверки токена.
    public async Task<UserDto?> ValidateTokenUserAsync(string token, CancellationToken cancellationToken = default) // Проверяет токен и возвращает публичные данные его владельца.
    { // Начинает метод проверки токена с загрузкой пользователя.
        if (string.IsNullOrWhiteSpace(token)) // Проверяет, что передан непустой токен.
        { // Начинает обработку пустого токена.
            return null; // Возвращает null, если токен не передан.
        } // Завершает обработку пустого токена.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для проверки токена.
        var now = DateTime.UtcNow; // Получает текущее время UTC для проверки срока сессии.
        var session = await db.Sessions.Include(item => item.User).SingleOrDefaultAsync(item => item.Token == token && item.ExpiresAt > now, cancellationToken); // Ищет действующую сессию и загружает её пользователя.
        return session is null ? null : new UserDto(session.User.Id, session.User.UserName, false); // Возвращает DTO владельца сессии либо null.
    } // Завершает метод проверки токена с данными пользователя.
    public async Task LogoutAsync(string token, CancellationToken cancellationToken = default) // Удаляет сессию, чтобы завершить вход пользователя.
    { // Начинает метод выхода.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для завершения сессии.
        var session = await db.Sessions.SingleOrDefaultAsync(item => item.Token == token, cancellationToken); // Ищет сессию по токену.
        if (session is not null) // Проверяет, найдена ли такая сессия.
        { // Начинает удаление найденной сессии.
            db.Sessions.Remove(session); // Помечает сессию для удаления из базы.
            await db.SaveChangesAsync(cancellationToken); // Сохраняет удаление сессии.
        } // Завершает удаление сессии.
    } // Завершает метод выхода.
    private static bool VerifyPassword(string password, string saltText, string hashText) // Сравнивает введённый пароль с сохранённым PBKDF2-хешем.
    { // Начинает метод проверки пароля.
        try // Защищает проверку от повреждённых значений соли или хеша.
        { // Начинает декодирование и вычисление хеша.
            var salt = Convert.FromBase64String(saltText); // Декодирует соль, сохранённую в формате Base64.
            var expectedHash = Convert.FromBase64String(hashText); // Декодирует ожидаемый хеш, сохранённый в формате Base64.
            var actualHash = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, expectedHash.Length); // Вычисляет хеш введённого пароля с той же солью и параметрами.
            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash); // Сравнивает хеши за постоянное время.
        } // Завершает вычисление и сравнение хеша.
        catch (FormatException) // Перехватывает некорректные Base64-значения из базы.
        { // Начинает обработку повреждённых данных пароля.
            return false; // Считает пароль неверным, если соль или хеш повреждены.
        } // Завершает обработку повреждённых данных.
    } // Завершает метод проверки пароля.
} // Завершает класс AuthService.