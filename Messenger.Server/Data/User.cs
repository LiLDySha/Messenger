namespace Messenger.Server.Data; // Помещает сущность пользователя в пространство имён слоя данных.

public sealed class User // Объявляет сущность пользователя, хранимую в базе данных.
{ // Открывает тело сущности пользователя.
    public int Id { get; set; } // Хранит первичный ключ пользователя.
    public string UserName { get; set; } = string.Empty; // Хранит уникальное имя пользователя.
    public string PasswordHash { get; set; } = string.Empty; // Хранит хеш пароля вместо открытого пароля.
    public string PasswordSalt { get; set; } = string.Empty; // Хранит соль, использованную при вычислении хеша пароля.
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow; // Хранит время создания учётной записи в UTC.
    public DateTime? LastSeenAt { get; set; } // Хранит время последнего обнаруженного присутствия пользователя.
    public ICollection<Message> SentMessages { get; set; } = new List<Message>(); // Связывает пользователя с отправленными сообщениями.
    public ICollection<Session> Sessions { get; set; } = new List<Session>(); // Связывает пользователя с его сессиями входа.
} // Закрывает сущность пользователя.