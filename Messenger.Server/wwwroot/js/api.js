const tokenKey = "messengerToken"; // Задаёт имя ключа для токена в sessionStorage.
async function request(path, options = {}) { // Объявляет общий HTTP-запрос к API сервера.
    const headers = new Headers(options.headers || {}); // Создаёт изменяемый набор заголовков запроса.
    if (options.body !== undefined) headers.set("Content-Type", "application/json"); // Указывает серверу, что тело запроса имеет формат JSON.
    const token = sessionStorage.getItem(tokenKey); // Получает токен текущего входа из хранилища вкладки.
    if (token) headers.set("Authorization", `Bearer ${token}`); // Добавляет токен в запросы, которым требуется авторизация.
    let response; // Объявляет переменную для ответа сервера.
    try { // Перехватывает ситуацию, когда сервер недоступен.
        response = await fetch(path, { ...options, headers }); // Отправляет запрос серверу с заданными параметрами и заголовками.
    } catch { // Обрабатывает сетевую ошибку fetch.
        throw new Error("Сервер недоступен. Проверьте, запущено ли приложение."); // Показывает понятное сообщение вместо необработанной сетевой ошибки.
    } // Завершает обработку сетевой ошибки.
    if (response.status === 204) return null; // Возвращает null для успешного ответа без тела.
    const data = await response.json().catch(() => null); // Пытается прочитать JSON, не падая на пустом или некорректном ответе.
    if (!response.ok) throw new Error(data?.error || `Ошибка сервера: ${response.status}`); // Преобразует JSON-ошибку сервера в понятное исключение клиента.
    return data; // Возвращает разобранные данные успешного ответа.
} // Завершает общий HTTP-запрос.
export async function register(userName, password) { // Объявляет регистрацию нового пользователя через HTTP API.
    return request("/api/auth/register", { method: "POST", body: JSON.stringify({ userName, password }) }); // Отправляет логин и пароль в формате JSON.
} // Завершает функцию регистрации.
export async function login(userName, password) { // Объявляет вход пользователя через HTTP API.
    const result = await request("/api/auth/login", { method: "POST", body: JSON.stringify({ userName, password }) }); // Отправляет учётные данные на сервер.
    sessionStorage.setItem(tokenKey, result.token); // Сохраняет токен в текущей вкладке браузера.
    return result; // Возвращает клиенту ответ входа с токеном и данными пользователя.
} // Завершает функцию входа.
export async function getUsers() { // Объявляет получение списка пользователей.
    return request("/api/users"); // Загружает список с Bearer-токеном из sessionStorage.
} // Завершает функцию получения пользователей.
export async function getHistory(userId = null, before = null, take = 50) { // Объявляет загрузку общего чата или личного диалога.
    const query = new URLSearchParams({ take: String(take) }); // Создаёт query-параметр размера страницы.
    if (userId !== null) query.set("with", String(userId)); // Добавляет ID собеседника для получения личного диалога.
    if (before !== null) query.set("before", String(before)); // Добавляет границу для загрузки более старой страницы истории.
    return request(`/api/messages?${query.toString()}`); // Загружает историю с Bearer-токеном.
} // Завершает функцию загрузки истории.
export async function logout() { // Объявляет завершение серверной сессии.
    try { // Начинает попытку сообщить серверу о выходе.
        await request("/api/auth/logout", { method: "POST" }); // Отправляет авторизованный запрос выхода.
    } finally { // Очищает токен даже при недоступности сервера.
        sessionStorage.removeItem(tokenKey); // Удаляет токен текущей вкладки.
    } // Завершает очистку токена.
} // Завершает функцию выхода.
export async function searchUsers(searchText) { // Объявляет поиск пользователей по подстроке логина.
    const query = new URLSearchParams({ search: searchText }); // Безопасно кодирует поисковую строку для query-параметра.
    return request(`/api/users?${query.toString()}`); // Запрашивает отфильтрованный список с Bearer-токеном.
} // Завершает функцию поиска пользователей.
export function clearToken() { // Объявляет локальный сброс данных авторизации.
    sessionStorage.removeItem(tokenKey); // Удаляет сохранённый токен из текущей вкладки.
} // Завершает функцию локального сброса.
export async function getUser(userId) { // Загружает публичные данные одного пользователя.
    return request(`/api/users/${encodeURIComponent(userId)}`); // Отправляет авторизованный GET-запрос по ID пользователя.
} // Завершает функцию получения пользователя.
export async function deleteUser(userId) { // Удаляет аккаунт текущего пользователя.
    return request(`/api/users/${encodeURIComponent(userId)}`, { method: "DELETE" }); // Отправляет авторизованный DELETE-запрос.
} // Завершает функцию удаления аккаунта.
export async function searchMessages(searchText, userId = null, take = 50) { // Ищет сообщения в общем чате или выбранном личном диалоге.
    const query = new URLSearchParams({ search: searchText, take: String(take) }); // Кодирует поисковую строку и размер результата в query-параметры.
    if (userId !== null) query.set("with", String(userId)); // Ограничивает поиск диалогом с указанным пользователем.
    return request(`/api/messages?${query.toString()}`); // Отправляет авторизованный запрос поиска на сервер.
} // Завершает функцию поиска сообщений.
export async function getCurrentUser() { // Запрашивает данные текущего пользователя по сохранённому токену.
    return request("/api/auth/me"); // Выполняет авторизованный GET-запрос к серверу.
} // Завершает функцию проверки сессии.