using Messenger.Server.Services; // Подключает сервис авторизации и сервис пользователей.
namespace Messenger.Server.Api; // Помещает маршруты пользователей в пространство имён HTTP API.

public static class UserEndpoints // Объявляет маршруты списка и отдельных пользователей.
{ // Начинает тело класса маршрутов.
    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder endpoints) // Регистрирует маршруты работы с пользователями.
    { // Начинает регистрацию маршрутов.
        endpoints.MapGet("/api/users", GetUsersAsync); // Добавляет защищённый маршрут списка пользователей с необязательным поиском.
        endpoints.MapGet("/api/users/{id:int}", GetUserAsync); // Добавляет защищённый маршрут получения пользователя по числовому ID.
        endpoints.MapDelete("/api/users/{id:int}", DeleteUserAsync); // Добавляет маршрут удаления собственного аккаунта.
        return endpoints; // Возвращает построитель маршрутов.
    } // Завершает регистрацию маршрутов.
    private static async Task<IResult> GetUsersAsync(HttpContext context, AuthService authService, UserService userService) // Проверяет токен и возвращает список пользователей.
    { // Начинает обработчик списка.
        await EndpointHelpers.RequireUserIdAsync(context, authService); // Требует действующий Bearer-токен.
        var search = context.Request.Query.TryGetValue("search", out var searchValue) ? searchValue.ToString() : null; // Читает необязательный параметр поиска.
        var users = await userService.GetAllAsync(search, context.RequestAborted); // Загружает пользователей с учётом поискового фильтра.
        return Results.Ok(users); // Возвращает список пользователей со статусом HTTP 200.
    } // Завершает обработчик списка.
    private static async Task<IResult> GetUserAsync(int id, HttpContext context, AuthService authService, UserService userService) // Проверяет токен и возвращает одного пользователя.
    { // Начинает обработчик отдельного пользователя.
        await EndpointHelpers.RequireUserIdAsync(context, authService); // Требует действующий Bearer-токен.
        var user = await userService.GetByIdAsync(id, context.RequestAborted); // Загружает пользователя или получает ошибку 404.
        return Results.Ok(user); // Возвращает открытые данные пользователя со статусом HTTP 200.
    } // Завершает обработчик отдельного пользователя.
    private static async Task<IResult> DeleteUserAsync(int id, HttpContext context, AuthService authService, UserService userService) // Удаляет пользователя только по запросу самого владельца.
    { // Начинает обработчик удаления.
        var currentUserId = await EndpointHelpers.RequireUserIdAsync(context, authService); // Проверяет токен и получает ID текущего пользователя.
        if (currentUserId != id) // Проверяет, совпадает ли ID в адресе с владельцем токена.
        { // Начинает отказ в удалении чужого аккаунта.
            throw new ApiException(403, "Можно удалить только собственный аккаунт."); // Возвращает HTTP 403 для попытки удалить другого пользователя.
        } // Завершает проверку владельца.
        await userService.DeleteAsync(id, context.RequestAborted); // Удаляет аккаунт и его сообщения.
        return Results.NoContent(); // Возвращает HTTP 204 без тела после успешного удаления.
    } // Завершает обработчик удаления.
} // Завершает класс маршрутов пользователей.