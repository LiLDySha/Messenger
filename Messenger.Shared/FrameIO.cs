using System.Buffers.Binary; // Подключает преобразование чисел в формат big-endian и обратно.
using System.Text; // Подключает преобразование строк в UTF-8 и обратно.
namespace Messenger.Shared; // Помещает класс в пространство имён общей библиотеки.

public static class FrameIO // Объявляет методы чтения и записи TCP-кадров.
{ // Открывает тело класса FrameIO.
    public const int MaxFrameBytes = 64 * 1024; // Ограничивает размер тела кадра значением 64 КиБ.
    private static readonly UTF8Encoding StrictUtf8 = new(false, true); // Создаёт UTF-8-кодировщик, который сообщает об ошибках некорректного текста.
    public static async Task WriteFrameAsync(Stream stream, string text, CancellationToken cancellationToken = default) // Объявляет запись кадра с необязательной отменой операции.
    { // Открывает тело метода записи кадра.
        ArgumentNullException.ThrowIfNull(stream); // Останавливает вызов, если поток не задан.
        ArgumentNullException.ThrowIfNull(text); // Останавливает вызов, если текст кадра не задан.
        var body = StrictUtf8.GetBytes(text); // Кодирует текст кадра в байты UTF-8.
        if (body.Length > MaxFrameBytes) // Проверяет, не превышает ли тело кадра установленный лимит.
        { // Открывает ветку слишком большого кадра.
            throw new InvalidDataException($"Размер кадра превышает {MaxFrameBytes} байт."); // Запрещает отправку кадра больше установленного размера.
        } // Закрывает ветку проверки размера кадра.
        var header = new byte[sizeof(int)]; // Создаёт четырёхбайтовый заголовок длины.
        BinaryPrimitives.WriteInt32BigEndian(header, body.Length); // Записывает размер тела в заголовок в формате big-endian.
        await stream.WriteAsync(header, cancellationToken); // Асинхронно записывает заголовок с возможностью отмены.
        await stream.WriteAsync(body, cancellationToken); // Асинхронно записывает тело кадра с возможностью отмены.
        await stream.FlushAsync(cancellationToken); // Сбрасывает буфер потока с возможностью отмены.
    } // Закрывает метод записи кадра.
    public static async Task<string?> ReadFrameAsync(Stream stream, CancellationToken cancellationToken = default) // Объявляет чтение кадра с возможностью отменить ожидание.
    { // Открывает тело метода чтения кадра.
        ArgumentNullException.ThrowIfNull(stream); // Останавливает вызов, если поток не задан.
        var header = new byte[sizeof(int)]; // Создаёт буфер для четырёхбайтового заголовка.
        var hasHeader = await ReadExactlyAsync(stream, header, true, cancellationToken); // Читает заголовок полностью либо определяет закрытие между кадрами.
        if (!hasHeader) // Проверяет, закрылось ли соединение до начала следующего кадра.
        { // Открывает ветку закрытия между кадрами.
            return null; // Возвращает null при штатном закрытии между кадрами.
        } // Закрывает ветку штатного закрытия.
        var bodyLength = BinaryPrimitives.ReadInt32BigEndian(header); // Читает длину тела из заголовка в big-endian.
        if (bodyLength < 0 || bodyLength > MaxFrameBytes) // Проверяет корректность и допустимый размер кадра.
        { // Открывает ветку некорректной длины.
            throw new InvalidDataException($"Недопустимый размер кадра: {bodyLength}."); // Сообщает об ошибочном или чрезмерном размере кадра.
        } // Закрывает проверку длины.
        var body = new byte[bodyLength]; // Создаёт буфер для тела кадра.
        await ReadExactlyAsync(stream, body, false, cancellationToken); // Читает тело кадра полностью или сообщает о преждевременном закрытии.
        return StrictUtf8.GetString(body); // Декодирует тело из UTF-8 и возвращает строку.
    } // Закрывает метод чтения кадра.
    private static async Task<bool> ReadExactlyAsync(Stream stream, Memory<byte> buffer, bool allowCleanEof, CancellationToken cancellationToken) // Объявляет чтение всех байт буфера с обработкой конца потока.
    { // Открывает тело вспомогательного метода чтения.
        var offset = 0; // Хранит количество уже прочитанных байт.
        while (offset < buffer.Length) // Повторяет чтение, пока буфер не заполнен полностью.
        { // Открывает цикл чтения очередной части.
            var bytesRead = await stream.ReadAsync(buffer[offset..], cancellationToken); // Читает следующую часть данных с возможностью отмены.
            if (bytesRead == 0) // Проверяет, закончился ли поток.
            { // Открывает обработку конца потока.
                if (offset == 0 && allowCleanEof) // Проверяет, закрыто ли соединение до начала нового кадра.
                { // Открывает ветку штатного закрытия между кадрами.
                    return false; // Возвращает признак чистого завершения потока.
                } // Закрывает ветку штатного закрытия.
                throw new EndOfStreamException("Соединение закрылось внутри кадра."); // Сообщает, что заголовок или тело пришли не полностью.
            } // Закрывает обработку конца потока.
            offset += bytesRead; // Учитывает число байт, прочитанных в текущем шаге.
        } // Закрывает цикл чтения до заполнения буфера.
        return true; // Сообщает, что весь буфер прочитан.
    } // Закрывает вспомогательный метод чтения.
} // Закрывает класс FrameIO.