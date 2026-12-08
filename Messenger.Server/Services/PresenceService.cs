using System.Collections.Concurrent; // Подключает потокобезопасный словарь heartbeat-сессий.
using Microsoft.EntityFrameworkCore; // Подключает асинхронные операции EF Core.
using Messenger.Server.Data; // Подключает контекст и сущности базы данных.
using Messenger.Server.Networking; // Подключает реестр TCP-подключений.
using Messenger.Server.Realtime; // Подключает реестр WebSocket-подключений браузеров.
using Messenger.Shared.Contracts; // Подключает общие DTO и пакеты чата.
namespace Messenger.Server.Services; // Помещает сервис присутствия в пространство имён сервисов.

public sealed class PresenceService(IDbContextFactory<AppDbContext> contextFactory, IServiceScopeFactory scopeFactory, ConnectionManager tcpConnections, WebSocketConnectionManager webSocketConnections, ILogger<PresenceService> logger) // Создаёт общий сервис статусов для TCP- и браузерных клиентов.
{ // Открывает тело сервиса присутствия.
    private readonly ConcurrentDictionary<string, PresenceEntry> sessions = new(StringComparer.Ordinal); // Хранит время heartbeat для каждой активной сессии.
    private readonly SemaphoreSlim stateLock = new(1, 1); // Синхронизирует вычисление переходов пользователя между статусами.
    public async Task<bool> MarkAliveAsync(string token, CancellationToken cancellationToken) // Проверяет токен heartbeat и обновляет активность пользователя.
    { // Открывает обработчик heartbeat.
        UserDto? user; // Объявляет переменную для безопасных данных пользователя.
        await using (var scope = scopeFactory.CreateAsyncScope()) // Создаёт отдельную область зависимостей для проверки сессии.
        { // Открывает область проверки токена.
            var authService = scope.ServiceProvider.GetRequiredService<AuthService>(); // Получает сервис авторизации из контейнера зависимостей.
            user = await authService.ValidateTokenUserAsync(token, cancellationToken); // Проверяет токен и загружает его владельца.
        } // Освобождает область проверки токена.
        if (user is null) // Проверяет, существует ли действующая сессия.
        { // Открывает ветку недействительного токена.
            return false; // Отклоняет heartbeat от неизвестной или истёкшей сессии.
        } // Закрывает проверку токена.
        var wasOnline = false; // Хранит состояние пользователя до получения heartbeat.
        await stateLock.WaitAsync(cancellationToken); // Получает блокировку, чтобы последовательно обновить состояние.
        try // Гарантирует освобождение блокировки при любом исходе.
        { // Открывает защищённую секцию обновления.
            wasOnline = sessions.Values.Any(entry => entry.UserId == user.Id); // Проверяет, была ли активна другая сессия пользователя.
            sessions[token] = new PresenceEntry(user.Id, user.UserName, DateTimeOffset.UtcNow); // Записывает текущее время heartbeat этой сессии.
        } // Закрывает защищённую секцию обновления.
        finally // Выполняется даже при ошибке обновления.
        { // Открывает освобождение блокировки.
            stateLock.Release(); // Разрешает другим операциям обновлять присутствие.
        } // Закрывает освобождение блокировки.
        if (!wasOnline) // Проверяет, является ли эта сессия первым подключением пользователя.
        { // Открывает рассылку статуса входа.
            await BroadcastPresenceAsync(user.Id, user.UserName, true, cancellationToken); // Уведомляет подключённых TCP- и WebSocket-клиентов о входе.
            logger.LogInformation("[+] {UserName} в сети", user.UserName); // Записывает вход пользователя в журнал сервера.
        } // Закрывает рассылку статуса входа.
        return true; // Подтверждает, что heartbeat принят.
    } // Закрывает обработчик heartbeat.
    public async Task MarkByeAsync(string token, CancellationToken cancellationToken) // Завершает присутствие сессии после команды выхода.
    { // Открывает обработчик штатного выхода.
        PresenceEntry? removedEntry = null; // Хранит пользователя удалённой сессии для дальнейшей обработки.
        var userStillOnline = false; // Отмечает, остались ли у пользователя другие активные сессии.
        await stateLock.WaitAsync(cancellationToken); // Получает блокировку для согласованного удаления сессии.
        try // Гарантирует освобождение блокировки при любом результате.
        { // Открывает защищённую секцию удаления.
            if (sessions.TryRemove(token, out var entry)) // Удаляет сессию и проверяет, была ли она в словаре.
            { // Начинает обработку удалённой сессии.
                removedEntry = entry; // Сохраняет сведения пользователя для статуса выхода.
                userStillOnline = sessions.Values.Any(item => item.UserId == entry.UserId); // Проверяет наличие других активных устройств пользователя.
            } // Завершает обработку удалённой сессии.
        } // Закрывает защищённую секцию удаления.
        finally // Выполняется при успехе и при ошибке.
        { // Открывает освобождение блокировки.
            stateLock.Release(); // Разрешает другим операциям работать со словарём.
        } // Закрывает освобождение блокировки.
        if (removedEntry is not null && !userStillOnline) // Проверяет, что завершилась последняя активная сессия пользователя.
        { // Начинает обработку выхода пользователя.
            await SaveLastSeenAsync(removedEntry.UserId, cancellationToken); // Сохраняет последнее время активности в базе.
            await BroadcastPresenceAsync(removedEntry.UserId, removedEntry.UserName, false, cancellationToken); // Уведомляет TCP- и WebSocket-клиентов о выходе.
            logger.LogInformation("[-] {UserName} вышел", removedEntry.UserName); // Записывает штатный выход пользователя в журнал.
        } // Завершает обработку выхода пользователя.
    } // Закрывает обработчик штатного выхода.
    public async Task ExpireInactiveAsync(CancellationToken cancellationToken) // Удаляет сессии без heartbeat более шести секунд.
    { // Открывает проверку таймаутов.
        var expiredUsers = new Dictionary<int, string>(); // Собирает пользователей, чьи heartbeat-сессии истекли.
        await stateLock.WaitAsync(cancellationToken); // Получает блокировку для последовательного удаления просроченных сессий.
        try // Гарантирует освобождение блокировки после проверки.
        { // Открывает защищённую проверку таймаутов.
            var now = DateTimeOffset.UtcNow; // Получает текущее время для сравнения heartbeat.
            var expiredTokens = sessions.Where(item => now - item.Value.LastHeartbeat > TimeSpan.FromSeconds(6)).Select(item => item.Key).ToArray(); // Находит сессии без heartbeat дольше шести секунд.
            foreach (var token in expiredTokens) // Перебирает найденные просроченные токены.
            { // Открывает обработку просроченной сессии.
                if (sessions.TryRemove(token, out var entry)) // Удаляет сессию, если она ещё не была удалена другой операцией.
                { // Открывает обработку удалённой сессии.
                    expiredUsers[entry.UserId] = entry.UserName; // Запоминает имя владельца просроченной сессии.
                } // Закрывает обработку удалённой сессии.
            } // Завершает перебор просроченных токенов.
            foreach (var userId in expiredUsers.Keys.ToArray()) // Проверяет пользователей, у которых истекли сессии.
            { // Открывает проверку оставшихся сессий пользователя.
                if (sessions.Values.Any(entry => entry.UserId == userId)) // Проверяет, продолжает ли пользователь быть активным с другого устройства.
                { // Открывает обработку пользователя, у которого осталось подключение.
                    expiredUsers.Remove(userId); // Убирает пользователя из офлайн-событий, если другая сессия жива.
                } // Закрывает проверку оставшихся сессий.
            } // Завершает проверку пользователей.
        } // Закрывает защищённую секцию таймаутов.
        finally // Освобождает блокировку независимо от результата проверки.
        { // Открывает освобождение блокировки.
            stateLock.Release(); // Разрешает следующим heartbeat обновлять состояние.
        } // Закрывает освобождение блокировки.
        foreach (var user in expiredUsers) // Обрабатывает пользователей, которые действительно ушли по таймауту.
        { // Открывает обработку одного отключившегося пользователя.
            await SaveLastSeenAsync(user.Key, cancellationToken); // Сохраняет время последней активности пользователя.
            await BroadcastPresenceAsync(user.Key, user.Value, false, cancellationToken); // Рассылает статус офлайн TCP- и WebSocket-клиентам.
            logger.LogInformation("[-] {UserName} ушёл по таймауту", user.Value); // Записывает истечение heartbeat в журнал.
        } // Завершает обработку отключившихся пользователей.
    } // Закрывает проверку таймаутов.
    public HashSet<int> GetOnlineUserIds() // Возвращает снимок идентификаторов пользователей с активными heartbeat-сессиями.
    { // Открывает метод получения ID онлайн-пользователей.
        return sessions.Values.Select(entry => entry.UserId).ToHashSet(); // Собирает уникальные ID из потокобезопасного словаря.
    } // Закрывает метод получения ID онлайн-пользователей.
    public async Task<IReadOnlyList<UserDto>> GetOnlineUsersAsync(CancellationToken cancellationToken) // Возвращает пользователей с активными heartbeat-сессиями.
    { // Открывает метод получения онлайн-пользователей.
        await stateLock.WaitAsync(cancellationToken); // Синхронизирует чтение со сменой статусов.
        try // Гарантирует освобождение блокировки после чтения.
        { // Открывает чтение списка онлайн-пользователей.
            return sessions.Values.GroupBy(entry => entry.UserId).Select(group => new UserDto(group.Key, group.First().UserName, true)).OrderBy(user => user.UserName).ToArray(); // Возвращает отсортированный список без дубликатов.
        } // Закрывает чтение списка.
        finally // Освобождает блокировку после чтения.
        { // Открывает освобождение блокировки.
            stateLock.Release(); // Разрешает изменять состояние после чтения.
        } // Закрывает освобождение блокировки.
    } // Закрывает метод получения онлайн-пользователей.
    private async Task SaveLastSeenAsync(int userId, CancellationToken cancellationToken) // Записывает время последней активности пользователя в базу.
    { // Открывает метод обновления LastSeenAt.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст для операции обновления.
        var user = await db.Users.SingleOrDefaultAsync(item => item.Id == userId, cancellationToken); // Ищет пользователя по первичному ключу.
        if (user is null) // Проверяет, не удалена ли учётная запись.
        { // Открывает обработку отсутствующего пользователя.
            return; // Завершает обновление, если пользователя уже нет в базе.
        } // Закрывает проверку пользователя.
        user.LastSeenAt = DateTime.UtcNow; // Устанавливает последнее время активности в UTC.
        await db.SaveChangesAsync(cancellationToken); // Сохраняет обновлённое время активности.
    } // Закрывает метод обновления LastSeenAt.
    private async Task BroadcastPresenceAsync(int userId, string userName, bool isOnline, CancellationToken cancellationToken) // Рассылает событие изменения статуса подключённым клиентам.
    { // Открывает метод рассылки статуса.
        var data = System.Text.Json.JsonSerializer.SerializeToElement(new PresenceData(userId, userName, isOnline)); // Создаёт JSON-данные статуса пользователя.
        var packet = new ChatPacket("presence", Data: data); // Формирует общий пакет события присутствия.
        await tcpConnections.BroadcastCommonAsync(packet, cancellationToken); // Рассылает статус TCP-клиентам.
        await webSocketConnections.BroadcastAsync(packet, cancellationToken); // Рассылает статус браузерным WebSocket-клиентам.
    } // Закрывает метод рассылки статуса.
    private sealed record PresenceEntry(int UserId, string UserName, DateTimeOffset LastHeartbeat); // Хранит ID, имя пользователя и время heartbeat сессии.
    private sealed record PresenceData(int UserId, string UserName, bool IsOnline); // Описывает данные события статуса для клиентов.
} // Закрывает сервис присутствия.