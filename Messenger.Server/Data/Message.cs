namespace Messenger.Server.Data; // Помещает сущность сообщения в пространство имён слоя данных.

public sealed class Message // Объявляет сущность сообщения, сохраняемую в базе данных.
{ // Открывает тело сущности сообщения.
    public long Id { get; set; } // Хранит первичный ключ сообщения.
    public int SenderId { get; set; } // Хранит идентификатор пользователя, отправившего сообщение.
    public User Sender { get; set; } = null!; // Ссылается на сущность автора сообщения.
    public int? RecipientId { get; set; } // Хранит адресата личного сообщения или null для общего чата.
    public User? Recipient { get; set; } // Ссылается на адресата личного сообщения, если он задан.
    public string Text { get; set; } = string.Empty; // Хранит текст сообщения.
    public DateTime SentAt { get; set; } = DateTime.UtcNow; // Хранит время отправки сообщения в UTC.
} // Закрывает сущность сообщения.