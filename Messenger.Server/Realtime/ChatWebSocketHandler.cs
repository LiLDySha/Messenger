using System.Net.WebSockets; // Подключает типы WebSocket и состояния соединения.
using System.Text; // Подключает сборку полученных байтов в UTF-8-строку.
using System.Text.Json; // Подключает разбор JSON-пакетов браузера.
using Microsoft.EntityFrameworkCore; // Подключает фабрику EF-контекста для создания областей сервисов.
using Messenger.Server.Services; // Подключает сервис авторизации, сервис сообщений и ApiException.
using Messenger.Shared; // Подключает ограничение размера кадра.
using Messenger.Shared.Contracts; // Подключает общие DTO и формат пакетов.
namespace Messenger.Server.Realtime; // Помещает обработчик WebSocket в пространство имён реального времени.

public sealed class ChatWebSocketHandler(IServiceScopeFactory scopeFactory, WebSocketConnectionManager connections, MessageRateLimiter rateLimiter, ILogger<ChatWebSocketHandler> logger) // Создаёт WebSocket-обработчик с общим лимитером сообщений.
{ // Открывает тело WebSocket-обработчика.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web); // Настраивает разбор JSON с camelCase-именами, используемыми браузером.
    private readonly IServiceScopeFactory scopeFactory = scopeFactory; // Сохраняет фабрику областей зависимостей для сервисов запросов.
    private readonly WebSocketConnectionManager connections = connections; // Сохраняет общий реестр браузерных соединений.
    private readonly ILogger<ChatWebSocketHandler> logger = logger; // Сохраняет логгер для событий WebSocket-подключений.
    private readonly MessageRateLimiter rateLimiter = rateLimiter; // Сохраняет общий лимитер для браузерных клиентов.
    public async Task HandleAsync(HttpContext context) // Обрабатывает одно WebSocket-подключение от браузера.
    { // Открывает метод обработки подключения.
        if (!context.WebSockets.IsWebSocketRequest) // Проверяет, запросил ли браузер именно WebSocket-соединение.
        { // Открывает отказ для обычного HTTP-запроса.
            context.Response.StatusCode = StatusCodes.Status400BadRequest; // Устанавливает HTTP 400 для запроса не через WebSocket.
            await context.Response.WriteAsync("WebSocket connection required."); // Объясняет, что этот адрес предназначен для WebSocket.
            return; // Завершает обработку неподходящего запроса.
        } // Закрывает проверку WebSocket-запроса.
        using var socket = await context.WebSockets.AcceptWebSocketAsync(); // Принимает WebSocket-соединение браузера.
        WebSocketClientConnection? connection = null; // Подготавливает ссылку для очистки соединения после авторизации.
        var remoteAddress = context.Connection.RemoteIpAddress?.ToString() ?? "неизвестный адрес"; // Получает IP-адрес браузера для журнала.
        try // Изолирует ошибки одного браузерного подключения.
        { // Открывает основной блок обработки клиента.
            using var authTimeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted); // Создаёт токен отмены чтения первого пакета при закрытии запроса.
            authTimeout.CancelAfter(TimeSpan.FromSeconds(10)); // Ограничивает ожидание авторизации десятью секундами.
            var firstText = await ReceiveTextAsync(socket, authTimeout.Token); // Читает первый полный текстовый пакет с таймаутом авторизации.
            if (firstText is null) // Проверяет, закрылось ли соединение до отправки пакета авторизации.
            { // Открывает ветку пустого соединения.
                return; // Завершает обработку неавторизованного клиента.
            } // Закрывает проверку первого пакета.
            var authPacket = JsonSerializer.Deserialize<ChatPacket>(firstText, JsonOptions); // Разбирает первый JSON-пакет с учётом camelCase.
            if (authPacket is null || authPacket.Type != "auth" || string.IsNullOrWhiteSpace(authPacket.Text)) // Проверяет, что первым пакетом пришёл auth с токеном в поле text.
            { // Открывает отказ при неверном формате авторизации.
                await SendUnauthenticatedAsync(socket, new ChatPacket("auth_error", "Первым пакетом должен быть auth с токеном."), context.RequestAborted); // Отправляет клиенту объяснение требования к первому пакету.
                return; // Закрывает соединение, не допуская неавторизованный запрос.
            } // Закрывает проверку формата авторизации.
            UserDto? user; // Объявляет переменную для пользователя после проверки токена.
            await using (var scope = scopeFactory.CreateAsyncScope()) // Создаёт отдельную область зависимостей для проверки токена.
            { // Открывает область авторизации.
                var authService = scope.ServiceProvider.GetRequiredService<AuthService>(); // Получает сервис проверки токена.
                user = await authService.ValidateTokenUserAsync(authPacket.Text, context.RequestAborted); // Проверяет токен и получает публичные данные пользователя.
            } // Освобождает область зависимостей после проверки.
            if (user is null) // Проверяет, действительна ли пользовательская сессия.
            { // Открывает отказ для неверного токена.
                logger.LogWarning("WebSocket: токен отклонён для клиента {RemoteAddress}", remoteAddress); // Записывает отказ авторизации, не раскрывая сам токен.
                await SendUnauthenticatedAsync(socket, new ChatPacket("auth_error", "Токен недействителен или истёк."), context.RequestAborted); // Возвращает браузеру сообщение о недействительном токене.
                return; // Не добавляет неавторизованное соединение в чат.
            } // Закрывает проверку действительности токена.
            connection = new WebSocketClientConnection(socket, user.Id); // Создаёт соединение с привязкой к ID авторизованного пользователя.
            connections.Add(connection); // Добавляет браузер в реестр активных WebSocket-клиентов.
            var userData = JsonSerializer.SerializeToElement(user, JsonOptions); // Преобразует сведения пользователя в JSON-данные ответа.
            await SendPacketAsync(connection, new ChatPacket("auth_ok", Data: userData), context.RequestAborted); // Подтверждает авторизацию и передаёт сведения пользователя.
            logger.LogInformation("WebSocket-пользователь {UserName} подключился с {RemoteAddress}", user.UserName, remoteAddress); // Записывает успешное подключение в журнал.
            while (socket.State == WebSocketState.Open && !context.RequestAborted.IsCancellationRequested) // Читает пакеты, пока соединение активно.
            { // Открывает цикл чтения команд.
                var text = await ReceiveTextAsync(socket, context.RequestAborted); // Читает следующий полный текстовый пакет клиента.
                if (text is null) // Проверяет, закрыл ли клиент соединение.
                { // Открывает ветку закрытого соединения.
                    break; // Завершает цикл обслуживания клиента.
                } // Закрывает проверку закрытия соединения.
                await HandlePacketAsync(connection, text, context.RequestAborted); // Проверяет и обрабатывает команду браузера.
            } // Закрывает цикл чтения команд.
        } // Закрывает основной блок обработки подключения.
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) // Обрабатывает штатное закрытие страницы или отмену запроса.
        { // Открывает обработку штатной отмены.
        } // Закрывает обработку штатной отмены.
        catch (OperationCanceledException) // Обрабатывает таймаут ожидания первого пакета авторизации.
        { // Открывает обработку таймаута авторизации.
            logger.LogWarning("WebSocket-клиент {RemoteAddress} не авторизовался за 10 секунд", remoteAddress); // Записывает таймаут без раскрытия токенов.
        } // Закрывает обработку таймаута.
        catch (WebSocketException exception) // Перехватывает сетевую ошибку браузерного соединения.
        { // Открывает обработку WebSocket-ошибки.
            logger.LogInformation(exception, "WebSocket-клиент {RemoteAddress} отключился", remoteAddress); // Записывает отключение клиента, не останавливая сервер.
        } // Закрывает обработку WebSocket-ошибки.
        finally // Гарантирует удаление и освобождение соединения.
        { // Открывает завершающую очистку.
            if (connection is not null) // Проверяет, успел ли клиент пройти авторизацию.
            { // Открывает очистку авторизованного клиента.
                connections.Remove(connection); // Удаляет соединение из реестра рассылки.
                await connection.DisposeAsync(); // Освобождает блокировку отправки соединения.
                logger.LogInformation("WebSocket-пользователь {UserId} отключился", connection.UserId); // Записывает завершение подключения пользователя.
            } // Закрывает очистку авторизованного клиента.
            if (socket.State == WebSocketState.Open || socket.State == WebSocketState.CloseReceived) // Проверяет, нужно ли завершить WebSocket закрытием со стороны сервера.
            { // Открывает штатное закрытие WebSocket.
                try // Защищает очистку от повторной сетевой ошибки.
                { // Открывает попытку штатного закрытия.
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Connection closed.", CancellationToken.None); // Отправляет браузеру сигнал штатного закрытия.
                } // Закрывает попытку штатного закрытия.
                catch (WebSocketException) // Перехватывает ситуацию, когда удалённый клиент уже закрыл сокет.
                { // Открывает обработку ошибки закрытия.
                } // Закрывает обработку ошибки закрытия.
            } // Закрывает проверку состояния сокета.
        } // Закрывает завершающую очистку.
    } // Закрывает обработчик WebSocket-подключения.
    private async Task HandlePacketAsync(WebSocketClientConnection connection, string text, CancellationToken cancellationToken) // Разбирает и выполняет один пакет браузера.
    { // Открывает обработчик пакета.
        ChatPacket? packet; // Объявляет переменную для разобранного пакета.
        try // Перехватывает некорректный JSON отдельно, не закрывая соединение.
        { // Открывает попытку разбора JSON.
            packet = JsonSerializer.Deserialize<ChatPacket>(text, JsonOptions); // Преобразует JSON браузера в пакет чата.
        } // Закрывает попытку разбора.
        catch (JsonException) // Перехватывает синтаксическую ошибку JSON.
        { // Открывает обработку неверного JSON.
            await SendPacketAsync(connection, new ChatPacket("error", "Некорректный JSON-пакет."), cancellationToken); // Отправляет ошибку и оставляет соединение активным.
            return; // Завершает обработку этого пакета.
        } // Закрывает обработку ошибки JSON.
        if (packet is not null && packet.Type == "typing" && packet.Data is not null) // Проверяет пакет индикатора набора текста.
        { // Начинает обработку индикатора набора.
            TypingRequest? typing; // Объявляет переменную для разобранного запроса индикатора.
            try // Защищает обработчик от некорректных данных в пакете.
            { // Открывает блок разбора данных индикатора.
                typing = packet.Data.Value.Deserialize<TypingRequest>(JsonOptions); // Преобразует JSON-поле data в DTO индикатора.
            } // Закрывает блок разбора данных.
            catch (JsonException) // Перехватывает некорректное содержимое поля data.
            { // Открывает обработку ошибки формата.
                await SendPacketAsync(connection, new ChatPacket("error", "Некорректные данные индикатора набора."), cancellationToken); // Отправляет ошибку, не разрывая WebSocket.
                return; // Завершает обработку некорректного пакета.
            } // Закрывает обработку ошибки формата.
            if (typing is null || typing.RecipientId is <= 0) // Проверяет, что DTO корректен, а заданный адресат имеет положительный ID.
            { // Открывает обработку неверного адресата.
                await SendPacketAsync(connection, new ChatPacket("error", "Некорректный адресат индикатора набора."), cancellationToken); // Сообщает клиенту, что адресат задан неверно.
                return; // Завершает обработку некорректного адресата.
            } // Закрывает проверку DTO.
            var typingData = JsonSerializer.SerializeToElement(new { userId = connection.UserId, recipientId = typing.RecipientId, isTyping = typing.IsTyping }, JsonOptions); // Формирует событие с автором, адресатом и состоянием набора.
            var typingPacket = new ChatPacket("typing", Data: typingData); // Создаёт WebSocket-пакет индикатора набора.
            if (typing.RecipientId is null) // Проверяет, относится ли индикатор к общему чату.
            { // Открывает ветку общего чата.
                await connections.BroadcastAsync(typingPacket, cancellationToken); // Рассылает событие всем WebSocket-клиентам.
            } // Закрывает ветку общего чата.
            else // Обрабатывает индикатор личного диалога.
            { // Открывает ветку личного диалога.
                await connections.SendToUsersAsync(new[] { connection.UserId, typing.RecipientId.Value }, typingPacket, cancellationToken); // Отправляет событие отправителю и выбранному собеседнику.
            } // Закрывает ветку личного диалога.
            return; // Завершает обработку пакета набора, не считая его сообщением.
        } // Завершает обработку индикатора набора.
        if (packet is null || packet.Type != "send" || packet.Data is null) // Проверяет тип команды и наличие объекта data.
        { // Открывает обработку неподдерживаемого пакета.
            await SendPacketAsync(connection, new ChatPacket("error", "Ожидался пакет send с полем data."), cancellationToken); // Объясняет клиенту ожидаемый формат команды.
            return; // Игнорирует пакет, не закрывая WebSocket.
        } // Закрывает проверку типа команды.
        SendMessageRequest? request; // Объявляет переменную для DTO отправки сообщения.
        try // Перехватывает ошибочную структуру JSON внутри data.
        { // Открывает попытку разбора данных сообщения.
            request = packet.Data.Value.Deserialize<SendMessageRequest>(JsonOptions); // Преобразует объект data в DTO сообщения.
        } // Закрывает попытку разбора данных.
        catch (JsonException) // Перехватывает ошибку десериализации полей сообщения.
        { // Открывает обработку неверных данных сообщения.
            await SendPacketAsync(connection, new ChatPacket("error", "Некорректные данные сообщения."), cancellationToken); // Возвращает клиенту ошибку формата данных.
            return; // Завершает обработку пакета с неверными данными.
        } // Закрывает обработку ошибки данных.
        if (request is null || string.IsNullOrWhiteSpace(request.Text)) // Проверяет, что DTO существует и текст не пустой.
        { // Открывает обработку пустого сообщения.
            await SendPacketAsync(connection, new ChatPacket("error", "Текст сообщения обязателен."), cancellationToken); // Возвращает понятную ошибку для пустого текста.
            return; // Завершает обработку пустого сообщения.
        } // Закрывает проверку текста.
        if (!rateLimiter.TryAcquire(connection.UserId)) // Проверяет, не отправил ли пользователь уже пять сообщений за последнюю секунду.
        { // Начинает обработку превышения лимита.
            await SendPacketAsync(connection, new ChatPacket("error", "Не больше 5 сообщений в секунду."), cancellationToken); // Отправляет браузеру пояснение о лимите.
            return; // Завершает обработку текущего пакета, не закрывая WebSocket.
        } // Завершает проверку лимита.
        try // Обрабатывает бизнес-ошибки сохранения и проверки адресата.
        { // Открывает блок сохранения и доставки сообщения.
            MessageDto savedMessage; // Объявляет переменную для сообщения после сохранения в базе.
            await using (var scope = scopeFactory.CreateAsyncScope()) // Создаёт отдельную область сервисов на операцию отправки.
            { // Открывает область сервиса сообщений.
                var messageService = scope.ServiceProvider.GetRequiredService<MessageService>(); // Получает сервис бизнес-логики сообщений.
                savedMessage = await messageService.SendAsync(connection.UserId, request.RecipientId, request.Text, cancellationToken); // Проверяет адресата и сохраняет сообщение в SQLite.
            } // Освобождает область сервиса после сохранения.
            var messageData = JsonSerializer.SerializeToElement(savedMessage, JsonOptions); // Преобразует сохранённое сообщение в JSON-данные пакета.
            var outgoing = new ChatPacket("message", Data: messageData); // Создаёт пакет с ID, автором, адресатом и временем из базы.
            if (savedMessage.RecipientId is null) // Проверяет, предназначено ли сообщение общему чату.
            { // Открывает доставку общего сообщения.
                await connections.BroadcastAsync(outgoing, cancellationToken); // Рассылает сообщение всем подключённым браузерам.
            } // Закрывает доставку общего сообщения.
            else // Обрабатывает личное сообщение.
            { // Открывает адресную доставку.
                await connections.SendToUsersAsync(new[] { savedMessage.SenderId, savedMessage.RecipientId.Value }, outgoing, cancellationToken); // Доставляет сообщение устройствам отправителя и получателя.
            } // Закрывает адресную доставку.
        } // Закрывает блок сохранения и доставки.
        catch (ApiException exception) // Перехватывает ожидаемую ошибку бизнес-логики сообщения.
        { // Открывает обработку бизнес-ошибки.
            await SendPacketAsync(connection, new ChatPacket("error", exception.Message), cancellationToken); // Возвращает текст ошибки отправителю без закрытия соединения.
        } // Закрывает обработку бизнес-ошибки.
    } // Закрывает обработчик пакета.
    private static async Task<string?> ReceiveTextAsync(WebSocket socket, CancellationToken cancellationToken) // Собирает полное текстовое сообщение из одного или нескольких WebSocket-фрагментов.
    { // Открывает метод чтения текста.
        var buffer = new byte[4096]; // Создаёт временный буфер для чтения частей WebSocket-сообщения.
        using var stream = new MemoryStream(); // Создаёт поток для сборки полного сообщения.
        WebSocketReceiveResult result; // Хранит результат чтения очередного фрагмента.
        do // Читает фрагменты до конца текущего сообщения.
        { // Открывает тело цикла чтения.
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken); // Читает очередной фрагмент или сигнал закрытия.
            if (result.MessageType == WebSocketMessageType.Close) // Проверяет, начал ли клиент закрывать соединение.
            { // Открывает обработку закрытия клиента.
                return null; // Сообщает вызывающему методу, что клиент отключился.
            } // Закрывает проверку закрытия.
            if (result.MessageType != WebSocketMessageType.Text) // Проверяет, что клиент прислал текст, а не двоичные данные.
            { // Открывает обработку неподдерживаемого типа сообщения.
                throw new WebSocketException("Поддерживаются только текстовые WebSocket-сообщения."); // Завершает обработку соединения с неподдерживаемым типом.
            } // Закрывает проверку типа.
            await stream.WriteAsync(buffer.AsMemory(0, result.Count), cancellationToken); // Добавляет полученный фрагмент в полное сообщение.
            if (stream.Length > FrameIO.MaxFrameBytes) // Ограничивает размер одного сообщения 64 КиБ.
            { // Открывает обработку чрезмерно большого пакета.
                throw new WebSocketException("WebSocket-сообщение превышает допустимый размер."); // Отклоняет пакет, превышающий лимит.
            } // Закрывает проверку размера.
        } // Закрывает тело чтения фрагментов.
        while (!result.EndOfMessage); // Продолжает, пока сервер не получил последний фрагмент сообщения.
        return Encoding.UTF8.GetString(stream.ToArray()); // Преобразует собранные байты в текст UTF-8.
    } // Закрывает метод чтения текста.
    private static async Task SendPacketAsync(WebSocketClientConnection connection, ChatPacket packet, CancellationToken cancellationToken) // Сериализует пакет и отправляет его конкретному клиенту.
    { // Открывает метод отправки пакета.
        var json = JsonSerializer.Serialize(packet, JsonOptions); // Сериализует пакет в JSON с camelCase-именами.
        await connection.SendAsync(json, cancellationToken); // Отправляет JSON по WebSocket с защитой от параллельной записи.
    } // Закрывает метод отправки пакета.
    private static async Task SendUnauthenticatedAsync(WebSocket socket, ChatPacket packet, CancellationToken cancellationToken) // Отправляет ошибку браузеру до добавления его в реестр.
    { // Открывает метод отказа в авторизации.
        var json = JsonSerializer.Serialize(packet, JsonOptions); // Сериализует пакет ошибки в веб-формате JSON.
        var bytes = Encoding.UTF8.GetBytes(json); // Кодирует ответ в UTF-8.
        await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancellationToken); // Отправляет ошибку как один текстовый пакет.
    } // Закрывает метод отказа.
} // Закрывает класс WebSocket-обработчика.