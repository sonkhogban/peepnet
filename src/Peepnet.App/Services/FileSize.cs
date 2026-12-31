using System.Globalization;

namespace Peepnet.App;

public static class FileSize
{
    private const long Kb = 1024;
    private const long Mb = 1024 * 1024;
    private const long Gb = 1024L * 1024 * 1024;
    private const long Tb = 1024L * 1024 * 1024 * 1024;

    public static string Text(long bytes)
    {
        if (bytes >= Tb)
        {
            return string.Format(CultureInfo.CurrentCulture, "{0:0.0} ТБ", bytes / (double)Tb);
        }
        if (bytes >= Gb)
        {
            return string.Format(CultureInfo.CurrentCulture, "{0:0.0} ГБ", bytes / (double)Gb);
        }
        if (bytes >= Mb)
        {
            return string.Format(CultureInfo.CurrentCulture, "{0:0.0} МБ", bytes / (double)Mb);
        }
        if (bytes >= Kb)
        {
            return string.Format(CultureInfo.CurrentCulture, "{0:0} КБ", bytes / (double)Kb);
        }
        return bytes.ToString(CultureInfo.CurrentCulture) + " Б";
    }
}
