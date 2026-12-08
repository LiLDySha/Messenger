using System.Net; // Подключает IPAddress для прослушивания всех сетевых интерфейсов.
using System.Net.Sockets; // Подключает UDP-клиент для приёма и отправки датаграмм.
using System.Text; // Подключает кодирование и декодирование UTF-8.
using Microsoft.Extensions.Hosting; // Подключает базовый класс фоновой службы.
using Messenger.Server.Services; // Подключает обработчик heartbeat и статусов.
namespace Messenger.Server.Networking; // Помещает UDP-сервер в пространство имён сетевого слоя.

public sealed class UdpServer(IServiceScopeFactory scopeFactory, PresenceService presenceService, IConfiguration configuration, ILogger<UdpServer> logger) : BackgroundService // Объявляет фоновый UDP-сервер поиска и heartbeat.
{ // Открывает тело UDP-сервера.
    private const int UdpPort = 5082; // Задаёт UDP-порт для обнаружения сервера и heartbeat.
    private const int TcpPort = 5000; // Задаёт TCP-порт чата, который сервер сообщает клиентам при поиске.
    private readonly PresenceService presenceService = presenceService; // Сохраняет сервис обработки heartbeat.
    private readonly IConfiguration configuration = configuration; // Сохраняет конфигурацию для имени сервера.
    private readonly ILogger<UdpServer> logger = logger; // Сохраняет логгер UDP-сервера.
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) // Запускает приём UDP-пакетов и периодическую очистку одновременно.
    { // Открывает тело запуска UDP-сервера.
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, UdpPort)); // Привязывает UDP-сокет к выбранному порту на всех интерфейсах.
        logger.LogInformation("UDP-поиск и heartbeat слушают порт {Port}", UdpPort); // Записывает порт UDP-сервера в журнал.
        var receiveTask = ReceiveLoopAsync(udp, stoppingToken); // Запускает отдельный цикл приёма датаграмм.
        var cleanupTask = CleanupLoopAsync(stoppingToken); // Запускает отдельный цикл проверки heartbeat-таймаутов.
        await Task.WhenAll(receiveTask, cleanupTask); // Ожидает завершения обоих циклов при остановке сервера.
    } // Закрывает метод запуска UDP-сервера.
    private async Task ReceiveLoopAsync(UdpClient udp, CancellationToken cancellationToken) // Принимает датаграммы поиска, ALIVE и BYE.
    { // Открывает тело цикла приёма.
        while (!cancellationToken.IsCancellationRequested) // Продолжает приём до остановки приложения.
        { // Открывает цикл обработки датаграмм.
            UdpReceiveResult result; // Объявляет переменную для принятой датаграммы и адреса отправителя.
            try // Обрабатывает отмену ожидания при штатном завершении.
            { // Открывает попытку приёма датаграммы.
                result = await udp.ReceiveAsync(cancellationToken); // Асинхронно ожидает UDP-пакет с поддержкой отмены.
            } // Закрывает попытку приёма.
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) // Перехватывает штатную остановку ожидания UDP-пакета.
            { // Открывает обработку штатной отмены.
                break; // Завершает цикл приёма.
            } // Закрывает обработку штатной отмены.
            try // Изолирует ошибку одного пакета, чтобы сервер продолжал принимать следующие.
            { // Открывает обработку принятой датаграммы.
                await HandleDatagramAsync(udp, result, cancellationToken); // Обрабатывает содержимое пакета и при необходимости отвечает.
            } // Закрывает обработку принятой датаграммы.
            catch (Exception exception) when (exception is SocketException or IOException or OperationCanceledException) // Перехватывает сетевые ошибки и отмену во время обработки пакета.
            { // Открывает обработку сетевой ошибки.
                logger.LogWarning(exception, "Не удалось обработать UDP-датаграмму"); // Записывает ошибку пакета, не завершая UDP-службу.
            } // Закрывает обработку сетевой ошибки.
        } // Закрывает цикл приёма датаграмм.
    } // Закрывает метод приёма.
    private async Task HandleDatagramAsync(UdpClient udp, UdpReceiveResult result, CancellationToken cancellationToken) // Обрабатывает одну UDP-датаграмму по её содержимому.
    { // Открывает тело обработчика датаграммы.
        var text = Encoding.UTF8.GetString(result.Buffer); // Преобразует байты датаграммы в текст UTF-8.
        if (text == "DISCOVER") // Проверяет запрос поиска сервера.
        { // Открывает обработку запроса поиска.
            var serverName = configuration["Messenger:ServerName"] ?? "Messenger"; // Получает имя сервера из настроек или задаёт имя по умолчанию.
            var response = Encoding.UTF8.GetBytes($"HERE|{serverName}|{TcpPort}"); // Формирует ответ с именем сервера и TCP-портом.
            await udp.SendAsync(response, result.RemoteEndPoint, cancellationToken); // Отправляет ответ непосредственно адресу отправителя запроса.
            logger.LogInformation("Ответ DISCOVER отправлен {RemoteEndPoint}", result.RemoteEndPoint); // Записывает успешный ответ на запрос поиска.
            return; // Завершает обработку запроса поиска.
        } // Закрывает обработку запроса поиска.
        if (text.StartsWith("ALIVE|", StringComparison.Ordinal)) // Проверяет пакет heartbeat, содержащий токен.
        { // Открывает обработку heartbeat.
            var token = text["ALIVE|".Length..]; // Извлекает токен после префикса ALIVE.
            var accepted = await presenceService.MarkAliveAsync(token, cancellationToken); // Проверяет токен и обновляет время активности пользователя.
            if (!accepted) // Проверяет, был ли heartbeat отклонён из-за недействительного токена.
            { // Открывает обработку недействительного heartbeat.
                logger.LogWarning("Отклонён heartbeat с недействительным токеном от {RemoteEndPoint}", result.RemoteEndPoint); // Записывает отказ, не выводя сам токен в лог.
            } // Закрывает обработку недействительного heartbeat.
            return; // Завершает обработку heartbeat.
        } // Закрывает проверку heartbeat.
        if (text.StartsWith("BYE|", StringComparison.Ordinal)) // Проверяет пакет штатного выхода пользователя.
        { // Открывает обработку пакета выхода.
            var token = text["BYE|".Length..]; // Извлекает токен после префикса BYE.
            await presenceService.MarkByeAsync(token, cancellationToken); // Удаляет сессию из списка онлайн и рассылает статус при необходимости.
            return; // Завершает обработку пакета выхода.
        } // Закрывает проверку пакета выхода.
        logger.LogDebug("Игнорируется неизвестная UDP-датаграмма от {RemoteEndPoint}", result.RemoteEndPoint); // Игнорирует неподдерживаемый пакет и записывает его адрес на уровне отладки.
    } // Закрывает обработчик датаграммы.
    private async Task CleanupLoopAsync(CancellationToken cancellationToken) // Проверяет каждую секунду, не истекли ли heartbeat-подключения.
    { // Открывает тело цикла очистки.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1)); // Создаёт таймер, который срабатывает раз в секунду.
        while (await timer.WaitForNextTickAsync(cancellationToken)) // Выполняет проверку после каждого срабатывания таймера.
        { // Открывает обработку одного срабатывания таймера.
            await presenceService.ExpireInactiveAsync(cancellationToken); // Отключает сессии без heartbeat дольше шести секунд.
        } // Закрывает цикл проверки таймаутов.
    } // Закрывает цикл очистки.
} // Закрывает класс UDP-сервера.