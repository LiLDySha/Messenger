namespace Messenger.Server.Data; // Помещает сущность сессии в пространство имён слоя данных.

public sealed class Session // Объявляет сущность авторизованной пользовательской сессии.
{ // Открывает тело сущности сессии.
    public int Id { get; set; } // Хранит первичный ключ сессии.
    public string Token { get; set; } = string.Empty; // Хранит случайный токен, предъявляемый клиентом для авторизации.
    public int UserId { get; set; } // Хранит идентификатор пользователя, которому принадлежит сессия.
    public User User { get; set; } = null!; // Ссылается на владельца сессии.
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow; // Хранит время создания сессии в UTC.
    public DateTime ExpiresAt { get; set; } // Хранит срок действия сессии в UTC.
} // Закрывает сущность сессии.