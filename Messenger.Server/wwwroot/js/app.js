import { clearToken, getCurrentUser, getHistory, getUsers, login, logout, register, searchMessages, searchUsers } from "./api.js"; // Импортирует HTTP-функции клиента, включая проверку сохранённой сессии.
import { connectChat } from "./websocket.js"; // Импортирует подключение к WebSocket-чату.
import { startPresence } from "./presence.js"; // Подключает запуск и остановку heartbeat из браузера.
const authView = document.getElementById("auth-view"); // Находит экран входа и регистрации.
const chatView = document.getElementById("chat-view"); // Находит экран чата.
const authForm = document.getElementById("auth-form"); // Находит форму авторизации.
const userNameInput = document.getElementById("user-name"); // Находит поле логина.
const passwordInput = document.getElementById("password"); // Находит поле пароля.
const authSubmit = document.getElementById("auth-submit"); // Находит кнопку отправки формы авторизации.
const authStatus = document.getElementById("auth-status"); // Находит область сообщения об ошибках входа.
const showLoginButton = document.getElementById("show-login"); // Находит кнопку переключения на вход.
const showRegisterButton = document.getElementById("show-register"); // Находит кнопку переключения на регистрацию.
const connectionStatus = document.getElementById("connection-status"); // Находит область состояния WebSocket.
const userSearchInput = document.getElementById("user-search"); // Находит поле поиска пользователей.
const usersList = document.getElementById("users-list"); // Находит список пользователей.
const commonChatButton = document.getElementById("common-chat-button"); // Находит кнопку общего чата.
const conversationTitle = document.getElementById("conversation-title"); // Находит заголовок выбранной переписки.
const messagesList = document.getElementById("messages-list"); // Находит список отображаемых сообщений.
const messageForm = document.getElementById("message-form"); // Находит форму отправки сообщения.
const messageInput = document.getElementById("message-input"); // Находит поле нового сообщения.
const sendButton = document.getElementById("send-button"); // Находит кнопку отправки сообщения.
const chatStatus = document.getElementById("chat-status"); // Находит область ошибок чата.
const logoutButton = document.getElementById("logout-button"); // Находит кнопку выхода из аккаунта.
const loadOlderButton = document.getElementById("load-older-button"); // Находит кнопку загрузки более старой страницы истории.
const typingStatus = document.getElementById("typing-status"); // Находит элемент для уведомления о наборе текста.
const messageSearchForm = document.getElementById("message-search-form"); // Находит форму поиска сообщений.
const messageSearchInput = document.getElementById("message-search-input"); // Находит поле поисковой фразы.
const clearSearchButton = document.getElementById("clear-search-button"); // Находит кнопку возврата к истории переписки.
let typingTimer = null; // Хранит таймер очистки уведомления о наборе текста.
let lastTypingSentAt = 0; // Запоминает время последней отправки события набора.
let authMode = "login"; // Хранит выбранный режим формы: вход или регистрация.
let currentUser = null; // Хранит публичные данные пользователя после успешного входа.
let selectedUserId = null; // Хранит ID собеседника или null для общего чата.
let socketClient = null; // Хранит управление текущим WebSocket-соединением.
let reconnectTimer = null; // Хранит таймер повторного подключения к чату.
let reconnectAttempts = 0; // Считает попытки переподключения за текущий вход.
const maxReconnectAttempts = 5; // Ограничивает переподключения пятью попытками.
let stopPresence = null; // Хранит функцию остановки heartbeat текущей сессии.
let unreadCounts = new Map(); // Хранит количество непрочитанных сообщений по разговорам.
let oldestMessageId = null; // Хранит ID самого старого сообщения на текущей странице.
let canLoadOlder = false; // Показывает, есть ли основания запрашивать следующую страницу истории.
showLoginButton.addEventListener("click", () => setAuthMode("login")); // Переключает форму на вход при нажатии кнопки.
showRegisterButton.addEventListener("click", () => setAuthMode("register")); // Переключает форму на регистрацию при нажатии кнопки.
userSearchInput.addEventListener("input", () => { void loadUsers(userSearchInput.value); }); // Обновляет список при вводе поискового текста.
commonChatButton.addEventListener("click", () => selectConversation(null, "Общий чат")); // Открывает общий чат.
authForm.addEventListener("submit", handleAuthSubmit); // Запускает асинхронный вход или регистрацию при отправке формы.
messageForm.addEventListener("submit", handleMessageSubmit); // Запускает отправку сообщения при отправке формы.
logoutButton.addEventListener("click", handleLogout); // Запускает завершение пользовательской сессии.
loadOlderButton.addEventListener("click", loadOlderMessages); // Загружает предыдущую страницу по нажатию кнопки.
messageInput.addEventListener("input", handleTypingInput); // Отправляет индикатор набора при изменении текста.
messageSearchForm.addEventListener("submit", handleMessageSearch); // Выполняет поиск при отправке формы.
clearSearchButton.addEventListener("click", () => { void selectConversation(selectedUserId, conversationTitle.textContent); }); // Повторно загружает историю после сброса поиска.
setAuthMode("login"); // Показывает форму входа при первой загрузке страницы.
void restoreSession(); // Проверяет, можно ли восстановить вход по токену текущей вкладки.
function setAuthMode(mode) { // Переключает интерфейс между регистрацией и входом.
    authMode = mode; // Запоминает выбранный режим формы.
    const isRegister = mode === "register"; // Определяет, включена ли регистрация.
    authSubmit.textContent = isRegister ? "Зарегистрироваться" : "Войти"; // Устанавливает текст кнопки по выбранному режиму.
    showLoginButton.classList.toggle("active", !isRegister); // Выделяет кнопку входа, когда выбрана форма входа.
    showRegisterButton.classList.toggle("active", isRegister); // Выделяет кнопку регистрации, когда выбрана регистрация.
    authStatus.textContent = ""; // Очищает сообщение от предыдущей попытки.
} // Завершает переключение режима.
async function handleAuthSubmit(event) { // Обрабатывает отправку формы регистрации или входа.
    event.preventDefault(); // Запрещает браузеру перезагружать страницу при отправке формы.
    authSubmit.disabled = true; // Защищает от повторной отправки формы во время запроса.
    authStatus.textContent = "Подключение..."; // Показывает, что запрос выполняется.
    try { // Начинает сетевую операцию с обработкой ошибок.
        const userName = userNameInput.value.trim(); // Получает логин и убирает пробелы по краям.
        const password = passwordInput.value; // Получает пароль из поля ввода.
        if (authMode === "register") { // Проверяет, выбрал ли пользователь регистрацию.
            await register(userName, password); // Создаёт учётную запись на сервере.
            authMode = "login"; // Переключает внутренний режим на вход после регистрации.
            setAuthMode("login"); // Показывает форму входа после успешной регистрации.
            userNameInput.value = userName; // Оставляет зарегистрированный логин в поле входа.
            passwordInput.value = ""; // Очищает пароль после регистрации.
            authStatus.textContent = "Регистрация прошла успешно. Теперь войдите."; // Подтверждает успешную регистрацию.
            return; // Завершает обработчик после регистрации.
        } // Завершает ветку регистрации.
        const result = await login(userName, password); // Выполняет вход и сохраняет токен в sessionStorage.
        currentUser = result.user; // Сохраняет сведения о вошедшем пользователе.
        reconnectAttempts = 0; // Сбрасывает счётчик попыток для новой пользовательской сессии.
        stopPresence = startPresence(result.token); // Начинает отправлять heartbeat после успешного входа.
        passwordInput.value = ""; // Очищает пароль после завершения входа.
        await showChat(); // Загружает основную часть чата и подключает WebSocket.
    } catch (error) { // Перехватывает сетевые и серверные ошибки входа или регистрации.
        authStatus.textContent = error.message; // Показывает пользователю текст ошибки.
    } finally { // Возвращает кнопку в активное состояние независимо от результата.
        authSubmit.disabled = false; // Разрешает следующую отправку формы.
    } // Завершает обработку формы.
} // Завершает обработчик авторизации.
async function showChat() { // Показывает чат и запускает подключение к серверу.
    authView.classList.add("hidden"); // Скрывает форму входа после подтверждения сессии.
    chatView.classList.remove("hidden"); // Показывает интерфейс чата.
    connectionStatus.textContent = "Подключение к чату..."; // Показывает состояние подключения.
    await openSocket(); // Подключается к WebSocket, после чего загружает пользователей и историю.
} // Завершает показ чата.
async function loadUsers(searchText = "") { // Загружает список пользователей с необязательным поисковым фильтром.
    try { // Обрабатывает возможные ошибки HTTP-запроса.
        const normalizedSearch = searchText.trim(); // Убирает пробелы по краям строки поиска.
        const users = normalizedSearch ? await searchUsers(normalizedSearch) : await getUsers(); // Выбирает поиск или полный список пользователей.
        usersList.replaceChildren(); // Удаляет прежние результаты перед выводом новых.
        for (const user of users) { // Перебирает пользователей, полученных от сервера.
            if (user.id === currentUser.id) continue; // Не показывает текущего пользователя в списке собеседников.
            const item = document.createElement("li"); // Создаёт элемент списка для пользователя.
            const button = document.createElement("button"); // Создаёт кнопку открытия личного диалога.
            button.type = "button"; // Не позволяет кнопке отправлять внешнюю форму.
            button.className = "user-button"; // Применяет стиль кнопки личного диалога.
            button.dataset.userId = String(user.id); // Сохраняет ID пользователя в DOM для поиска и выделения диалога.
            const row = document.createElement("span"); // Создаёт строку имени и индикаторов.
            row.className = "user-row"; // Применяет горизонтальную раскладку к содержимому кнопки.
            const name = document.createElement("span"); // Создаёт безопасный элемент имени пользователя.
            name.className = "user-name"; // Применяет стиль обрезки длинного имени.
            name.textContent = user.userName; // Вставляет имя как текст, не интерпретируя его как HTML.
            const online = document.createElement("span"); // Создаёт точку состояния пользователя.
            online.className = user.isOnline ? "online-indicator is-online" : "online-indicator"; // Отмечает зелёным индикатором пользователя онлайн.
            online.title = user.isOnline ? "В сети" : "Не в сети"; // Добавляет текстовое пояснение статуса.
            row.append(name, online); // Размещает имя и состояние в строке.
            const unread = document.createElement("span"); // Создаёт элемент счётчика непрочитанных сообщений.
            unread.className = "unread-badge hidden"; // Скрывает счётчик, пока непрочитанных сообщений нет.
            unread.dataset.unreadFor = String(user.id); // Помечает, какому пользователю принадлежит счётчик.
            const unreadCount = unreadCounts.get(user.id) || 0; // Получает число непрочитанных сообщений этого диалога.
            if (unreadCount > 0) { // Проверяет, есть ли сообщения, ожидающие прочтения.
                unread.textContent = String(unreadCount); // Показывает актуальное количество сообщений.
                unread.classList.remove("hidden"); // Отображает счётчик в боковой панели.
            } // Завершает настройку видимости счётчика.
            button.append(row, unread); // Добавляет имя, статус и счётчик внутрь кнопки.
            button.addEventListener("click", () => selectConversation(user.id, user.userName)); // Открывает диалог с выбранным пользователем.
            item.append(button); // Добавляет кнопку пользователя в элемент списка.
            usersList.append(item); // Добавляет пользователя в боковую панель.
        } // Завершает перебор пользователей.
    } catch (error) { // Перехватывает ошибку загрузки или поиска пользователей.
        chatStatus.textContent = error.message; // Показывает текст ошибки в интерфейсе чата.
    } // Завершает обработку ошибки.
} // Завершает функцию загрузки и поиска пользователей.
async function selectConversation(userId, title) { // Выбирает общий чат или личный диалог и загружает историю.
    selectedUserId = userId; // Запоминает ID собеседника либо null для общего чата.
    conversationTitle.textContent = title; // Показывает имя выбранной переписки.
    commonChatButton.classList.toggle("active", userId === null); // Выделяет кнопку общего чата, если выбран общий чат.
    for (const button of usersList.querySelectorAll(".user-button")) { // Перебирает кнопки личных диалогов.
        button.classList.toggle("active", userId !== null && button.dataset.userId === String(userId)); // Выделяет кнопку по ID выбранного собеседника.
    } // Завершает обновление выделения разговоров.
    unreadCounts.set(userId ?? "common", 0); // Сбрасывает счётчик непрочитанных сообщений открытого разговора.
    updateUnreadBadge(userId ?? "common"); // Отображает сброшенный счётчик открытого разговора.
    messagesList.replaceChildren(); // Очищает старую переписку перед загрузкой новой.
    oldestMessageId = null; // Сбрасывает границу старой переписки перед загрузкой новой.
    canLoadOlder = false; // Скрывает кнопку, пока не получена первая страница истории.
    loadOlderButton.classList.add("hidden"); // Скрывает кнопку загрузки старых сообщений.
    chatStatus.textContent = "Загрузка истории..."; // Показывает состояние загрузки сообщений.
    try { // Обрабатывает ошибку запроса истории.
        const messages = await getHistory(userId); // Загружает историю общего чата или диалога через HTTP API.
        canLoadOlder = messages.length === 50; // Предполагает наличие старшей страницы, если пришла полная страница.
        oldestMessageId = messages.length > 0 ? messages[0].id : null; // Запоминает ID самого старого сообщения из ответа API.
        loadOlderButton.classList.toggle("hidden", !canLoadOlder); // Показывает кнопку только при наличии возможной старшей страницы.
        for (const message of messages) { // Перебирает сообщения, полученные с сервера.
            renderMessage(message); // Добавляет каждое сообщение в окно переписки.
        } // Завершает отображение истории.
        chatStatus.textContent = ""; // Очищает состояние, если история загружена успешно.
    } catch (error) { // Перехватывает ошибку загрузки истории.
        chatStatus.textContent = error.message; // Показывает текст ошибки истории.
    } // Завершает обработку загрузки истории.
} // Завершает выбор переписки.
async function openSocket() { // Подключает браузер к WebSocket и восстанавливает данные открытого разговора.
    const token = sessionStorage.getItem("messengerToken"); // Получает токен сессии из хранилища вкладки.
    if (!token) { // Проверяет, есть ли токен для авторизации WebSocket.
        connectionStatus.textContent = "Токен входа не найден. Войдите снова."; // Объясняет причину отсутствия подключения.
        authView.classList.remove("hidden"); // Показывает форму входа.
        chatView.classList.add("hidden"); // Скрывает чат без действующей сессии.
        return; // Прекращает запуск WebSocket без токена.
    } // Завершает проверку токена.
    connectionStatus.textContent = "Подключение к чату..."; // Показывает, что выполняется подключение.
    sendButton.disabled = true; // Запрещает отправку до подтверждения авторизации.
    socketClient = connectChat(token, handlePacket, scheduleReconnect); // Создаёт WebSocket и назначает обработчики событий.
    try { // Ожидает подтверждение авторизации и обновляет данные чата.
        await socketClient.ready; // Ждёт пакет auth_ok или получает ошибку подключения.
        reconnectAttempts = 0; // Сбрасывает счётчик после успешного соединения.
        connectionStatus.textContent = "Связь с сервером установлена"; // Показывает, что WebSocket работает.
        sendButton.disabled = false; // Разрешает отправку сообщений.
        if (reconnectTimer !== null) { // Проверяет, назначен ли таймер повтора.
            clearTimeout(reconnectTimer); // Отменяет таймер после успешного соединения.
            reconnectTimer = null; // Удаляет ссылку на отменённый таймер.
        } // Завершает очистку таймера.
        await loadUsers(userSearchInput.value); // Обновляет список пользователей и их онлайн-статусы.
        await selectConversation(selectedUserId, conversationTitle.textContent || "Общий чат"); // Повторно загружает историю открытого разговора.
    } catch (error) { // Обрабатывает ошибку сети или отказ авторизации.
        connectionStatus.textContent = error.message; // Показывает точное сообщение об ошибке подключения.
        sendButton.disabled = true; // Не позволяет отправлять сообщения без активного соединения.
        if (error.code === "AUTH") { // Проверяет, отказал ли сервер именно в авторизации.
            clearToken(); // Удаляет недействительный токен из хранилища вкладки.
            currentUser = null; // Сбрасывает данные пользователя после отказа.
            authStatus.textContent = error.message; // Показывает причину отказа на экране входа.
            authView.classList.remove("hidden"); // Возвращает пользователя к форме входа.
            chatView.classList.add("hidden"); // Скрывает чат после отказа в авторизации.
            return; // Не переподключается с тем же недействительным токеном.
        } // Завершает обработку отказа авторизации.
        scheduleReconnect(); // Планирует повтор только при временной сетевой ошибке.
    } // Завершает обработку результата подключения.
} // Завершает функцию подключения.
function scheduleReconnect() { // Назначает одну повторную попытку подключения через три секунды.
    sendButton.disabled = true; // Запрещает отправлять сообщения, пока соединение отсутствует.
    connectionStatus.textContent = "Соединение потеряно; повторная попытка через 3 секунды"; // Показывает состояние соединения пользователю.
    if (reconnectTimer !== null) { // Проверяет, не запланирована ли уже повторная попытка.
        return; // Не создаёт дублирующий таймер.
    } // Завершает проверку существующего таймера.
    reconnectTimer = setTimeout(() => { // Запускает повторное подключение по истечении заданного времени.
        reconnectTimer = null; // Сбрасывает ссылку на уже сработавший таймер.
        void openSocket(); // Запускает подключение, не блокируя интерфейс.
    }, 3000); // Задаёт задержку переподключения в три секунды.
} // Завершает функцию переподключения.
function handlePacket(packet) { // Обрабатывает серверные пакеты чата и авторизации.
    if (packet.type === "auth_ok") { // Проверяет подтверждение входа в WebSocket-чат.
        return; // Не отображает служебный пакет в истории сообщений.
    } // Завершает обработку подтверждения.
    if (packet.type === "error" || packet.type === "auth_error") { // Проверяет серверную ошибку пакета или авторизации.
        chatStatus.textContent = packet.text || "Ошибка чата."; // Показывает текст ошибки в интерфейсе.
        return; // Завершает обработку ошибочного пакета.
    } // Завершает проверку ошибки.
    if (packet.type === "message" && packet.data) { // Проверяет наличие сообщения, сохранённого сервером.
        const message = packet.data; // Получает DTO сохранённого сообщения из пакета.
        const belongsToSelectedConversation = selectedUserId === null ? message.recipientId === null : message.recipientId === selectedUserId || message.senderId === selectedUserId; // Определяет, относится ли сообщение к открытому разговору.
        if (belongsToSelectedConversation) { // Проверяет, открыт ли сейчас соответствующий разговор.
            renderMessage(message); // Показывает входящее сообщение в текущей переписке.
        } else { // Обрабатывает сообщение, относящееся к другой переписке.
            const conversationKey = message.recipientId === null ? "common" : message.senderId === currentUser.id ? message.recipientId : message.senderId; // Определяет ключ разговора для счётчика непрочитанных сообщений.
            unreadCounts.set(conversationKey, (unreadCounts.get(conversationKey) || 0) + 1); // Увеличивает счётчик непрочитанных сообщений этого разговора.
            updateUnreadBadge(conversationKey); // Обновляет отображаемый счётчик в списке разговоров.
        } // Завершает проверку выбранной переписки.
        return; // Завершает обработку пакета сообщения.
    } // Завершает проверку пакета сообщения.
    if (packet.type === "typing" && packet.data) { // Проверяет, содержит ли пакет индикатор набора.
        const typingUserId = packet.data.userId; // Получает ID пользователя, который набирает текст.
        const recipientId = packet.data.recipientId; // Получает ID адресата или null для общего чата.
        const isTyping = packet.data.isTyping; // Получает текущее состояние набора.
        if (typingUserId === currentUser.id) return; // Не показывает пользователю его собственный индикатор.
        const belongsToConversation = selectedUserId === null ? recipientId === null : recipientId === selectedUserId || typingUserId === selectedUserId; // Проверяет, относится ли событие к открытому разговору.
        if (!belongsToConversation) return; // Не показывает индикатор из другого разговора.
        typingStatus.textContent = isTyping ? "Собеседник печатает…" : ""; // Показывает уведомление или очищает его.
        if (typingTimer !== null) clearTimeout(typingTimer); // Удаляет предыдущий таймер скрытия уведомления.
        if (isTyping) { // Проверяет, нужно ли автоматически скрыть уведомление.
            typingTimer = setTimeout(() => { typingStatus.textContent = ""; typingTimer = null; }, 3000); // Скрывает индикатор, если новое событие не пришло за три секунды.
        } // Завершает настройку таймера индикатора.
        return; // Завершает обработку пакета набора.
    } // Завершает обработку typing-пакета.
    if (packet.type === "presence") { // Проверяет, является ли пакет уведомлением о статусе пользователя.
        void loadUsers(); // Обновляет список пользователей после изменения их присутствия.
    } // Завершает обработку статуса присутствия.
} // Завершает обработчик серверных пакетов.
function renderMessage(message, prepend = false) { // Создаёт сообщение и при необходимости вставляет его в начало истории.
    const item = document.createElement("li"); // Создаёт карточку сообщения.
    item.className = "message-item"; // Применяет базовое оформление карточки.
    if (message.senderId === currentUser.id) item.classList.add("own-message"); // Выделяет сообщения текущего пользователя.
    const meta = document.createElement("div"); // Создаёт строку автора и времени.
    meta.className = "message-meta"; // Применяет оформление метаданных.
    const sentAt = new Date(message.sentAt); // Преобразует время из ответа сервера в объект даты браузера.
    const timeText = Number.isNaN(sentAt.getTime()) ? "" : sentAt.toLocaleString(); // Показывает время в местном часовом поясе, если оно корректно.
    meta.textContent = `${message.senderName} · ${timeText}`; // Безопасно выводит имя автора и локальное время.
    const text = document.createElement("div"); // Создаёт контейнер текста сообщения.
    text.textContent = message.text; // Вставляет текст как обычный текст, не исполняя HTML.
    item.append(meta, text); // Размещает метаданные и текст внутри карточки сообщения.
    if (prepend) messagesList.prepend(item); // Вставляет старое сообщение в начало истории, если загружается предыдущая страница.
    else messagesList.append(item); // Добавляет новое или начальное сообщение в конец истории.
    if (!prepend) messagesList.scrollTop = messagesList.scrollHeight; // Прокручивает вниз только при добавлении новых сообщений.
} // Завершает отображение сообщения.
async function handleMessageSubmit(event) { // Отправляет введённый текст в общий чат или личный диалог.
    event.preventDefault(); // Не позволяет браузеру перезагрузить страницу при отправке формы.
    const text = messageInput.value.trim(); // Получает текст и убирает пробелы по краям.
    if (!text) return; // Игнорирует пустое сообщение.
    try { // Обрабатывает ошибку отправки.
        socketClient.send({ type: "send", data: { text, recipientId: selectedUserId } }); // Отправляет серверу команду сохранения и доставки сообщения.
        messageInput.value = ""; // Очищает поле после успешной передачи команды.
        messageInput.focus(); // Возвращает фокус в поле для следующего сообщения.
        chatStatus.textContent = ""; // Убирает старую ошибку отправки.
    } catch (error) { // Перехватывает отсутствие соединения или другую ошибку клиента.
        chatStatus.textContent = error.message; // Показывает понятную причину сбоя.
    } // Завершает обработку отправки.
} // Завершает обработчик формы сообщения.
async function handleLogout() { // Завершает сессию и возвращает пользователя к форме входа.
    logoutButton.disabled = true; // Защищает кнопку от повторного нажатия во время выхода.
    if (reconnectTimer !== null) clearTimeout(reconnectTimer); // Отменяет ожидающее повторное подключение.
    if (reconnectTimer !== null) clearTimeout(reconnectTimer); // Отменяет запланированное повторное подключение.
    if (stopPresence) { await stopPresence(); stopPresence = null; } // Дожидается BYE, чтобы сервер сразу обновил онлайн-статус.
    if (socketClient) socketClient.close(); // Закрывает WebSocket после отправки heartbeat-выхода.
    try { // Пытается сообщить серверу о завершении сессии.
        await logout(); // Вызывает HTTP API выхода и удаляет токен локально.
    } catch (error) { // Обрабатывает невозможность связаться с сервером при выходе.
        chatStatus.textContent = error.message; // Показывает причину, но всё равно завершает локальный выход.
        clearToken(); // Гарантирует удаление локального токена при ошибке запроса.
    } finally { // Возвращает интерфейс в состояние входа при любом результате.
        currentUser = null; // Удаляет сведения о текущем пользователе из состояния страницы.
        socketClient = null; // Удаляет ссылку на закрытое соединение.
        chatView.classList.add("hidden"); // Скрывает окно чата.
        authView.classList.remove("hidden"); // Показывает форму входа.
        connectionStatus.textContent = "Не подключено"; // Сбрасывает статус WebSocket.
        sendButton.disabled = true; // Отключает отправку сообщения после выхода.
        logoutButton.disabled = false; // Разрешает использовать кнопку выхода при следующем входе.
    } // Завершает сброс интерфейса.
} // Завершает обработчик выхода.
async function loadOlderMessages() { // Загружает страницу сообщений, которая старше уже показанной.
    if (oldestMessageId === null || !canLoadOlder) return; // Не выполняет запрос, если граница или старые сообщения отсутствуют.
    loadOlderButton.disabled = true; // Не допускает повторного запроса во время загрузки.
    const oldScrollHeight = messagesList.scrollHeight; // Запоминает высоту списка до добавления старых сообщений.
    const oldScrollTop = messagesList.scrollTop; // Запоминает текущую позицию прокрутки.
    try { // Обрабатывает запрос и возможные ошибки сервера.
        const olderMessages = await getHistory(selectedUserId, oldestMessageId, 50); // Запрашивает до 50 сообщений с ID меньше границы.
        canLoadOlder = olderMessages.length === 50; // Оставляет кнопку доступной, если сервер вернул полную страницу.
        if (olderMessages.length > 0) oldestMessageId = olderMessages[0].id; // Обновляет границу на самый старый ID полученного результата.
        for (const message of olderMessages.reverse()) { // Перебирает старые сообщения в порядке вставки перед текущими.
            renderMessage(message, true); // Добавляет старое сообщение в начало списка.
        } // Завершает добавление старых сообщений.
        messagesList.scrollTop = messagesList.scrollHeight - oldScrollHeight + oldScrollTop; // Сохраняет видимую позицию после вставки старых сообщений.
        loadOlderButton.classList.toggle("hidden", !canLoadOlder); // Скрывает кнопку, если следующая страница, вероятно, отсутствует.
        chatStatus.textContent = ""; // Очищает сообщение о загрузке при успешном ответе.
    } catch (error) { // Перехватывает ошибку сети или сервера.
        chatStatus.textContent = error.message; // Показывает текст ошибки пользователю.
    } finally { // Восстанавливает кнопку независимо от результата запроса.
        loadOlderButton.disabled = false; // Разрешает повторную загрузку страницы.
    } // Завершает обработку загрузки.
    async function loadOlderMessages() { // Загружает страницу сообщений, которая старше уже показанной.
        if (oldestMessageId === null || !canLoadOlder) return; // Не выполняет запрос, если граница или старые сообщения отсутствуют.
        loadOlderButton.disabled = true; // Не допускает повторного запроса во время загрузки.
        const oldScrollHeight = messagesList.scrollHeight; // Запоминает высоту списка до добавления старых сообщений.
        const oldScrollTop = messagesList.scrollTop; // Запоминает текущую позицию прокрутки.
        try { // Обрабатывает запрос и возможные ошибки сервера.
            const olderMessages = await getHistory(selectedUserId, oldestMessageId, 50); // Запрашивает до 50 сообщений с ID меньше границы.
            canLoadOlder = olderMessages.length === 50; // Оставляет кнопку доступной, если сервер вернул полную страницу.
            if (olderMessages.length > 0) oldestMessageId = olderMessages[0].id; // Обновляет границу на самый старый ID полученного результата.
            for (const message of olderMessages.reverse()) { // Перебирает старые сообщения в порядке вставки перед текущими.
                renderMessage(message, true); // Добавляет старое сообщение в начало списка.
            } // Завершает добавление старых сообщений.
            messagesList.scrollTop = messagesList.scrollHeight - oldScrollHeight + oldScrollTop; // Сохраняет видимую позицию после вставки старых сообщений.
            loadOlderButton.classList.toggle("hidden", !canLoadOlder); // Скрывает кнопку, если следующая страница, вероятно, отсутствует.
            chatStatus.textContent = ""; // Очищает сообщение о загрузке при успешном ответе.
        } catch (error) { // Перехватывает ошибку сети или сервера.
            chatStatus.textContent = error.message; // Показывает текст ошибки пользователю.
        } finally { // Восстанавливает кнопку независимо от результата запроса.
            loadOlderButton.disabled = false; // Разрешает повторную загрузку страницы.
        } // Завершает обработку загрузки.
    } // Завершает функцию загрузки старых сообщений.
}
function handleTypingInput() { // Обрабатывает ввод текста и при необходимости отправляет typing-пакет.
    if (!socketClient) return; // Не отправляет индикатор без созданного WebSocket-клиента.
    const now = Date.now(); // Получает текущее время для ограничения частоты typing-пакетов.
    if (now - lastTypingSentAt < 1000) return; // Не отправляет typing чаще одного раза в секунду.
    try { // Обрабатывает ситуацию, когда WebSocket временно не подключён.
        socketClient.send({ type: "typing", data: { recipientId: selectedUserId, isTyping: messageInput.value.trim().length > 0 } }); // Отправляет индикатор для общего чата или выбранного собеседника.
        lastTypingSentAt = now; // Запоминает время отправки, чтобы ограничить частоту пакетов.
    } catch { // Игнорирует временную ошибку отправки индикатора.
    } // Завершает обработку ошибки отправки.
} // Завершает обработчик ввода текста.
function updateUnreadBadge(conversationKey) { // Обновляет видимость и текст счётчика непрочитанных сообщений.
    if (conversationKey === "common") { // Проверяет, относится ли счётчик к общему чату.
        const count = unreadCounts.get("common") || 0; // Получает число непрочитанных сообщений общего чата.
        commonChatButton.dataset.unread = count > 0 ? String(count) : ""; // Сохраняет число общего чата в атрибуте кнопки.
        commonChatButton.textContent = count > 0 ? `Общий чат (${count})` : "Общий чат"; // Показывает число рядом с названием общего чата.
        return; // Завершает обновление счётчика общего чата.
    } // Закрывает проверку общего чата.
    const badge = usersList.querySelector(`[data-unread-for="${CSS.escape(String(conversationKey))}"]`); // Находит счётчик нужного личного диалога.
    if (!badge) return; // Завершает работу, если пользователь не входит в текущий отфильтрованный список.
    const count = unreadCounts.get(conversationKey) || 0; // Получает актуальное количество непрочитанных сообщений.
    badge.textContent = count > 0 ? String(count) : ""; // Устанавливает число или очищает текст счётчика.
    badge.classList.toggle("hidden", count === 0); // Скрывает счётчик, если непрочитанных сообщений нет.
} // Завершает функцию обновления счётчика.
async function handleMessageSearch(event) { // Выполняет поиск сообщений в текущем разговоре.
    event.preventDefault(); // Не позволяет браузеру перезагрузить страницу при отправке формы.
    const searchText = messageSearchInput.value.trim(); // Получает поисковую фразу и удаляет пробелы по краям.
    if (searchText.length === 0) { // Проверяет, ввёл ли пользователь поисковую фразу.
        chatStatus.textContent = "Введите текст для поиска."; // Просит указать непустой поисковый запрос.
        return; // Не отправляет пустой запрос серверу.
    } // Завершает проверку поисковой фразы.
    chatStatus.textContent = "Поиск сообщений..."; // Показывает, что запрос выполняется.
    try { // Обрабатывает ответ сервера и возможные ошибки.
        const matches = await searchMessages(searchText, selectedUserId, 50); // Ищет до 50 совпадений в выбранной переписке.
        messagesList.replaceChildren(); // Убирает предыдущий список перед показом результатов.
        for (const message of matches) { // Перебирает найденные сервером сообщения.
            renderMessage(message); // Показывает каждое совпадение безопасным способом.
        } // Завершает отображение результатов.
        chatStatus.textContent = matches.length === 0 ? "Совпадений не найдено." : `Найдено сообщений: ${matches.length}`; // Показывает итог поиска.
    } catch (error) { // Перехватывает сетевую ошибку или ответ API с ошибкой.
        chatStatus.textContent = error.message; // Показывает пользователю сообщение сервера.
    } // Завершает обработку результата поиска.
} // Завершает обработчик поиска сообщений.
async function restoreSession() { // Восстанавливает пользовательскую сессию после перезагрузки страницы.
    const token = sessionStorage.getItem("messengerToken"); // Проверяет наличие сохранённого токена.
    if (!token) return; // Оставляет форму входа открытой, если токена нет.
    authStatus.textContent = "Проверка сохранённой сессии..."; // Показывает состояние проверки токена.
    try { // Обрабатывает проверку токена и возможную сетевую ошибку.
        currentUser = await getCurrentUser(); // Запрашивает у сервера пользователя, которому принадлежит токен.
        stopPresence = startPresence(token); // Возобновляет heartbeat для восстановленной сессии.
        authStatus.textContent = ""; // Очищает статус после успешной проверки сессии.
        await showChat(); // Показывает чат и подключает WebSocket.
    } catch (error) { // Обрабатывает недействительный токен или недоступность сервера.
        clearToken(); // Удаляет токен, который сервер не подтвердил.
        currentUser = null; // Очищает сведения о пользователе.
        authStatus.textContent = error.message; // Показывает причину возврата к форме входа.
    } // Завершает обработку восстановления.
} // Завершает функцию восстановления сессии.