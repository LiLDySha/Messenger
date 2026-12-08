using Messenger.Server.Services; // Подключает сервис присутствия.
namespace Messenger.Server.Api; // Помещает маршруты присутствия в пространство имён HTTP API.

public static class PresenceEndpoints // Объявляет маршруты heartbeat для браузерного клиента.
{ // Открывает тело класса маршрутов присутствия.
    public static IEndpointRouteBuilder MapPresenceEndpoints(this IEndpointRouteBuilder endpoints) // Добавляет авторизованные маршруты heartbeat и выхода.
    { // Открывает метод регистрации маршрутов.
        endpoints.MapPost("/api/presence/alive", AliveAsync); // Добавляет POST-маршрут для продления присутствия пользователя.
        endpoints.MapPost("/api/presence/bye", ByeAsync); // Добавляет POST-маршрут для немедленного выхода из статуса онлайн.
        return endpoints; // Возвращает построитель маршрутов.
    } // Закрывает метод регистрации маршрутов.
    private static async Task<IResult> AliveAsync(HttpContext context, AuthService authService, PresenceService presenceService) // Проверяет токен и обрабатывает heartbeat клиента.
    { // Открывает обработчик heartbeat.
        var token = EndpointHelpers.GetBearerToken(context); // Извлекает токен из заголовка Authorization.
        var userId = await authService.ValidateTokenAsync(token, context.RequestAborted); // Проверяет токен и подтверждает действительность сессии.
        if (userId is null) // Проверяет, действует ли сессия пользователя.
        { // Открывает обработку недействительной сессии.
            throw new ApiException(401, "Токен недействителен или срок его действия истёк."); // Возвращает HTTP 401 для недействительного токена.
        } // Закрывает проверку сессии.
        var accepted = await presenceService.MarkAliveAsync(token, context.RequestAborted); // Обновляет время присутствия пользователя.
        if (!accepted) // Проверяет, принял ли сервис heartbeat.
        { // Открывает обработку отказа heartbeat.
            throw new ApiException(401, "Heartbeat отклонён: токен недействителен."); // Возвращает HTTP 401, если сессия больше не действительна.
        } // Закрывает обработку отказа heartbeat.
        return Results.NoContent(); // Возвращает HTTP 204 без тела успешного ответа.
    } // Закрывает обработчик heartbeat.
    private static async Task<IResult> ByeAsync(HttpContext context, AuthService authService, PresenceService presenceService) // Завершает heartbeat-сессию при штатном выходе.
    { // Открывает обработчик выхода из присутствия.
        var token = EndpointHelpers.GetBearerToken(context); // Извлекает токен сессии из заголовка запроса.
        var userId = await authService.ValidateTokenAsync(token, context.RequestAborted); // Проверяет токен до обработки команды выхода.
        if (userId is null) // Проверяет, действует ли сессия.
        { // Открывает обработку истёкшей или неизвестной сессии.
            return Results.NoContent(); // Считает повторный выход безопасным и не раскрывает сведения о сессии.
        } // Закрывает проверку сессии.
        await presenceService.MarkByeAsync(token, context.RequestAborted); // Удаляет сессию из онлайн-состояния и рассылает изменение статуса.
        return Results.NoContent(); // Возвращает HTTP 204 после обработки выхода.
    } // Закрывает обработчик выхода из присутствия.
} // Закрывает класс маршрутов присутствия.