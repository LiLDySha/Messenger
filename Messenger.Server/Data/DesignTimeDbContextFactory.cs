using Microsoft.EntityFrameworkCore; // Подключает настройки EF Core для SQLite.
using Microsoft.EntityFrameworkCore.Design; // Подключает интерфейс фабрики для инструментов миграций.
namespace Messenger.Server.Data; // Помещает фабрику контекста в пространство имён слоя данных.

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext> // Позволяет dotnet-ef создавать контекст при проектировании.
{ // Открывает тело фабрики контекста.
    public AppDbContext CreateDbContext(string[] args) // Создаёт контекст, который используют команды создания миграций.
    { // Открывает тело метода создания контекста.
        var options = new DbContextOptionsBuilder<AppDbContext>(); // Создаёт построитель настроек контекста базы данных.
        options.UseSqlite("Data Source=messenger.db"); // Настраивает подключение к локальной SQLite-базе messenger.db.
        return new AppDbContext(options.Options); // Возвращает контекст с настройками SQLite.
    } // Закрывает метод создания контекста.
} // Закрывает фабрику контекста.