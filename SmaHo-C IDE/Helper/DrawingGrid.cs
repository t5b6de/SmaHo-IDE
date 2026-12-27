using SmaHo_C_IDE.Models.Project;
using System.Windows;

namespace SmaHo_C_IDE.Helper
{
    /// <summary>
    /// Raster der Zeichenfläche. Alle Koordinaten liegen auf der festen Grundauflösung (<see cref="Resolution"/>);
    /// das einstellbare Arbeitsraster (<see cref="Step"/>) ist immer ein Vielfaches davon.
    /// Ein Wechsel des Arbeitsrasters verändert vorhandene Elemente nicht, sie rasten erst beim Verschieben ein.
    /// </summary>
    public class DrawingGrid
    {
        /// <summary>Maßstab: 4 Zeicheneinheiten = 1 mm, der Pinabstand der Gatter (20) entspricht damit 5 mm.</summary>
        public const double UnitsPerMillimeter = 4.0;

        /// <summary>Grundauflösung in Zeicheneinheiten: 0,025 mm (rund 0,001 Zoll).</summary>
        public const double Resolution = 0.1;

        public const double DefaultStepMillimeters = ProjectSettings.DefaultGridStepMillimeters;

        /// <summary>Wählbare Arbeitsraster in mm. Bis 5 mm liegen alle Pins eines eingerasteten Gatters auf dem Raster.</summary>
        public static IReadOnlyList<double> AvailableStepsMillimeters { get; } = [0.025, 0.25, 0.5, 1.25, 2.5, 5, 10];

        private double _stepMillimeters = DefaultStepMillimeters;

        public double StepMillimeters
        {
            get => _stepMillimeters;
            set
            {
                if (!IsValidStep(value))
                    throw new ArgumentOutOfRangeException(nameof(value), "Das Raster muss ein Vielfaches der Grundauflösung sein.");

                _stepMillimeters = value;
            }
        }

        /// <summary>True für jedes endliche, positive Vielfache der Grundauflösung.</summary>
        public static bool IsValidStep(double millimeters)
        {
            double units = millimeters * UnitsPerMillimeter / Resolution;
            return double.IsFinite(units) && units >= 1 - 1e-6 && Math.Abs(units - Math.Round(units)) <= 1e-6;
        }

        /// <summary>Beschriftung eines Rastermaßes zur Auswahl in Menü und Einstellungen.</summary>
        public static string GetStepText(double millimeters) =>
            $"{millimeters:0.###} mm{(millimeters == DefaultStepMillimeters ? " (Standard)" : string.Empty)}";

        /// <summary>Arbeitsraster in Zeicheneinheiten.</summary>
        public double Step => StepMillimeters * UnitsPerMillimeter;

        public double Snap(double value) => SnapTo(value, Step);

        public Point Snap(Point point) => new(Snap(point.X), Snap(point.Y));

        /// <summary>
        /// Rastet auf dem Arbeitsraster ein oder auf einer Hilfskoordinate (z. B. der Achse eines Pins), wenn diese
        /// im Fangbereich und näher liegt als der Rasterpunkt. So bleiben Pins und Leitungen neben dem Raster erreichbar.
        /// Ist das Raster deutlich feiner als der Fangbereich, haben Hilfskoordinaten immer Vorrang.
        /// </summary>
        public double Snap(double value, IEnumerable<double> guides, double tolerance)
        {
            double best = Snap(value);
            double limit = Step < tolerance / 2.0 ? tolerance : Math.Min(tolerance, Math.Abs(best - value));

            foreach (double guide in guides)
            {
                double distance = Math.Abs(guide - value);
                if (distance <= limit)
                {
                    best = guide;
                    limit = distance;
                }
            }

            return best;
        }

        public double SnapDown(double value) => Clean(Math.Floor(value / Step + 1e-9) * Step);

        public double SnapUp(double value) => Clean(Math.Ceiling(value / Step - 1e-9) * Step);

        /// <summary>
        /// Mitte zwischen zwei Koordinaten auf dem Arbeitsraster. Liegt dazwischen kein Rasterpunkt,
        /// wird auf die Grundauflösung ausgewichen.
        /// </summary>
        public double Midpoint(double a, double b)
        {
            double middle = a + (b - a) / 2.0;
            double snapped = Snap(middle);
            bool isBetween = snapped > Math.Min(a, b) + Resolution / 2.0 && snapped < Math.Max(a, b) - Resolution / 2.0;
            return isBetween ? snapped : SnapToResolution(middle);
        }

        public static double SnapToResolution(double value) => SnapTo(value, Resolution);

        // Aufrunden der Mitte statt Math.Round, damit das Raster auch bei negativen Koordinaten gleichmäßig bleibt
        private static double SnapTo(double value, double step) => Clean(Math.Floor(value / step + 0.5) * step);

        // Entfernt Gleitkomma-Reste (z. B. 0,30000000000000004)
        private static double Clean(double value) => Math.Round(value, 4);

        /// <summary>Entfernt Rundungsreste nach dem Verschieben, ohne den Punkt ins Raster zu ziehen.</summary>
        public static Point Clean(Point point) => new(Clean(point.X), Clean(point.Y));
    }
}
