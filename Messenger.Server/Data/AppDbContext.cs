using Microsoft.EntityFrameworkCore; // Подключает EF Core для настройки контекста и сущностей.
namespace Messenger.Server.Data; // Помещает контекст базы данных в пространство имён слоя данных.

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options) // Объявляет контекст и принимает настройки подключения к базе.
{ // Открывает тело контекста базы данных.
    public DbSet<User> Users => Set<User>(); // Предоставляет EF Core набор пользователей для запросов и изменений.
    public DbSet<Message> Messages => Set<Message>(); // Предоставляет EF Core набор сообщений для запросов и изменений.
    public DbSet<Session> Sessions => Set<Session>(); // Предоставляет EF Core набор сессий для запросов и изменений.
    protected override void OnModelCreating(ModelBuilder modelBuilder) // Настраивает имена таблиц, ограничения и отношения сущностей.
    { // Открывает тело настройки модели.
        base.OnModelCreating(modelBuilder); // Выполняет стандартную настройку модели, заданную базовым DbContext.
        modelBuilder.Entity<User>(entity => // Начинает настройку таблицы пользователей.
        { // Открывает настройки сущности пользователя.
            entity.ToTable("Users"); // Задаёт таблице пользователей имя Users.
            entity.HasKey(user => user.Id); // Назначает Id первичным ключом пользователя.
            entity.Property(user => user.UserName).HasMaxLength(32).IsRequired(); // Ограничивает имя 32 символами и делает его обязательным.
            entity.HasIndex(user => user.UserName).IsUnique(); // Запрещает создавать пользователей с повторяющимися именами.
            entity.Property(user => user.PasswordHash).HasMaxLength(256).IsRequired(); // Ограничивает размер хеша и требует его наличия.
            entity.Property(user => user.PasswordSalt).HasMaxLength(128).IsRequired(); // Ограничивает размер соли и требует её наличия.
            entity.HasMany(user => user.SentMessages).WithOne(message => message.Sender).HasForeignKey(message => message.SenderId).OnDelete(DeleteBehavior.Restrict); // Связывает отправителя с сообщениями и запрещает удаление автора при наличии истории.
            entity.HasMany(user => user.Sessions).WithOne(session => session.User).HasForeignKey(session => session.UserId).OnDelete(DeleteBehavior.Cascade); // Связывает пользователя с сессиями и удаляет его сессии вместе с ним.
        }); // Завершает настройку сущности пользователя.
        modelBuilder.Entity<Message>(entity => // Начинает настройку таблицы сообщений.
        { // Открывает настройки сущности сообщения.
            entity.ToTable("Messages"); // Задаёт таблице сообщений имя Messages.
            entity.HasKey(message => message.Id); // Назначает Id первичным ключом сообщения.
            entity.Property(message => message.Text).HasMaxLength(4000).IsRequired(); // Ограничивает сообщение 4000 символами и делает текст обязательным.
            entity.HasIndex(message => message.SentAt); // Добавляет индекс для сортировки сообщений по времени.
            entity.HasOne(message => message.Recipient).WithMany().HasForeignKey(message => message.RecipientId).OnDelete(DeleteBehavior.SetNull); // Связывает личное сообщение с получателем и очищает адресата при его удалении.
        }); // Завершает настройку сущности сообщения.
        modelBuilder.Entity<Session>(entity => // Начинает настройку таблицы сессий.
        { // Открывает настройки сущности сессии.
            entity.ToTable("Sessions"); // Задаёт таблице сессий имя Sessions.
            entity.HasKey(session => session.Id); // Назначает Id первичным ключом сессии.
            entity.Property(session => session.Token).HasMaxLength(64).IsRequired(); // Ограничивает токен 64 символами и требует его наличия.
            entity.HasIndex(session => session.Token).IsUnique(); // Запрещает повторение токенов сессий.
            entity.HasIndex(session => session.ExpiresAt); // Добавляет индекс для поиска истёкших сессий.
        }); // Завершает настройку сущности сессии.
    } // Завершает настройку модели.
} // Закрывает контекст базы данных.