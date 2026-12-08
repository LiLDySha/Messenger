using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Shared.Contracts; // Помещает DTO пользователя в пространство имён общей библиотеки.

public sealed record UserDto(int Id, string UserName, bool IsOnline = false); // Передаёт клиенту открытые данные пользователя без хеша и соли пароля.