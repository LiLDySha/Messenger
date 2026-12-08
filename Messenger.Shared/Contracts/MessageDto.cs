using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Shared.Contracts; // Помещает DTO сообщения в пространство имён общей библиотеки.

public sealed record MessageDto(long Id, int SenderId, string SenderName, int? RecipientId, string Text, DateTime SentAt); // Передаёт сообщение без внутренних данных базы.