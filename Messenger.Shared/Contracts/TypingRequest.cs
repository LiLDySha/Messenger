using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Shared.Contracts; // Помещает DTO индикатора набора в общую библиотеку.

public sealed record TypingRequest(int? RecipientId, bool IsTyping); // Описывает адресата индикатора и состояние набора текста.