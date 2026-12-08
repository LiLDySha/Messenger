using System.Net; // Подключает IPAddress для прослушивания всех сетевых интерфейсов.
using System.Net.Sockets; // Подключает TCP listener и TCP client.
using System.Text.Json; // Подключает разбор JSON-пакетов.
using Microsoft.Extensions.DependencyInjection; // Подключает создание областей зависимостей для каждого клиента.
using Microsoft.Extensions.Hosting; // Подключает базовый класс фоновой службы.
using Messenger.Server.Services; // Подключает сервисы авторизации и сообщений.
using Messenger.Shared; // Подключает методы чтения и записи TCP-кадров.
using Messenger.Shared.Contracts; // Подключает DTO сетевых пакетов и сообщений.
namespace Messenger.Server.Networking; // Помещает TCP-сервер в пространство имён сетевого слоя.

public sealed class TcpChatServer(IServiceScopeFactory scopeFactory, ConnectionManager connections, MessageRateLimiter rateLimiter, ILogger<TcpChatServer> logger) : BackgroundService // Создаёт TCP-сервер с доступом к реестру подключений и лимитеру.
{ // Открывает тело TCP-сервера.
    private readonly IServiceScopeFactory scopeFactory = scopeFactory; // Сохраняет фабрику областей для получения сервисов на время операции.
    private readonly ConnectionManager connections = connections; // Сохраняет общий реестр авторизованных соединений.
    private readonly ILogger<TcpChatServer> logger = logger; // Сохраняет логгер для событий и ошибок TCP-сервера.
    private readonly MessageRateLimiter rateLimiter = rateLimiter; // Сохраняет общий лимитер отправки для TCP-клиентов.
    private TcpListener? listener; // Хранит listener, чтобы остановить его при завершении приложения.
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) // Запускает цикл приёма TCP-подключений до остановки приложения.
    { // Открывает тело фонового цикла.
        listener = new TcpListener(IPAddress.Any, 5000); // Создаёт TCP listener на порту 5000 для всех сетевых интерфейсов.
        listener.Start(); // Начинает принимать входящие TCP-подключения.
        logger.LogInformation("TCP-чат слушает порт {Port}", 5000); // Пишет в лог адресуемый порт TCP-чата.
        try // Позволяет корректно завершить цикл при отмене приложения.
        { // Открывает основной блок приёма соединений.
            while (!stoppingToken.IsCancellationRequested) // Принимает клиентов, пока приложение не останавливается.
            { // Открывает цикл приёма очередного клиента.
                var client = await listener.AcceptTcpClientAsync(stoppingToken); // Асинхронно принимает нового клиента или прерывает ожидание при отмене.
                _ = HandleClientAsync(client, stoppingToken); // Запускает отдельную задачу обслуживания клиента, не блокируя приём следующих.
            } // Закрывает цикл приёма клиентов.
        } // Закрывает основной блок приёма.
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) // Обрабатывает штатную отмену фоновой службы.
        { // Открывает обработку штатной остановки.
        } // Закрывает обработку штатной остановки.
        catch (SocketException exception) when (stoppingToken.IsCancellationRequested) // Обрабатывает закрытие listener при остановке сервера.
        { // Открывает обработку ошибки остановленного listener.
            logger.LogDebug(exception, "TCP listener закрыт при остановке сервера"); // Записывает техническую информацию только в отладочный лог.
        } // Закрывает обработку ошибки остановленного listener.
        finally // Останавливает listener независимо от причины завершения цикла.
        { // Открывает завершающий блок listener.
            listener.Stop(); // Закрывает порт прослушивания и освобождает сокет.
        } // Закрывает завершающий блок listener.
    } // Закрывает фоновый цикл TCP-сервера.
    public override Task StopAsync(CancellationToken cancellationToken) // Останавливает TCP listener при штатном завершении хоста.
    { // Открывает тело метода остановки.
        listener?.Stop(); // Прерывает ожидание подключения, если listener уже создан.
        return base.StopAsync(cancellationToken); // Передаёт штатную отмену базовой фоновой службе.
    } // Закрывает метод остановки.
    private async Task HandleClientAsync(TcpClient client, CancellationToken serverToken) // Обслуживает одного TCP-клиента независимо от остальных подключений.
    { // Открывает тело обслуживания клиента.
        TcpClientConnection? connection = null; // Подготавливает ссылку для очистки авторизованного соединения.
        var remoteEndPoint = client.Client.RemoteEndPoint?.ToString() ?? "неизвестный адрес"; // Получает удалённый адрес клиента для лога сервера.
        logger.LogInformation("TCP-клиент подключился: {RemoteEndPoint}", remoteEndPoint); // Записывает подключение клиента в лог.
        try // Перехватывает сетевые и протокольные ошибки отдельного клиента.
        { // Открывает основной блок обслуживания клиента.
            using var authTimeout = CancellationTokenSource.CreateLinkedTokenSource(serverToken); // Создаёт токен, который можно отменить при остановке сервера или таймауте.
            authTimeout.CancelAfter(TimeSpan.FromSeconds(10)); // Ограничивает ожидание первого кадра аутентификации десятью секундами.
            var firstFrame = await FrameIO.ReadFrameAsync(client.GetStream(), authTimeout.Token); // Читает первый TCP-кадр с ограничением времени ожидания.
            if (firstFrame is null) // Проверяет, закрыл ли клиент соединение до отправки пакета авторизации.
            { // Открывает ветку отсутствующего первого кадра.
                return; // Завершает обслуживание клиента, не добавляя его в чат.
            } // Закрывает проверку первого кадра.
            var authPacket = JsonSerializer.Deserialize<ChatPacket>(firstFrame); // Разбирает JSON первого кадра как пакет протокола.
            if (authPacket is null || authPacket.Type != "auth" || string.IsNullOrWhiteSpace(authPacket.Text)) // Проверяет, что первый пакет содержит токен авторизации.
            { // Открывает ветку некорректного пакета авторизации.
                await SendUnauthenticatedAsync(client, new ChatPacket("auth_error", "Первым пакетом должен быть auth с токеном."), serverToken); // Отправляет ошибку до закрытия неавторизованного соединения.
                return; // Завершает обработку пакета с неверным типом или пустым токеном.
            } // Закрывает проверку формата авторизации.
            UserDto? user; // Объявляет переменную для публичных данных пользователя после проверки токена.
            await using (var scope = scopeFactory.CreateAsyncScope()) // Создаёт область зависимостей для проверки токена этого клиента.
            { // Открывает область сервиса авторизации.
                var authService = scope.ServiceProvider.GetRequiredService<AuthService>(); // Получает зарегистрированный сервис проверки токена.
                user = await authService.ValidateTokenUserAsync(authPacket.Text, serverToken); // Проверяет токен и загружает пользователя, которому он принадлежит.
            } // Освобождает область зависимостей после проверки токена.
            if (user is null) // Проверяет, действителен ли переданный токен сессии.
            { // Открывает ветку недействительного токена.
                await SendUnauthenticatedAsync(client, new ChatPacket("auth_error", "Токен недействителен или истёк."), serverToken); // Отправляет клиенту понятный отказ в авторизации.
                return; // Закрывает соединение, не допуская неавторизованного клиента в чат.
            } // Закрывает проверку токена.
            connection = new TcpClientConnection(client, user.Id, user.UserName); // Создаёт объект авторизованного TCP-соединения.
            connections.Add(connection); // Добавляет соединение в реестр доставки сообщений.
            await connection.SendPacketAsync(new ChatPacket("auth_ok", Data: System.Text.Json.JsonSerializer.SerializeToElement(user)), serverToken); // Подтверждает авторизацию и передаёт данные пользователя.
            logger.LogInformation("TCP-пользователь {UserName} авторизован с адреса {RemoteEndPoint}", user.UserName, remoteEndPoint); // Записывает успешную авторизацию в лог.
            while (!serverToken.IsCancellationRequested) // Читает команды, пока клиент и сервер остаются подключёнными.
            { // Открывает цикл чтения команд клиента.
                var frame = await FrameIO.ReadFrameAsync(connection.Stream, serverToken); // Читает следующий кадр из TCP-потока.
                if (frame is null) // Проверяет, закрыл ли клиент соединение между кадрами.
                { // Открывает ветку закрытого соединения.
                    break; // Завершает обслуживание отключившегося клиента.
                } // Закрывает проверку конца соединения.
                ChatPacket? packet; // Объявляет переменную для разобранного пакета клиента.
                try // Обрабатывает неверный JSON, не обрывая соединение сразу.
                { // Открывает попытку разбора пакета.
                    packet = JsonSerializer.Deserialize<ChatPacket>(frame); // Преобразует JSON кадра в типизированный пакет.
                } // Закрывает попытку разбора пакета.
                catch (JsonException) // Перехватывает синтаксически неверный JSON-пакет.
                { // Открывает обработку неверного JSON.
                    await connection.SendPacketAsync(new ChatPacket("error", "Некорректный JSON-пакет."), serverToken); // Отправляет ошибку, сохраняя соединение активным.
                    continue; // Переходит к чтению следующего кадра.
                } // Закрывает обработку неверного JSON.
                if (packet is null || packet.Type != "send" || packet.Data is null) // Проверяет, что получен пакет отправки с объектом данных.
                { // Открывает обработку неподдерживаемого пакета.
                    await connection.SendPacketAsync(new ChatPacket("error", "Ожидался пакет send с полем data."), serverToken); // Сообщает клиенту, какой пакет ожидает сервер.
                    continue; // Оставляет соединение открытым для следующих команд.
                } // Закрывает проверку типа пакета.
                SendMessageRequest? request; // Объявляет переменную для данных отправляемого сообщения.
                try // Обрабатывает ошибки структуры JSON-поля data.
                { // Открывает разбор данных сообщения.
                    request = packet.Data.Value.Deserialize<SendMessageRequest>(); // Преобразует поле data в DTO отправки сообщения.
                } // Закрывает разбор данных сообщения.
                catch (JsonException) // Перехватывает неверный JSON внутри поля data.
                { // Открывает обработку неверных данных сообщения.
                    await connection.SendPacketAsync(new ChatPacket("error", "Некорректные данные сообщения."), serverToken); // Возвращает ошибку формата без закрытия соединения.
                    continue; // Переходит к следующему пакету клиента.
                } // Закрывает обработку ошибки данных.
                if (request is null || string.IsNullOrWhiteSpace(request.Text)) // Проверяет наличие DTO и непустого текста сообщения.
                { // Открывает обработку пустого сообщения.
                    await connection.SendPacketAsync(new ChatPacket("error", "Текст сообщения обязателен."), serverToken); // Отправляет клиенту ошибку пустого текста.
                    continue; // Сохраняет соединение и ждёт следующую команду.
                } // Закрывает проверку пустого сообщения.
                if (!rateLimiter.TryAcquire(connection.UserId)) // Проверяет, не превысил ли пользователь лимит в пять сообщений за секунду.
                { // Начинает обработку превышения лимита.
                    await connection.SendPacketAsync(new ChatPacket("error", "Не больше 5 сообщений в секунду."), serverToken); // Отправляет ошибку, не закрывая TCP-соединение.
                    continue; // Переходит к следующему пакету того же клиента.
                } // Завершает проверку лимита.
                try // Обрабатывает сохранение и доставку сообщения отдельно от всего TCP-подключения.
                { // Начинает обработку одного корректного пакета отправки.
                    MessageDto savedMessage; // Объявляет переменную для сообщения после сохранения в базе.
                    await using (var scope = scopeFactory.CreateAsyncScope()) // Создаёт отдельную область зависимостей для одной операции отправки.
                    { // Начинает область сервиса сообщений.
                        var messageService = scope.ServiceProvider.GetRequiredService<MessageService>(); // Получает бизнес-сервис отправки и сохранения сообщений.
                        savedMessage = await messageService.SendAsync(connection.UserId, request.RecipientId, request.Text, serverToken); // Проверяет данные и сохраняет сообщение в базе.
                    } // Освобождает область сервиса после операции сохранения.
                    var messagePacket = new ChatPacket("message", Data: System.Text.Json.JsonSerializer.SerializeToElement(savedMessage)); // Создаёт пакет с сохранённым сообщением и данными из базы.
                    if (savedMessage.RecipientId is null) // Проверяет, предназначено ли сообщение общему чату.
                    { // Начинает рассылку общего сообщения.
                        await connections.BroadcastCommonAsync(messagePacket, serverToken); // Отправляет сообщение всем TCP-клиентам.
                    } // Завершает рассылку общего сообщения.
                    else // Обрабатывает сообщение, адресованное одному пользователю.
                    { // Начинает рассылку личного сообщения.
                        await connections.BroadcastPrivateAsync(savedMessage.SenderId, savedMessage.RecipientId.Value, messagePacket, serverToken); // Отправляет личное сообщение отправителю и адресату.
                    } // Завершает рассылку личного сообщения.
                } // Завершает обработку одного пакета отправки.
                catch (ApiException exception) // Перехватывает ошибку валидации сообщения или получателя.
                { // Начинает отправку бизнес-ошибки TCP-клиенту.
                    await connection.SendPacketAsync(new ChatPacket("error", exception.Message), serverToken); // Сообщает ошибку и оставляет соединение открытым.
                } // Завершает обработку бизнес-ошибки.
            } // Закрывает цикл обработки команд клиента.
        } // Закрывает основной блок обслуживания клиента.
        catch (OperationCanceledException) when (serverToken.IsCancellationRequested) // Обрабатывает штатную отмену при остановке сервера.
        { // Открывает обработку штатной отмены.
        } // Закрывает обработку штатной отмены.
        catch (OperationCanceledException) // Обрабатывает истечение десятисекундного таймаута авторизации.
        { // Открывает обработку таймаута авторизации.
            logger.LogWarning("TCP-клиент {RemoteEndPoint} не прошёл авторизацию за 10 секунд", remoteEndPoint); // Записывает факт истечения таймаута в лог.
        } // Закрывает обработку таймаута.
        catch (Exception exception) when (exception is IOException or SocketException or JsonException or InvalidDataException) // Перехватывает ошибки сети, кадра и JSON конкретного клиента.
        { // Открывает обработку ошибки отдельного клиента.
            logger.LogWarning(exception, "TCP-соединение с {RemoteEndPoint} завершилось с ошибкой", remoteEndPoint); // Записывает ошибку клиента, не останавливая сервер.
        } // Закрывает обработку ошибки клиента.
        finally // Всегда удаляет и освобождает ресурсы TCP-клиента.
        { // Открывает завершающую очистку.
            if (connection is not null) // Проверяет, было ли создано авторизованное соединение.
            { // Открывает очистку авторизованного соединения.
                connections.Remove(connection); // Удаляет соединение из реестра рассылки.
                await connection.DisposeAsync(); // Закрывает сетевой поток, сокет и блокировку записи.
            } // Закрывает очистку авторизованного соединения.
            else // Обрабатывает клиента, который не дошёл до авторизации.
            { // Открывает очистку неавторизованного клиента.
                client.Dispose(); // Закрывает неавторизованный TCP-сокет.
            } // Закрывает очистку неавторизованного клиента.
            logger.LogInformation("TCP-клиент отключился: {RemoteEndPoint}", remoteEndPoint); // Записывает отключение клиента независимо от причины.
        } // Закрывает завершающую очистку.
    } // Закрывает метод обслуживания одного клиента.
    private static async Task SendUnauthenticatedAsync(TcpClient client, ChatPacket packet, CancellationToken cancellationToken) // Отправляет кадр отказа до создания авторизованного соединения.
    { // Открывает тело отправки отказа.
        var json = System.Text.Json.JsonSerializer.Serialize(packet); // Сериализует отказ в JSON.
        await FrameIO.WriteFrameAsync(client.GetStream(), json, cancellationToken); // Отправляет JSON как кадр TCP-протокола.
    } // Закрывает метод отправки отказа.
} // Закрывает класс TCP-сервера.