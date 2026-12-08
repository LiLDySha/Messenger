using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Shared.Contracts; // Помещает DTO отправки сообщения в общую библиотеку.

public sealed record SendMessageRequest(string Text, int? RecipientId = null); // Описывает текст сообщения и необязательный идентификатор получателя.