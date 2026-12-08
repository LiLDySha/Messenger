export function startPresence(token) { // Запускает heartbeat и возвращает функцию его штатной остановки.
    let stopped = false; // Запоминает, остановлен ли heartbeat.
    let stopPromise = null; // Хранит единственный запрос штатного выхода, чтобы не отправлять его повторно.
    const sendAlive = async () => { // Объявляет отправку одного heartbeat-запроса.
        if (stopped) return; // Не отправляет heartbeat после остановки.
        try { // Обрабатывает временную недоступность сервера.
            const response = await fetch("/api/presence/alive", { method: "POST", headers: { Authorization: `Bearer ${token}` } }); // Отправляет авторизованный heartbeat серверу.
            if (response.status === 401) stopped = true; // Останавливает дальнейшие heartbeat, если сервер отклонил токен.
        } catch { // Пережидает временную сетевую ошибку до следующего heartbeat.
        } // Завершает обработку сетевой ошибки.
    }; // Завершает функцию отправки heartbeat.
    void sendAlive(); // Отправляет первый heartbeat сразу после входа.
    const timerId = setInterval(() => void sendAlive(), 3000); // Повторяет heartbeat каждые три секунды.
    const sendBye = () => { // Объявляет попытку отправить BYE при закрытии страницы.
        stopped = true; // Запрещает дальнейшие heartbeat этой сессии.
        clearInterval(timerId); // Останавливает таймер heartbeat.
        void fetch("/api/presence/bye", { method: "POST", headers: { Authorization: `Bearer ${token}` }, keepalive: true }).catch(() => { }); // Просит браузер завершить BYE даже при закрытии страницы.
    }; // Завершает обработчик закрытия страницы.
    window.addEventListener("pagehide", sendBye, { once: true }); // Отправляет BYE при закрытии или выгрузке вкладки.
    return async function stopPresence() { // Возвращает функцию, которая завершает heartbeat и дожидается BYE.
        if (stopPromise) return stopPromise; // Возвращает уже начатое завершение, если функцию вызвали повторно.
        stopped = true; // Запрещает дальнейшую отправку heartbeat.
        clearInterval(timerId); // Останавливает периодический таймер.
        window.removeEventListener("pagehide", sendBye); // Удаляет обработчик закрытия страницы после штатного выхода.
        stopPromise = fetch("/api/presence/bye", { method: "POST", headers: { Authorization: `Bearer ${token}` } }).catch(() => null); // Отправляет BYE и сохраняет Promise результата.
        await stopPromise; // Дожидается завершения BYE до выхода из аккаунта.
    }; // Завершает функцию штатной остановки.
} // Завершает функцию запуска heartbeat.