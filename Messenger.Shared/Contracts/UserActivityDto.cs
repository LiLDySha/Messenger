using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Shared.Contracts; // Помещает DTO статистики в общую библиотеку.

public sealed record UserActivityDto(int UserId, string UserName, int MessageCount); // Описывает ID, имя пользователя и число отправленных им сообщений.