using System.Net; // Подключает IPAddress для прослушивания всех сетевых интерфейсов.
using System.Net.Sockets; // Подключает TCP listener и клиентские сокеты.
using System.Text; // Подключает UTF-8 для чтения и записи текстовых строк.
using Microsoft.Extensions.Hosting; // Подключает базовый класс фоновой службы ASP.NET Core.
namespace Messenger.Server.Networking; // Помещает эхо-сервер в пространство имён сетевого слоя.

public sealed class EchoServer(ILogger<EchoServer> logger) : BackgroundService // Объявляет TCP-эхо-сервер как фоновую службу.
{ // Открывает тело класса EchoServer.
    private const int Port = 5001; // Задаёт TCP-порт эхо-сервера.
    private readonly ILogger<EchoServer> logger = logger; // Сохраняет логгер для событий подключений и ошибок.
    private TcpListener? listener; // Хранит listener, чтобы остановить его при завершении приложения.
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) // Запускает цикл приёма клиентов до остановки приложения.
    { // Открывает тело фонового цикла.
        listener = new TcpListener(IPAddress.Any, Port); // Создаёт TCP listener на всех сетевых интерфейсах.
        listener.Start(); // Начинает принимать входящие подключения.
        logger.LogInformation("TCP-эхо-сервер слушает порт {Port}", Port); // Записывает порт эхо-сервера в журнал.
        try // Обрабатывает штатную остановку сервера.
        { // Открывает блок приёма клиентов.
            while (!stoppingToken.IsCancellationRequested) // Продолжает принимать клиентов, пока приложение работает.
            { // Открывает цикл приёма одного клиента.
                var client = await listener.AcceptTcpClientAsync(stoppingToken); // Асинхронно принимает нового клиента.
                _ = HandleClientAsync(client, stoppingToken); // Запускает отдельную задачу для клиента, не блокируя приём следующих.
            } // Закрывает цикл приёма клиентов.
        } // Закрывает блок приёма клиентов.
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) // Обрабатывает штатную отмену при завершении приложения.
        { // Открывает обработку штатной остановки.
        } // Закрывает обработку штатной остановки.
        catch (SocketException exception) when (stoppingToken.IsCancellationRequested) // Обрабатывает закрытие listener при остановке.
        { // Открывает обработку ошибки штатного закрытия.
            logger.LogDebug(exception, "Эхо-listener остановлен"); // Записывает техническое событие на уровне отладки.
        } // Закрывает обработку ошибки остановки.
        finally // Останавливает listener при любом завершении цикла.
        { // Открывает завершающую очистку.
            listener.Stop(); // Закрывает сокет прослушивания и освобождает порт.
        } // Закрывает завершающую очистку.
    } // Закрывает фоновый цикл эхо-сервера.
    public override Task StopAsync(CancellationToken cancellationToken) // Останавливает ожидание новых подключений при завершении хоста.
    { // Открывает метод остановки.
        listener?.Stop(); // Прерывает ожидание клиента, если listener уже запущен.
        return base.StopAsync(cancellationToken); // Передаёт запрос штатной остановки базовой службе.
    } // Закрывает метод остановки.
    private async Task HandleClientAsync(TcpClient client, CancellationToken stoppingToken) // Обслуживает одного TCP-клиента независимо от остальных.
    { // Открывает тело обработчика клиента.
        var remoteEndPoint = client.Client.RemoteEndPoint?.ToString() ?? "неизвестный адрес"; // Получает удалённый адрес клиента для журнала.
        logger.LogInformation("Эхо-клиент подключился: {RemoteEndPoint}", remoteEndPoint); // Записывает адрес подключившегося клиента.
        try // Обрабатывает ошибки отдельного клиентского соединения.
        { // Открывает блок обмена строками.
            using var stream = client.GetStream(); // Получает сетевой поток TCP-клиента.
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true), false, 1024, true); // Создаёт UTF-8-читатель строк и оставляет поток открытым до закрытия клиента.
            using var writer = new StreamWriter(stream, new UTF8Encoding(false, true), 1024, true) { AutoFlush = true }; // Создаёт UTF-8-писатель и отправляет каждую строку сразу.
            while (!stoppingToken.IsCancellationRequested) // Продолжает обмен, пока сервер не останавливается.
            { // Открывает цикл чтения строк.
                var line = await reader.ReadLineAsync(stoppingToken); // Асинхронно читает одну строку или замечает отключение клиента.
                if (line is null) // Проверяет, завершил ли клиент поток или закрыл соединение.
                { // Открывает обработку отключения клиента.
                    break; // Завершает обслуживание этого клиента.
                } // Закрывает проверку отключения.
                await writer.WriteLineAsync($"echo: {line}"); // Отправляет клиенту строку с префиксом echo.
            } // Закрывает цикл обмена строками.
        } // Закрывает блок обмена.
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) // Обрабатывает штатную остановку сервера во время чтения.
        { // Открывает обработку отмены.
        } // Закрывает обработку отмены.
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException) // Перехватывает сетевые ошибки и закрытие отдельного клиента.
        { // Открывает обработку сетевой ошибки.
            logger.LogDebug(exception, "Эхо-клиент {RemoteEndPoint} отключился с сетевой ошибкой", remoteEndPoint); // Записывает сетевую ошибку клиента, не останавливая сервер.
        } // Закрывает обработку сетевой ошибки.
        finally // Освобождает клиентский сокет и записывает отключение.
        { // Открывает завершающую очистку.
            client.Dispose(); // Закрывает TCP-сокет клиента.
            logger.LogInformation("Эхо-клиент отключился: {RemoteEndPoint}", remoteEndPoint); // Записывает отключение клиента.
        } // Закрывает завершающую очистку.
    } // Закрывает обработчик клиента.
} // Закрывает класс EchoServer.