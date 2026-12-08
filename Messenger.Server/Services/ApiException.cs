namespace Messenger.Server.Services; // Помещает ошибку бизнес-логики в пространство имён сервисов.

public sealed class ApiException(int statusCode, string message) : Exception(message) // Создаёт исключение, которое хранит HTTP-код и текст ошибки.
{ // Открывает тело класса ApiException.
    public int StatusCode { get; } = statusCode; // Сохраняет HTTP-код, который API вернёт клиенту.
} // Закрывает класс ApiException.