namespace SmaHo_C_IDE.Helper
{
    /// <summary>Berechnet, welche Rasterlinien bei einem Zoomfaktor gezeigt werden.</summary>
    public static class GridSpacing
    {
        /// <summary>Kleinster Abstand auf dem Bildschirm. Das Standardraster (10 Einheiten) ist damit ab 80 % vollständig sichtbar.</summary>
        public const double MinScreenDistance = 8.0;

        /// <summary>
        /// Jede wievielte Rasterlinie gezeigt wird: die kleinste Zahl aus 1, 2, 5, 10, 20, 50 ...,
        /// mit der die Linien mindestens <see cref="MinScreenDistance"/> auseinander liegen.
        /// </summary>
        /// <param name="step">Arbeitsraster in Zeicheneinheiten.</param>
        public static int GetInterval(double step, double zoom)
        {
            double distance = step * zoom;
            for (int decade = 1; ; decade *= 10)
            {
                foreach (int factor in new[] { 1, 2, 5 })
                {
                    if (distance * factor * decade >= MinScreenDistance - 1e-6)
                        return factor * decade;
                }
            }
        }

        /// <summary>
        /// Erste sichtbare Linie auf dem Bildschirm (0 bis unter einen Linienabstand). Die Linien liegen auf Vielfachen
        /// des Abstands ab dem Ursprung, auch bei negativen Koordinaten.
        /// </summary>
        /// <param name="origin">Zeichenkoordinate am Anfang des Ausschnitts.</param>
        /// <param name="distance">Linienabstand in Zeicheneinheiten.</param>
        public static double GetFirstLine(double origin, double distance, double zoom) =>
            (Math.Ceiling(origin / distance - 1e-9) * distance - origin) * zoom;
    }
}
