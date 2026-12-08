using System.Collections.Concurrent; // Подключает потокобезопасный словарь соединений.
using System.Net.Sockets; // Подключает типы TCP-сокета и сетевого потока.
using System.Text.Json; // Подключает сериализацию пакетов в JSON.
using Messenger.Shared; // Подключает чтение и запись кадров TCP-протокола.
using Messenger.Shared.Contracts; // Подключает общий формат пакета чата.
namespace Messenger.Server.Networking; // Помещает сетевые соединения в пространство имён сетевого слоя.

public sealed class ConnectionManager // Объявляет реестр активных TCP-соединений пользователей.
{ // Открывает тело класса реестра соединений.
    private readonly ConcurrentDictionary<Guid, TcpClientConnection> connections = new(); // Хранит соединения с уникальным ключом и допускает параллельный доступ.
    public void Add(TcpClientConnection connection) // Добавляет прошедшее авторизацию соединение в реестр.
    { // Открывает тело метода добавления.
        connections.TryAdd(connection.ConnectionId, connection); // Добавляет соединение, не перезаписывая другие подключения.
    } // Закрывает метод добавления.
    public void Remove(TcpClientConnection connection) // Удаляет соединение из реестра после отключения.
    { // Открывает тело метода удаления.
        connections.TryRemove(connection.ConnectionId, out _); // Удаляет запись и игнорирует результат поиска.
    } // Закрывает метод удаления.
    public async Task SendToUserAsync(int userId, ChatPacket packet, CancellationToken cancellationToken = default) // Отправляет пакет всем подключениям конкретного пользователя.
    { // Открывает тело отправки пользователю.
        var targets = connections.Values.Where(connection => connection.UserId == userId).ToArray(); // Создаёт снимок соединений адресата перед отправкой.
        await Task.WhenAll(targets.Select(connection => connection.SendPacketAsync(packet, cancellationToken))); // Отправляет пакет всем устройствам пользователя параллельно.
    } // Закрывает метод отправки пользователю.
    public async Task BroadcastCommonAsync(ChatPacket packet, CancellationToken cancellationToken = default) // Рассылает пакет всем подключённым пользователям.
    { // Открывает тело общей рассылки.
        var targets = connections.Values.ToArray(); // Создаёт снимок активных соединений перед рассылкой.
        await Task.WhenAll(targets.Select(connection => connection.SendPacketAsync(packet, cancellationToken))); // Отправляет пакет каждому подключённому клиенту.
    } // Закрывает метод общей рассылки.
    public async Task BroadcastPrivateAsync(int senderId, int recipientId, ChatPacket packet, CancellationToken cancellationToken = default) // Доставляет личное сообщение отправителю и получателю.
    { // Открывает тело личной рассылки.
        var targets = connections.Values.Where(connection => connection.UserId == senderId || connection.UserId == recipientId).ToArray(); // Выбирает устройства отправителя и получателя.
        await Task.WhenAll(targets.Select(connection => connection.SendPacketAsync(packet, cancellationToken))); // Отправляет пакет всем выбранным устройствам.
    } // Закрывает метод личной рассылки.
} // Закрывает класс реестра соединений.
public sealed class TcpClientConnection(TcpClient client, int userId, string userName) : IAsyncDisposable // Объявляет авторизованное подключение и обеспечивает его асинхронное закрытие.
{ // Открывает тело класса TCP-подключения.
    private readonly SemaphoreSlim sendLock = new(1, 1); // Запрещает параллельную запись кадров в один TCP-поток.
    public Guid ConnectionId { get; } = Guid.NewGuid(); // Назначает этому соединению уникальный идентификатор.
    public TcpClient Client { get; } = client; // Хранит TCP-клиент для доступа к сетевому потоку.
    public NetworkStream Stream { get; } = client.GetStream(); // Получает сетевой поток для чтения и записи кадров.
    public int UserId { get; } = userId; // Хранит идентификатор авторизованного пользователя.
    public string UserName { get; } = userName; // Хранит имя авторизованного пользователя.
    public async Task SendPacketAsync(ChatPacket packet, CancellationToken cancellationToken = default) // Сериализует пакет и безопасно отправляет его по TCP.
    { // Открывает тело отправки пакета.
        var json = JsonSerializer.Serialize(packet); // Преобразует пакет чата в JSON-текст.
        await sendLock.WaitAsync(cancellationToken); // Получает блокировку, чтобы записи не пересекались.
        try // Гарантирует освобождение блокировки после отправки.
        { // Открывает блок отправки кадра.
            await FrameIO.WriteFrameAsync(Stream, json, cancellationToken); // Отправляет JSON как TCP-кадр с длиной и телом.
        } // Закрывает блок отправки кадра.
        finally // Выполняет освобождение блокировки даже при сетевой ошибке.
        { // Открывает освобождение блокировки.
            sendLock.Release(); // Разрешает следующую отправку в этот поток.
        } // Закрывает освобождение блокировки.
    } // Закрывает метод отправки пакета.
    public async ValueTask DisposeAsync() // Асинхронно освобождает TCP-ресурсы подключения.
    { // Открывает тело освобождения ресурсов.
        sendLock.Dispose(); // Освобождает системный объект синхронизации записи.
        Stream.Dispose(); // Закрывает поток соединения.
        Client.Dispose(); // Закрывает TCP-клиент и его сокет.
        await ValueTask.CompletedTask; // Завершает асинхронный метод без дополнительного ожидания.
    } // Закрывает метод освобождения ресурсов.
} // Закрывает класс TCP-подключения.