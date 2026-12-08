using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Shared.Contracts; // Помещает DTO ответа входа в пространство имён общей библиотеки.

public sealed record LoginResponse(string Token, UserDto User); // Передаёт токен сессии и безопасные данные вошедшего пользователя.