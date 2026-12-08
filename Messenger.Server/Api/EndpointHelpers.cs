using System.Text.Json; // Подключает разбор JSON и настройки сериализации запросов.
using Microsoft.AspNetCore.Mvc; // Подключает форматирование JSON-ответов HTTP API.
using Messenger.Server.Services; // Подключает сервисы и исключение бизнес-логики.
using Messenger.Shared.Contracts; // Подключает общие DTO ошибок и запросов.
namespace Messenger.Server.Api; // Помещает вспомогательные методы HTTP API в пространство имён маршрутов.

internal static class EndpointHelpers // Группирует вспомогательные методы, используемые HTTP-маршрутами.
{ // Открывает тело класса вспомогательных методов.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web); // Настраивает JSON в привычном для веба формате camelCase.
    public static async Task<T> ReadJsonAsync<T>(HttpContext context) where T : class // Объявляет чтение тела запроса с преобразованием ошибок формата в HTTP 400.
    { // Открывает тело метода чтения JSON.
        try // Начинает безопасную попытку чтения JSON из запроса.
        { // Открывает блок разбора тела запроса.
            var value = await context.Request.ReadFromJsonAsync<T>(JsonOptions, context.RequestAborted); // Читает и разбирает JSON с учётом отмены запроса.
            return value ?? throw new ApiException(400, "Тело запроса не должно быть пустым."); // Возвращает объект или формирует понятную ошибку для пустого тела.
        } // Закрывает блок разбора тела запроса.
        catch (JsonException) // Перехватывает синтаксически неверный JSON.
        { // Открывает ветку обработки неверного JSON.
            throw new ApiException(400, "Некорректный JSON в теле запроса."); // Преобразует ошибку разбора JSON в HTTP 400.
        } // Закрывает ветку обработки неверного JSON.
    } // Закрывает метод чтения JSON.
    public static string GetBearerToken(HttpContext context) // Извлекает Bearer-токен из заголовка текущего запроса.
    { // Начинает метод извлечения токена.
        var authorization = context.Request.Headers.Authorization.ToString(); // Читает HTTP-заголовок Authorization.
        const string prefix = "Bearer "; // Задаёт обязательную схему передачи токена.
        if (!authorization.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) // Проверяет, что заголовок начинается со схемы Bearer.
        { // Начинает обработку отсутствующего или неправильного заголовка.
            throw new ApiException(401, "Требуется токен авторизации Bearer."); // Возвращает HTTP 401, если токен не передан.
        } // Завершает проверку схемы Bearer.
        var token = authorization[prefix.Length..].Trim(); // Извлекает значение токена после схемы и удаляет пробелы.
        if (token.Length == 0) // Проверяет, что после схемы действительно передан токен.
        { // Начинает обработку пустого токена.
            throw new ApiException(401, "Требуется токен авторизации Bearer."); // Возвращает HTTP 401 для пустого токена.
        } // Завершает проверку пустого токена.
        return token; // Возвращает извлечённый токен вызывающему коду.
    } // Завершает метод извлечения токена.
    public static async Task<int> RequireUserIdAsync(HttpContext context, AuthService authService) // Проверяет токен и возвращает ID пользователя.
    { // Начинает метод проверки авторизации.
        var token = GetBearerToken(context); // Извлекает Bearer-токен из заголовка запроса.
        var userId = await authService.ValidateTokenAsync(token, context.RequestAborted); // Проверяет токен и получает ID его владельца.
        return userId ?? throw new ApiException(401, "Токен недействителен или срок его действия истёк."); // Возвращает ID либо ошибку недействительного токена.
    } // Завершает метод проверки авторизации.
} // Закрывает класс вспомогательных методов.