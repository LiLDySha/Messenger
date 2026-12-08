using Microsoft.EntityFrameworkCore; // Подключает асинхронные запросы и ExecuteDeleteAsync для EF Core.
using Messenger.Server.Data; // Подключает сущности и фабрику контекста базы.
using Messenger.Server.Services; // Подключает сервис присутствия.
using Messenger.Shared.Contracts; // Подключает DTO пользователя.
namespace Messenger.Server.Services; // Помещает сервис пользователей в пространство имён сервисов.

public sealed class UserService(IDbContextFactory<AppDbContext> contextFactory, PresenceService presenceService) // Создаёт сервис списка пользователей с поиском и статусами.
{ // Открывает тело сервиса пользователей.
    public async Task<IReadOnlyList<UserDto>> GetAllAsync(string? search = null, CancellationToken cancellationToken = default) // Получает список пользователей и необязательный фильтр по логину.
    { // Открывает метод получения списка пользователей.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для этой операции.
        var onlineUserIds = presenceService.GetOnlineUserIds(); // Получает текущий снимок ID пользователей со статусом онлайн.
        var query = db.Users.AsNoTracking(); // Создаёт запрос без отслеживания сущностей, так как данные только читаются.
        if (!string.IsNullOrWhiteSpace(search)) // Проверяет, передан ли непустой поисковый текст.
        { // Открывает ветку фильтрации пользователей.
            var searchText = search.Trim(); // Убирает пробелы по краям поискового текста.
            query = query.Where(user => user.UserName.Contains(searchText)); // Оставляет логины, содержащие искомую подстроку.
        } // Закрывает ветку фильтрации.
        return await query.OrderBy(user => user.UserName).Select(user => new UserDto(user.Id, user.UserName, onlineUserIds.Contains(user.Id))).ToListAsync(cancellationToken); // Возвращает отсортированные DTO без паролей с актуальным признаком онлайн.
    } // Закрывает метод получения списка.
    public async Task<UserDto> GetByIdAsync(int id, CancellationToken cancellationToken = default) // Получает открытые данные пользователя по идентификатору.
    { // Начинает метод получения пользователя.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для этой операции.
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken); // Ищет пользователя без отслеживания сущности.
        if (user is null) // Проверяет, найден ли пользователь.
        { // Начинает обработку отсутствующего пользователя.
            throw new ApiException(404, "Пользователь не найден."); // Возвращает HTTP 404, если такой записи нет.
        } // Завершает проверку пользователя.
        var isOnline = presenceService.GetOnlineUserIds().Contains(user.Id); // Проверяет, есть ли у пользователя активный heartbeat.
        return new UserDto(user.Id, user.UserName, isOnline); // Возвращает DTO без пароля, соли и хеша.
    } // Завершает метод получения пользователя.
    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default) // Удаляет пользователя и связанные с ним сообщения.
    { // Начинает метод удаления пользователя.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для этой операции.
        var user = await db.Users.SingleOrDefaultAsync(item => item.Id == id, cancellationToken); // Ищет пользователя, которого нужно удалить.
        if (user is null) // Проверяет, найден ли пользователь.
        { // Начинает обработку отсутствующего пользователя.
            throw new ApiException(404, "Пользователь не найден."); // Возвращает HTTP 404, если такой записи нет.
        } // Завершает проверку пользователя.
        await db.Messages.Where(message => message.SenderId == id || message.RecipientId == id).ExecuteDeleteAsync(cancellationToken); // Удаляет сообщения, отправленные пользователем или адресованные ему.
        db.Users.Remove(user); // Помечает учётную запись пользователя на удаление.
        await db.SaveChangesAsync(cancellationToken); // Удаляет пользователя и каскадно связанные сессии из базы.
    } // Завершает метод удаления пользователя.
} // Закрывает сервис пользователей.