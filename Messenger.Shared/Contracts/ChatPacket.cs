using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using System.Text.Json; // Подключает JsonElement для передачи разных структур данных внутри пакета.
namespace Messenger.Shared.Contracts; // Помещает сетевой пакет чата в пространство имён общей библиотеки.

public sealed record ChatPacket(string Type, string? Text = null, JsonElement? Data = null); // Описывает пакет чата с типом и необязательными данными.