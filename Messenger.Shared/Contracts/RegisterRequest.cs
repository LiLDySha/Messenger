using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Shared.Contracts; // Помещает контракт регистрации в пространство имён общей библиотеки.

public sealed record RegisterRequest(string UserName, string Password); // Описывает логин и пароль, которые клиент отправляет при регистрации.