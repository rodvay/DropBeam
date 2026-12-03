using System;
using System.Globalization;

namespace DropBeam
{
    internal static class Loc
    {
        public static string DetectSystemLang()
        {
            try
            {
                string two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
                if (two == "tr") return "tr";
                if (two == "zh") return "zh";
            }
            catch { }
            return "en";
        }

        public static string T(string lang, string en, string tr, string zh)
        {
            if (lang == "tr") return tr;
            if (lang == "zh") return zh;
            return en;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            if (bytes < 1024L) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024.0) return kb.ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024.0) return mb.ToString("0.00", CultureInfo.InvariantCulture) + " MB";
            double gb = mb / 1024.0;
            return gb.ToString("0.00", CultureInfo.InvariantCulture) + " GB";
        }

        public static string FormatSpeed(double bytesPerSec)
        {
            if (bytesPerSec <= 100) return "0.0 MB/s";
            double kb = bytesPerSec / 1024.0;
            if (kb < 1000.0) return kb.ToString("0.0", CultureInfo.InvariantCulture) + " KB/s";
            double mb = kb / 1024.0;
            return mb.ToString("0.0", CultureInfo.InvariantCulture) + " MB/s";
        }
    }
}
