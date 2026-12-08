using System.Collections.Concurrent; // Подключает потокобезопасный словарь подключённых браузеров.
using System.Net.WebSockets; // Подключает тип WebSocket для браузерных соединений.
using System.Text.Json; // Подключает сериализацию пакетов чата в JSON.
using Messenger.Shared.Contracts; // Подключает общий формат пакетов чата.
namespace Messenger.Server.Realtime; // Помещает WebSocket-классы в пространство имён реального времени.

public sealed class WebSocketConnectionManager // Объявляет реестр активных WebSocket-соединений.
{ // Открывает тело класса реестра.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web); // Настраивает JSON в браузерном формате с именами свойств camelCase.
    private readonly ConcurrentDictionary<Guid, WebSocketClientConnection> connections = new(); // Хранит активные соединения, допуская параллельный доступ.
    public void Add(WebSocketClientConnection connection) // Добавляет авторизованное соединение в реестр.
    { // Открывает метод добавления соединения.
        connections.TryAdd(connection.ConnectionId, connection); // Добавляет запись с уникальным идентификатором подключения.
    } // Закрывает метод добавления.
    public void Remove(WebSocketClientConnection connection) // Удаляет отключившееся соединение из реестра.
    { // Открывает метод удаления соединения.
        connections.TryRemove(connection.ConnectionId, out _); // Удаляет соединение и игнорирует возвращённый объект.
    } // Закрывает метод удаления.
    public async Task BroadcastAsync(ChatPacket packet, CancellationToken cancellationToken = default) // Рассылает пакет всем подключённым браузерам.
    { // Открывает метод общей рассылки.
        var targets = connections.Values.ToArray(); // Создаёт снимок активных соединений перед рассылкой.
        var json = JsonSerializer.Serialize(packet, JsonOptions); // Сериализует пакет в JSON с camelCase-именами свойств.
        var sends = targets.Select(connection => SendSafelyAsync(connection, json, cancellationToken)); // Создаёт отправку для каждого соединения с обработкой его отключения.
        await Task.WhenAll(sends); // Ожидает завершения отправки всем браузерам.
    } // Закрывает метод общей рассылки.
    public async Task SendToUsersAsync(IEnumerable<int> userIds, ChatPacket packet, CancellationToken cancellationToken = default) // Рассылает пакет только соединениям выбранных пользователей.
    { // Открывает метод адресной рассылки.
        var idSet = userIds.ToHashSet(); // Создаёт множество ID для быстрой проверки адресатов.
        var targets = connections.Values.Where(connection => idSet.Contains(connection.UserId)).ToArray(); // Выбирает подключения указанных пользователей.
        var json = JsonSerializer.Serialize(packet, JsonOptions); // Сериализует пакет в JSON с camelCase-именами свойств.
        var sends = targets.Select(connection => SendSafelyAsync(connection, json, cancellationToken)); // Создаёт отдельную безопасную отправку каждому адресату.
        await Task.WhenAll(sends); // Ожидает завершения отправки всем адресатам.
    } // Закрывает метод адресной рассылки.
    private static async Task SendSafelyAsync(WebSocketClientConnection connection, string json, CancellationToken cancellationToken) // Отправляет пакет и игнорирует отключение отдельного клиента.
    { // Открывает метод безопасной отправки.
        try // Изолирует ошибку конкретного WebSocket-соединения.
        { // Открывает попытку отправки.
            await connection.SendAsync(json, cancellationToken); // Отправляет сериализованный пакет клиенту.
        } // Закрывает попытку отправки.
        catch (WebSocketException) // Перехватывает сетевую ошибку конкретного браузерного клиента.
        { // Открывает обработку отключившегося клиента.
        } // Закрывает обработку сетевой ошибки.
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) // Перехватывает отмену отправки из-за закрытия отдельного соединения.
        { // Открывает обработку локальной отмены отправки.
        } // Закрывает обработку локальной отмены отправки.
    } // Закрывает метод безопасной отправки.
} // Закрывает класс реестра WebSocket-подключений.
public sealed class WebSocketClientConnection(WebSocket socket, int userId) : IAsyncDisposable // Объявляет авторизованное соединение браузера.
{ // Открывает тело класса подключения.
    private readonly SemaphoreSlim sendLock = new(1, 1); // Не допускает параллельную запись пакетов в один WebSocket.
    public Guid ConnectionId { get; } = Guid.NewGuid(); // Назначает соединению уникальный идентификатор.
    public WebSocket Socket { get; } = socket; // Хранит WebSocket-соединение браузера.
    public int UserId { get; } = userId; // Хранит ID пользователя, прошедшего авторизацию.
    public async Task SendAsync(string json, CancellationToken cancellationToken) // Отправляет один текстовый пакет браузеру.
    { // Открывает метод отправки.
        await sendLock.WaitAsync(cancellationToken); // Получает блокировку, чтобы сообщения не перемешивались.
        try // Гарантирует освобождение блокировки после отправки.
        { // Открывает блок записи.
            if (Socket.State == WebSocketState.Open) // Проверяет, что соединение ещё открыто.
            { // Открывает отправку в активное соединение.
                var bytes = System.Text.Encoding.UTF8.GetBytes(json); // Кодирует JSON-текст в байты UTF-8.
                await Socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancellationToken); // Отправляет один завершённый текстовый WebSocket-пакет.
            } // Закрывает проверку состояния сокета.
        } // Закрывает блок записи.
        finally // Всегда освобождает блокировку отправки.
        { // Открывает блок освобождения.
            sendLock.Release(); // Разрешает следующей задаче отправить пакет.
        } // Закрывает блок освобождения.
    } // Закрывает метод отправки.
    public ValueTask DisposeAsync() // Освобождает блокировку, принадлежащую соединению.
    { // Открывает метод освобождения.
        sendLock.Dispose(); // Освобождает объект синхронизации отправки.
        return ValueTask.CompletedTask; // Завершает освобождение без дополнительной асинхронной работы.
    } // Закрывает метод освобождения.
} // Закрывает класс подключения.