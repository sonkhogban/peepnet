using System.Text;

namespace Peepnet.Core;

/// <summary>
/// Разбор TLS ClientHello: имя сайта (SNI) из первого пакета HTTPS-соединения.
/// Браузер называет сервер открытым текстом в рукопожатии — это точное имя
/// соединения, без угадывания по DNS. Разбирается первый TLS-запись сегмента;
/// рукопожатия крупнее одного сегмента не разбираются (редкость).
/// </summary>
public static class TlsClientHelloParser
{
    private const int MinRecordLength = 43;
    private const int MaxServerNameLength = 253;
    private const int SniExtensionType = 0x0000;

    /// <summary>
    /// Возвращает имя сервера из ClientHello в TCP-полезной нагрузке
    /// или null — не ClientHello, нет SNI или данные повреждены.
    /// Имя приводится к нижнему регистру.
    /// </summary>
    public static string? TryParseServerName(ReadOnlySpan<byte> tcpPayload)
    {
        if (tcpPayload.Length < MinRecordLength)
        {
            return null;
        }
        // Запись TLS: тип 0x16 (рукопожатие), версия 0x03xx
        if (tcpPayload[0] != 0x16 || tcpPayload[1] != 0x03)
        {
            return null;
        }
        var recordLength = (tcpPayload[3] << 8) | tcpPayload[4];
        if (recordLength < 4)
        {
            return null;
        }
        var recordBody = tcpPayload.Slice(5, Math.Min(recordLength, tcpPayload.Length - 5));
        if (recordBody.Length < 4 || recordBody[0] != 0x01)
        {
            return null;
        }
        // Заголовок рукопожатия: тип (1), длина (3)
        var hello = recordBody[4..];
        if (hello.Length < 38)
        {
            return null;
        }
        var position = 0;
        // версия клиента (2), случайные данные (32)
        position += 34;
        position += 1 + hello[position]; // идентификатор сессии
        if (position + 2 > hello.Length)
        {
            return null;
        }
        position += 2 + ((hello[position] << 8) | hello[position + 1]); // шифры
        if (position + 1 > hello.Length)
        {
            return null;
        }
        position += 1 + hello[position]; // методы сжатия
        if (position + 2 > hello.Length)
        {
            return null;
        }
        var extensionsLength = (hello[position] << 8) | hello[position + 1];
        position += 2;
        var extensionsEnd = Math.Min(position + extensionsLength, hello.Length);
        while (position + 4 <= extensionsEnd)
        {
            var extensionType = (hello[position] << 8) | hello[position + 1];
            var extensionLength = (hello[position + 2] << 8) | hello[position + 3];
            position += 4;
            if (position + extensionLength > extensionsEnd)
            {
                return null;
            }
            if (extensionType == SniExtensionType)
            {
                return ParseServerNameExtension(hello.Slice(position, extensionLength));
            }
            position += extensionLength;
        }
        return null;
    }

    private static string? ParseServerNameExtension(ReadOnlySpan<byte> extension)
    {
        if (extension.Length < 5)
        {
            return null;
        }
        var listLength = (extension[0] << 8) | extension[1];
        var nameType = extension[2];
        var nameLength = (extension[3] << 8) | extension[4];
        if (nameType != 0x00 || nameLength == 0 || nameLength > MaxServerNameLength)
        {
            return null;
        }
        if (5 + nameLength > extension.Length || listLength < nameLength + 3)
        {
            return null;
        }
        var name = Encoding.ASCII.GetString(extension.Slice(5, nameLength)).ToLowerInvariant();
        foreach (var symbol in name)
        {
            if (!char.IsAsciiLetterOrDigit(symbol) && symbol != '.' && symbol != '-' && symbol != '_')
            {
                return null;
            }
        }
        return name;
    }
}
