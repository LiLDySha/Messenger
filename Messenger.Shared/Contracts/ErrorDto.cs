using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Messenger.Shared.Contracts; // Помещает DTO ошибки в пространство имён общей библиотеки.

public sealed record ErrorDto(string Error); // Задаёт единый JSON-формат ошибки HTTP API.