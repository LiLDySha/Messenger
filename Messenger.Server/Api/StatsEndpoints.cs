using Messenger.Server.Services; // Подключает проверку токена и сервис статистики сообщений.
namespace Messenger.Server.Api; // Помещает маршрут статистики в пространство имён HTTP API.

public static class StatsEndpoints // Объявляет регистрацию маршрутов статистики.
{ // Начинает тело класса маршрутов статистики.
    public static IEndpointRouteBuilder MapStatsEndpoints(this IEndpointRouteBuilder endpoints) // Регистрирует защищённый маршрут статистики.
    { // Начинает регистрацию маршрутов.
        endpoints.MapGet("/api/stats/top-users", GetTopUsersAsync); // Добавляет маршрут трёх самых активных пользователей.
        return endpoints; // Возвращает построитель маршрутов.
    } // Завершает регистрацию маршрутов.
    private static async Task<IResult> GetTopUsersAsync(HttpContext context, AuthService authService, MessageService messageService) // Проверяет токен и получает статистику активности.
    { // Начинает обработчик статистики.
        await EndpointHelpers.RequireUserIdAsync(context, authService); // Требует действующий Bearer-токен.
        var users = await messageService.GetTopActiveUsersAsync(context.RequestAborted); // Загружает статистику с поддержкой отмены запроса.
        return Results.Ok(users); // Возвращает JSON-массив лидеров с HTTP-кодом 200.
    } // Завершает обработчик статистики.
} // Завершает класс маршрутов статистики.