using Microsoft.AspNetCore.Mvc; // Подключает формирование JSON-ответов с заданным HTTP-кодом.
using Messenger.Server.Services; // Подключает AuthService и ApiException для обработчиков маршрутов.
using Messenger.Shared.Contracts; // Подключает DTO запросов и ответов аутентификации.
namespace Messenger.Server.Api; // Помещает маршруты аутентификации в пространство имён HTTP API.

public static class AuthEndpoints // Объявляет регистрацию маршрутов аутентификации.
{ // Открывает тело класса маршрутов аутентификации.
    private static async Task<IResult> GetCurrentUserAsync(HttpContext context, AuthService authService) // Проверяет токен и возвращает данные вошедшего пользователя.
    { // Начинает обработчик проверки сессии.
        var token = EndpointHelpers.GetBearerToken(context); // Извлекает Bearer-токен из заголовка запроса.
        var user = await authService.ValidateTokenUserAsync(token, context.RequestAborted); // Проверяет срок действия сессии и загружает пользователя.
        return user is null ? throw new ApiException(401, "Токен недействителен или истёк.") : Results.Ok(user); // Возвращает данные пользователя или HTTP 401.
    } // Завершает обработчик проверки сессии.
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints) // Добавляет маршруты регистрации, входа и выхода.
    { // Открывает тело регистрации маршрутов.
        endpoints.MapPost("/api/auth/register", RegisterAsync); // Добавляет POST-маршрут регистрации пользователя.
        endpoints.MapPost("/api/auth/login", LoginAsync); // Добавляет POST-маршрут входа пользователя.
        endpoints.MapPost("/api/auth/logout", LogoutAsync); // Добавляет POST-маршрут завершения текущей сессии.
        endpoints.MapGet("/api/auth/me", GetCurrentUserAsync); // Добавляет маршрут проверки текущей пользовательской сессии.
        return endpoints; // Возвращает построитель, чтобы цепочку регистрации маршрутов можно было продолжить.
    } // Закрывает метод регистрации маршрутов.
    private static async Task<IResult> RegisterAsync(HttpContext context, AuthService authService) // Обрабатывает запрос регистрации и формирует HTTP-ответ.
    { // Открывает обработчик регистрации.
        var request = await EndpointHelpers.ReadJsonAsync<RegisterRequest>(context); // Читает JSON с логином и паролем или возвращает HTTP 400.
        if (request.UserName is null || request.Password is null) // Проверяет, не передал ли клиент null вместо логина или пароля.
        { // Открывает ветку некорректных полей регистрации.
            throw new ApiException(400, "Логин и пароль обязательны."); // Возвращает понятную ошибку для отсутствующих полей.
        } // Закрывает проверку полей регистрации.
        var user = await authService.RegisterAsync(request.UserName, request.Password, context.RequestAborted); // Создаёт пользователя через сервис аутентификации.
        return Results.Json(user, statusCode: StatusCodes.Status201Created); // Возвращает созданного пользователя с HTTP-кодом 201.
    } // Закрывает обработчик регистрации.
    private static async Task<IResult> LoginAsync(HttpContext context, AuthService authService) // Обрабатывает запрос входа и возвращает токен сессии.
    { // Открывает обработчик входа.
        var request = await EndpointHelpers.ReadJsonAsync<LoginRequest>(context); // Читает JSON с логином и паролем или возвращает HTTP 400.
        if (request.UserName is null || request.Password is null) // Проверяет, переданы ли обязательные поля входа.
        { // Открывает ветку отсутствующих полей входа.
            throw new ApiException(400, "Логин и пароль обязательны."); // Возвращает HTTP 400, если логин или пароль отсутствуют.
        } // Закрывает проверку полей входа.
        var response = await authService.LoginAsync(request.UserName, request.Password, context.RequestAborted); // Проверяет данные и создаёт сессию пользователя.
        return Results.Ok(response); // Возвращает токен и публичные сведения о вошедшем пользователе.
    } // Закрывает обработчик входа.
    private static async Task<IResult> LogoutAsync(HttpContext context, AuthService authService, PresenceService presenceService) // Завершает heartbeat и удаляет пользовательскую сессию.
    { // Начинает обработчик выхода.
        var token = EndpointHelpers.GetBearerToken(context); // Извлекает токен из заголовка Authorization.
        var userId = await authService.ValidateTokenAsync(token, context.RequestAborted); // Проверяет, принадлежит ли токен действующей сессии.
        if (userId is null) // Проверяет, не истекла ли сессия до запроса выхода.
        { // Начинает обработку уже недействительной сессии.
            return Results.NoContent(); // Считает повторный выход успешным и не раскрывает состояние токена.
        } // Завершает обработку недействительной сессии.
        await presenceService.MarkByeAsync(token, context.RequestAborted); // Удаляет heartbeat-сессию и рассылает статус офлайн при необходимости.
        await authService.LogoutAsync(token, context.RequestAborted); // Удаляет сессию авторизации из базы данных.
        return Results.NoContent(); // Возвращает HTTP 204 без тела ответа.
    } // Завершает обработчик выхода.
} // Закрывает класс маршрутов аутентификации.