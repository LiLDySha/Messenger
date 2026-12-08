using Microsoft.EntityFrameworkCore; // Подключает EF Core, включая EF.Functions.Like.
using Messenger.Server.Data; // Подключает сущности и фабрику контекста базы данных.
using Messenger.Shared.Contracts; // Подключает DTO сообщений для ответов клиенту.
namespace Messenger.Server.Services; // Помещает сервис сообщений в пространство имён сервисов.

public sealed class MessageService(IDbContextFactory<AppDbContext> contextFactory) // Создаёт сервис сообщений с отдельным контекстом на операцию.
{ // Открывает тело сервиса сообщений.
    public async Task<MessageDto> SendAsync(int senderId, int? recipientId, string text, CancellationToken cancellationToken = default) // Объявляет проверку и сохранение общего или личного сообщения.
    { // Открывает тело метода отправки сообщения.
        var normalizedText = text.Trim(); // Убирает пробелы по краям текста перед проверкой.
        if (normalizedText.Length == 0 || normalizedText.Length > 4000) // Проверяет, что сообщение непустое и не превышает ограничение базы.
        { // Открывает ветку некорректного текста.
            throw new ApiException(400, "Текст сообщения должен содержать от 1 до 4000 символов."); // Возвращает клиенту ошибку валидации с кодом 400.
        } // Закрывает ветку проверки текста.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для сохранения сообщения.
        var sender = await db.Users.SingleOrDefaultAsync(user => user.Id == senderId, cancellationToken); // Проверяет, существует ли отправитель.
        if (sender is null) // Проверяет результат поиска отправителя.
        { // Открывает ветку отсутствующего отправителя.
            throw new ApiException(401, "Пользователь сессии не найден."); // Возвращает ошибку авторизации, если пользователь уже удалён.
        } // Закрывает ветку отсутствующего отправителя.
        if (recipientId is not null) // Проверяет, задан ли адресат, то есть является ли сообщение личным.
        { // Открывает ветку проверки личного сообщения.
            var recipientExists = await db.Users.AnyAsync(user => user.Id == recipientId.Value, cancellationToken); // Проверяет существование адресата в базе.
            if (!recipientExists) // Проверяет результат поиска адресата.
            { // Открывает ветку отсутствующего адресата.
                throw new ApiException(404, "Получатель не найден."); // Возвращает клиенту ошибку, если адресата не существует.
            } // Закрывает ветку отсутствующего адресата.
        } // Закрывает проверку личного сообщения.
        var message = new Message { SenderId = senderId, RecipientId = recipientId, Text = normalizedText, SentAt = DateTime.UtcNow }; // Создаёт сущность сообщения с временем отправки в UTC.
        db.Messages.Add(message); // Добавляет сообщение в контекст для сохранения.
        await db.SaveChangesAsync(cancellationToken); // Сохраняет сообщение и получает назначенный базой идентификатор.
        return new MessageDto(message.Id, sender.Id, sender.UserName, message.RecipientId, message.Text, message.SentAt); // Возвращает сохранённое сообщение с именем автора.
    } // Закрывает метод отправки сообщения.
    public async Task<IReadOnlyList<MessageDto>> GetCommonAsync(int take, CancellationToken cancellationToken = default) // Объявляет получение последних сообщений общего чата.
    { // Открывает тело метода получения общего чата.
        var safeTake = Math.Clamp(take, 1, 200); // Ограничивает число результатов диапазоном от 1 до 200.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для чтения истории.
        var latestFirst = await db.Messages.Where(message => message.RecipientId == null).OrderByDescending(message => message.Id).Take(safeTake).Select(message => new MessageDto(message.Id, message.SenderId, message.Sender.UserName, message.RecipientId, message.Text, message.SentAt)).ToListAsync(cancellationToken); // Выбирает последние общие сообщения вместе с именами авторов.
        latestFirst.Reverse(); // Переворачивает результат, чтобы сообщения шли от старых к новым.
        return latestFirst; // Возвращает историю общего чата в хронологическом порядке.
    } // Закрывает метод получения общего чата.
    public async Task<IReadOnlyList<MessageDto>> GetDialogAsync(int userA, int userB, int take, long? beforeId = null, CancellationToken cancellationToken = default) // Объявляет получение личного диалога с необязательной загрузкой более старой страницы.
    { // Открывает тело метода получения диалога.
        var safeTake = Math.Clamp(take, 1, 200); // Ограничивает размер страницы от 1 до 200 сообщений.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для чтения диалога.
        var query = db.Messages.Where(message => message.RecipientId != null && ((message.SenderId == userA && message.RecipientId == userB) || (message.SenderId == userB && message.RecipientId == userA))); // Выбирает сообщения между двумя указанными пользователями в обоих направлениях.
        if (beforeId is not null) // Проверяет, запросил ли клиент страницу сообщений до определённого идентификатора.
        { // Открывает ветку пагинации истории.
            query = query.Where(message => message.Id < beforeId.Value); // Оставляет сообщения, идентификаторы которых меньше границы страницы.
        } // Закрывает ветку пагинации.
        var latestFirst = await query.OrderByDescending(message => message.Id).Take(safeTake).Select(message => new MessageDto(message.Id, message.SenderId, message.Sender.UserName, message.RecipientId, message.Text, message.SentAt)).ToListAsync(cancellationToken); // Загружает страницу последних сообщений диалога вместе с именами авторов.
        latestFirst.Reverse(); // Переворачивает страницу для отображения от старых сообщений к новым.
        return latestFirst; // Возвращает выбранную страницу переписки.
    } // Закрывает метод получения диалога.
    public async Task<IReadOnlyList<MessageDto>> GetHistoryAsync(int currentUserId, int? withUserId, long? beforeId, int take, CancellationToken cancellationToken = default) // Выбирает страницу общего чата или диалога.
    { // Открывает тело метода выбора истории.
        if (withUserId is null) // Проверяет, запрошена ли история общего чата.
        { // Открывает ветку общего чата.
            return await GetCommonBeforeAsync(take, beforeId, cancellationToken); // Возвращает страницу общего чата до указанного ID.
        } // Закрывает ветку общего чата.
        return await GetDialogAsync(currentUserId, withUserId.Value, take, beforeId, cancellationToken); // Возвращает страницу личного диалога.
    } // Закрывает метод выбора истории.
    public async Task<IReadOnlyList<MessageDto>> GetCommonBeforeAsync(int take, long? beforeId, CancellationToken cancellationToken = default) // Возвращает страницу общего чата с необязательной границей по ID.
    { // Открывает тело метода постраничной загрузки общего чата.
        var safeTake = Math.Clamp(take, 1, 200); // Ограничивает число сообщений на странице диапазоном от 1 до 200.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для чтения истории.
        var query = db.Messages.Where(message => message.RecipientId == null); // Выбирает только сообщения общего чата.
        if (beforeId is not null) // Проверяет, запрошена ли более старая страница.
        { // Открывает ветку пагинации.
            query = query.Where(message => message.Id < beforeId.Value); // Оставляет сообщения с ID меньше первой записи текущей страницы.
        } // Закрывает ветку пагинации.
        var latestFirst = await query.OrderByDescending(message => message.Id).Take(safeTake).Select(message => new MessageDto(message.Id, message.SenderId, message.Sender.UserName, message.RecipientId, message.Text, message.SentAt)).ToListAsync(cancellationToken); // Загружает последние подходящие сообщения вместе с именами авторов.
        latestFirst.Reverse(); // Упорядочивает страницу от старых сообщений к новым.
        return latestFirst; // Возвращает страницу общего чата.
    } // Закрывает метод постраничной загрузки общего чата.
    public async Task<IReadOnlyList<MessageDto>> SearchAsync(int currentUserId, int? withUserId, string searchText, int take, CancellationToken cancellationToken = default) // Ищет сообщения в общем чате или выбранном диалоге.
    { // Открывает метод поиска сообщений.
        var normalizedSearch = searchText.Trim(); // Убирает пробелы по краям поискового запроса.
        if (normalizedSearch.Length == 0 || normalizedSearch.Length > 100) // Проверяет, что запрос не пуст и не слишком длинный.
        { // Открывает обработку неверного поискового запроса.
            throw new ApiException(400, "Поиск должен содержать от 1 до 100 символов."); // Возвращает клиенту ошибку валидации.
        } // Закрывает проверку поискового запроса.
        var safeTake = Math.Clamp(take, 1, 200); // Ограничивает размер результата диапазоном от 1 до 200 записей.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для поиска.
        var query = db.Messages.AsNoTracking().Where(message => EF.Functions.Like(message.Text, $"%{normalizedSearch}%")); // Ищет сообщения с подстрокой через SQL-функцию LIKE.
        if (withUserId is null) // Проверяет, ищет ли пользователь в общем чате.
        { // Открывает ветку поиска общего чата.
            query = query.Where(message => message.RecipientId == null); // Ограничивает результаты сообщениями общего чата.
        } // Закрывает ветку общего чата.
        else // Обрабатывает поиск в личном диалоге.
        { // Открывает ветку личного диалога.
            var selectedUserId = withUserId.Value; // Сохраняет ID выбранного собеседника в локальную переменную.
            query = query.Where(message => message.RecipientId != null && ((message.SenderId == currentUserId && message.RecipientId == selectedUserId) || (message.SenderId == selectedUserId && message.RecipientId == currentUserId))); // Оставляет сообщения только между текущим пользователем и собеседником.
        } // Закрывает ветку личного диалога.
        var latestFirst = await query.OrderByDescending(message => message.Id).Take(safeTake).Select(message => new MessageDto(message.Id, message.SenderId, message.Sender.UserName, message.RecipientId, message.Text, message.SentAt)).ToListAsync(cancellationToken); // Загружает последние совпадения вместе с именами авторов.
        latestFirst.Reverse(); // Переворачивает результат для отображения от старых найденных сообщений к новым.
        return latestFirst; // Возвращает найденные сообщения в хронологическом порядке.
    } // Закрывает метод поиска сообщений.
    public async Task<IReadOnlyList<UserActivityDto>> GetTopActiveUsersAsync(CancellationToken cancellationToken = default) // Получает трёх пользователей с наибольшим числом отправленных сообщений.
    { // Начинает метод получения статистики.
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken); // Создаёт отдельный контекст базы для этой операции.
        return await db.Messages.AsNoTracking().GroupBy(message => new { message.SenderId, message.Sender.UserName }).Select(group => new UserActivityDto(group.Key.SenderId, group.Key.UserName, group.Count())).OrderByDescending(user => user.MessageCount).ThenBy(user => user.UserName).Take(3).ToListAsync(cancellationToken); // Группирует сообщения по отправителям и возвращает трёх лидеров.
    } // Завершает метод получения статистики.
} // Закрывает сервис сообщений.