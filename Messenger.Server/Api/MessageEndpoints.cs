using Messenger.Server.Services; // Подключает сервисы проверки токена и истории сообщений.
namespace Messenger.Server.Api; // Помещает маршруты сообщений в пространство имён HTTP API.

public static class MessageEndpoints // Объявляет регистрацию маршрута истории сообщений.
{ // Открывает тело класса маршрутов сообщений.
    public static IEndpointRouteBuilder MapMessageEndpoints(this IEndpointRouteBuilder endpoints) // Добавляет защищённый маршрут истории чата.
    { // Открывает тело регистрации маршрута.
        endpoints.MapGet("/api/messages", GetHistoryAsync); // Добавляет GET-маршрут для общего чата или личного диалога.
        return endpoints; // Возвращает построитель маршрутов для продолжения настройки приложения.
    } // Закрывает метод регистрации маршрута.
    private static async Task<IResult> GetHistoryAsync(HttpContext context, AuthService authService, MessageService messageService) // Проверяет токен и загружает запрошенную историю.
    { // Открывает обработчик истории сообщений.
        var currentUserId = await EndpointHelpers.RequireUserIdAsync(context, authService); // Проверяет Bearer-токен и определяет текущего пользователя.
        int? withUserId = null; // По умолчанию выбирает историю общего чата.
        if (context.Request.Query.TryGetValue("with", out var withValue)) // Проверяет, передан ли идентификатор собеседника в query-параметре.
        { // Открывает разбор идентификатора собеседника.
            if (!int.TryParse(withValue.ToString(), out var parsedUserId) || parsedUserId <= 0) // Проверяет, что идентификатор собеседника является положительным целым числом.
            { // Открывает ветку некорректного идентификатора собеседника.
                throw new ApiException(400, "Параметр with должен быть положительным целым числом."); // Возвращает HTTP 400 для некорректного параметра.
            } // Закрывает проверку идентификатора собеседника.
            withUserId = parsedUserId; // Сохраняет корректный идентификатор собеседника.
        } // Закрывает разбор идентификатора собеседника.
        long? beforeId = null; // По умолчанию не ограничивает историю предыдущей страницей.
        if (context.Request.Query.TryGetValue("before", out var beforeValue)) // Проверяет, задана ли граница постраничной загрузки.
        { // Открывает разбор границы истории.
            if (!long.TryParse(beforeValue.ToString(), out var parsedBeforeId) || parsedBeforeId <= 0) // Проверяет, что граница является положительным целым числом.
            { // Открывает ветку некорректной границы.
                throw new ApiException(400, "Параметр before должен быть положительным целым числом."); // Возвращает HTTP 400 для некорректной границы.
            } // Закрывает проверку границы.
            beforeId = parsedBeforeId; // Сохраняет корректную границу для загрузки более старых сообщений.
        } // Закрывает разбор границы истории.
        var take = 50; // Задаёт размер страницы по умолчанию, если клиент не указал take.
        if (context.Request.Query.TryGetValue("take", out var takeValue)) // Проверяет, задан ли размер страницы в query-параметре.
        { // Открывает разбор размера страницы.
            if (!int.TryParse(takeValue.ToString(), out take) || take <= 0) // Проверяет, что размер страницы является положительным целым числом.
            { // Открывает ветку некорректного размера страницы.
                throw new ApiException(400, "Параметр take должен быть положительным целым числом."); // Возвращает HTTP 400 для некорректного размера страницы.
            } // Закрывает проверку размера страницы.
        } // Закрывает разбор размера страницы.
        if (context.Request.Query.TryGetValue("search", out var searchValue)) // Проверяет, передан ли поисковый текст в query-параметре.
        { // Открывает ветку поиска сообщений.
            var searchText = searchValue.ToString(); // Преобразует значение query-параметра в строку.
            if (string.IsNullOrWhiteSpace(searchText)) // Проверяет, что поисковый параметр не пуст.
            { // Открывает обработку пустого поискового параметра.
                throw new ApiException(400, "Параметр search не должен быть пустым."); // Возвращает HTTP 400 для пустого поиска.
            } // Закрывает проверку пустого параметра.
            var matches = await messageService.SearchAsync(currentUserId, withUserId, searchText, take, context.RequestAborted); // Ищет сообщения только в разрешённом для пользователя разговоре.
            return Results.Ok(matches); // Возвращает найденные сообщения с HTTP-кодом 200.
        } // Закрывает ветку поиска.
        var history = await messageService.GetHistoryAsync(currentUserId, withUserId, beforeId, take, context.RequestAborted); // Получает общий чат либо личный диалог с указанными параметрами.
        return Results.Ok(history); // Возвращает страницу истории с HTTP-кодом 200.
    } // Закрывает обработчик истории сообщений.
} // Закрывает класс маршрутов сообщений.