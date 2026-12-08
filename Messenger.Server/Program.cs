using Messenger.Server.Data;
using Messenger.Server.Services;
using Microsoft.EntityFrameworkCore; // Подключает EF Core и настройку SQLite.
using Messenger.Server.Api; // Подключает расширения регистрации HTTP-маршрутов.
using Messenger.Server.Data; // Подключает контекст базы данных.
using Messenger.Server.Services; // Подключает сервисы и исключение бизнес-логики.
using Messenger.Shared.Contracts; // Подключает единый DTO ошибки API.
using Messenger.Server.Networking; // Подключает UDP-сервер и общий реестр TCP-соединений.
using Messenger.Server.Realtime; // Подключает обработчик и реестр WebSocket-соединений.
var builder = WebApplication.CreateBuilder(args); // Создаёт настройки и построитель ASP.NET Core-приложения.
builder.WebHost.UseUrls("http://0.0.0.0:5080"); // Принимает HTTP-подключения на порту 5080 со всех сетевых интерфейсов компьютера.
builder.Services.AddDbContextFactory<AppDbContext>(options => options.UseSqlite("Data Source=messenger.db")); // Регистрирует фабрику контекстов и подключение к локальной SQLite-базе.
builder.Services.AddScoped<AuthService>(); // Регистрирует сервис регистрации, входа, токенов и выхода.
builder.Services.AddScoped<UserService>(); // Регистрирует сервис получения списка пользователей.
builder.Services.AddScoped<MessageService>(); // Регистрирует сервис сохранения и чтения сообщений.
builder.Services.AddSingleton<ConnectionManager>(); // Создаёт один общий реестр TCP-подключений для сервера.
builder.Services.AddHostedService<TcpChatServer>(); // Запускает TCP-сервер как фоновую службу приложения.
builder.Services.AddSingleton<PresenceService>(); // Создаёт общий сервис, хранящий heartbeat всех сессий.
builder.Services.AddHostedService<UdpServer>(); // Запускает UDP-поиск и heartbeat как фоновую службу.
builder.Services.AddSingleton<WebSocketConnectionManager>(); // Создаёт единый реестр подключённых браузеров.
builder.Services.AddSingleton<ChatWebSocketHandler>(); // Создаёт обработчик WebSocket-подключений.
builder.Services.AddSingleton<Messenger.Server.Networking.ConnectionManager>(); // Регистрирует общий реестр TCP-соединений.
builder.Services.AddSingleton<Messenger.Server.Realtime.WebSocketConnectionManager>(); // Регистрирует отдельный реестр браузерных WebSocket-соединений.
builder.Services.AddSingleton<Messenger.Server.Realtime.ChatWebSocketHandler>(); // Регистрирует обработчик браузерного WebSocket-чата.
builder.Services.AddSingleton<Messenger.Server.Services.MessageRateLimiter>(); // Использует общий счётчик частоты для всех сетевых каналов.
builder.Services.AddHostedService<Messenger.Server.Networking.EchoServer>(); // Запускает TCP-эхо-сервер параллельно с веб-приложением.
var app = builder.Build(); // Создаёт веб-приложение с зарегистрированными зависимостями.
app.UseWebSockets(); // Включает WebSocket-подключения в ASP.NET Core.
app.MapGet("/ws", async (HttpContext context) => // Создаёт GET-маршрут для WebSocket-подключения браузера.
{ // Начинает обработку запроса к маршруту /ws.
    var handler = context.RequestServices.GetRequiredService<Messenger.Server.Realtime.ChatWebSocketHandler>(); // Получает зарегистрированный WebSocket-обработчик из DI-контейнера.
    await handler.HandleAsync(context); // Передаёт запрос обработчику, который принимает сокет и проверяет авторизацию.
}); // Завершает регистрацию WebSocket-маршрута.
app.Use(async (context, next) => // Добавляет обработку ошибок и запись каждого HTTP-запроса в лог.
{ // Открывает тело middleware.
    try // Начинает выполнение следующего обработчика с перехватом ошибок API.
    { // Открывает основной блок обработки запроса.
        await next(context); // Передаёт запрос следующему middleware или конечному маршруту.
        if (context.Response.StatusCode == StatusCodes.Status404NotFound) // Проверяет, не был ли запрос направлен на неизвестный маршрут.
        { // Открывает обработку неизвестного маршрута.
            await context.Response.WriteAsJsonAsync(new ErrorDto("Маршрут не найден."), context.RequestAborted); // Возвращает неизвестный маршрут в согласованном JSON-формате.
        } // Закрывает обработку неизвестного маршрута.
    } // Закрывает основной блок обработки запроса.
    catch (ApiException exception) // Перехватывает ожидаемую ошибку бизнес-логики с заданным HTTP-кодом.
    { // Открывает обработку ожидаемой ошибки API.
        context.Response.StatusCode = exception.StatusCode; // Устанавливает HTTP-код, указанный бизнес-логикой.
        await context.Response.WriteAsJsonAsync(new ErrorDto(exception.Message), context.RequestAborted); // Возвращает клиенту текст ошибки в JSON.
    } // Закрывает обработку ожидаемой ошибки API.
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) // Обрабатывает случай, когда клиент прекратил запрос.
    { // Открывает обработку отменённого клиентом запроса.
    } // Закрывает обработку отменённого запроса.
    catch (Exception exception) // Перехватывает непредвиденные ошибки, не раскрывая подробности клиенту.
    { // Открывает обработку непредвиденной ошибки.
        Console.Error.WriteLine($"Ошибка сервера: {exception}"); // Записывает подробности исключения только в консоль сервера.
        if (!context.Response.HasStarted) // Проверяет, можно ли ещё изменить HTTP-ответ.
        { // Открывает формирование ответа на внутреннюю ошибку.
            context.Response.Clear(); // Удаляет незавершённый ответ перед формированием ошибки.
            context.Response.StatusCode = StatusCodes.Status500InternalServerError; // Устанавливает HTTP-код внутренней ошибки.
            await context.Response.WriteAsJsonAsync(new ErrorDto("Внутренняя ошибка сервера."), context.RequestAborted); // Возвращает безопасный текст ошибки в JSON.
        } // Закрывает формирование ответа на внутреннюю ошибку.
    } // Закрывает обработку непредвиденной ошибки.
    finally // Выполняет логирование независимо от результата обработки.
    { // Открывает завершающий блок логирования.
        Console.WriteLine($"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {context.Request.Method} {context.Request.Path} -> {context.Response.StatusCode}"); // Печатает время, метод, путь и итоговый HTTP-код запроса.
    } // Закрывает завершающий блок логирования.
}); // Завершает регистрацию middleware обработки ошибок и логирования.
await using (var migrationScope = app.Services.CreateAsyncScope()) // Создаёт отдельную область зависимостей для запуска миграций.
{ // Открывает область подготовки базы данных.
    var dbFactory = migrationScope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>(); // Получает зарегистрированную фабрику контекста базы.
    await using var db = await dbFactory.CreateDbContextAsync(); // Создаёт контекст для проверки состояния базы.
    var pendingMigrations = await db.Database.GetPendingMigrationsAsync(); // Получает список ещё не применённых миграций.
    foreach (var migration in pendingMigrations) // Перебирает миграции, которые предстоит применить.
    { // Открывает цикл вывода миграций.
        Console.WriteLine($"Ожидает применения миграция: {migration}"); // Печатает имя миграции, которая будет применена.
    } // Завершает цикл вывода миграций.
    await db.Database.MigrateAsync(); // Создаёт или обновляет базу согласно всем доступным миграциям.
} // Завершает область подготовки базы.
app.UseDefaultFiles(); // Перенаправляет запрос к корню сайта на index.html из папки wwwroot.
app.UseStaticFiles(); // Отдаёт браузеру index.html, CSS и JavaScript из папки wwwroot.
app.UseWebSockets(); // Включает WebSocket для подключения браузерного чата.
app.MapAuthEndpoints(); // Подключает маршруты регистрации, входа и выхода.
app.MapUserEndpoints(); // Подключает защищённый маршрут списка пользователей.
app.MapPresenceEndpoints(); // Подключает HTTP-маршруты heartbeat и выхода из онлайн-статуса.
app.MapMessageEndpoints(); // Подключает защищённый маршрут истории сообщений.
app.MapStatsEndpoints(); // Подключает защищённый маршрут статистики активности.
app.MapGet("/health", () => Results.Ok(new { status = "ok" })); // Добавляет отдельный адрес для проверки доступности сервера.
app.Map("/ws", (HttpContext context, ChatWebSocketHandler handler) => handler.HandleAsync(context)); // Направляет WebSocket-подключения чата в обработчик.
app.MapFallback("/api/{**path}", () => Results.Json(new ErrorDto("Маршрут не найден."), statusCode: StatusCodes.Status404NotFound)); // Возвращает JSON 404 для неизвестных API-адресов.
app.MapFallbackToFile("index.html"); // Показывает веб-клиент для корня сайта и остальных не-API адресов.
app.Run(); // Запускает сервер и начинает принимать запросы.