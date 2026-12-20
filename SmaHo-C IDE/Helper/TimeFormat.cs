using SmaHo_C_IDE.Models;
using System.Globalization;

namespace SmaHo_C_IDE.Helper
{
    /// <summary>
    /// Umrechnung der Firmware-Zeiten (Einheiten à 100 ms) in Text und zurück.
    /// </summary>
    public static class TimeFormat
    {
        /// <summary>
        /// 100-ms-Einheiten als Sekundenwert, z. B. 15 → "1,5".
        /// </summary>
        public static string ToSecondsText(ushort ticks)
        {
            return (ticks / 10.0).ToString("0.0", CultureInfo.CurrentCulture);
        }

        /// <summary>
        /// Kompakte Anzeige für das Gattersymbol, z. B. "1,5 s", "3 min", "2 min 30 s".
        /// </summary>
        public static string ToShortText(ushort ticks)
        {
            if (ticks < 600)
                return (ticks / 10.0).ToString("0.0", CultureInfo.CurrentCulture) + " s";

            int minutes = ticks / 600;
            double seconds = (ticks % 600) / 10.0;
            return seconds == 0
                ? $"{minutes} min"
                : $"{minutes} min {seconds.ToString("0.#", CultureInfo.CurrentCulture)} s";
        }

        /// <summary>
        /// Liest einen Sekundenwert (Komma oder Punkt als Dezimaltrenner) und rundet auf 100 ms.
        /// </summary>
        /// <returns>false bei ungültiger Eingabe oder außerhalb 0..<see cref="DelayGateModel.MaxTime"/>.</returns>
        public static bool TryParseSeconds(string? text, out ushort ticks)
        {
            ticks = 0;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            string normalized = text.Trim().Replace(',', '.');
            if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
                return false;

            if (double.IsNaN(seconds) || seconds < 0)
                return false;

            double rounded = Math.Round(seconds * 10.0, MidpointRounding.AwayFromZero);
            if (rounded > DelayGateModel.MaxTime)
                return false;

            ticks = (ushort)rounded;
            return true;
        }
    }
}
