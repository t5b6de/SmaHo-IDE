using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Coloring;
using System.Reflection;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Dunkles Farbschema: Texte sind lesbar, Zustände bleiben unterscheidbar.</summary>
    [STATestClass]
    public class DarkSchemeTests
    {
        private const double cMinTextContrast = 4.5;

        /// <summary>Mindestwert der WCAG für Linien und Symbole.</summary>
        private const double cMinLineContrast = 3;

        private readonly ResourceDictionary _dark;

        public DarkSchemeTests()
        {
            _dark = ColorSchemeTests.LoadScheme("DarkTheme");
        }

        private Color Get(object key) => ((SolidColorBrush)_dark[key]).Color;

        /// <summary>Farbe, die entsteht, wenn <paramref name="top"/> über einer deckenden Fläche liegt.</summary>
        private static Color Over(Color top, Color bottom, double opacity = 1)
        {
            double alpha = top.A / 255.0 * opacity;
            byte Mix(byte t, byte b) => (byte)Math.Round(t * alpha + b * (1 - alpha));
            return Color.FromRgb(Mix(top.R, bottom.R), Mix(top.G, bottom.G), Mix(top.B, bottom.B));
        }

        private static double[] Linear(Color color) => new[] { color.R, color.G, color.B }
            .Select(c => c / 255.0).Select(c => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4)).ToArray();

        private static double Contrast(Color a, Color b)
        {
            static double Luminance(Color color) => Linear(color) is var c ? 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2] : 0;
            double first = Luminance(a), second = Luminance(b);
            return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
        }

        /// <summary>Empfundener Farbabstand (CIE76); ab etwa 10 auf den ersten Blick verschieden.</summary>
        private static double Distance(Color a, Color b)
        {
            static double[] Lab(Color color)
            {
                var c = Linear(color);
                static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16 / 116.0;
                double x = F((0.4124 * c[0] + 0.3576 * c[1] + 0.1805 * c[2]) / 0.9505);
                double y = F(0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]);
                double z = F((0.0193 * c[0] + 0.1192 * c[1] + 0.9505 * c[2]) / 1.089);
                return [116 * y - 16, 500 * (x - y), 200 * (y - z)];
            }

            return Math.Sqrt(Lab(a).Zip(Lab(b), (p, q) => (p - q) * (p - q)).Sum());
        }

        [TestMethod]
        public void Farben_der_Standardelemente_sind_vollstaendig()
        {
            var special = new[] { ControlKeys.WindowStyle, ControlKeys.TableRowTemplate, ControlKeys.ListRowTemplate };
            foreach (var property in typeof(ControlKeys).GetProperties(BindingFlags.Public | BindingFlags.Static))
            {
                var key = property.GetValue(null)!;
                if (special.Contains(key))
                    Assert.IsTrue(_dark.Contains(key), property.Name);
                else
                    Assert.IsInstanceOfType<SolidColorBrush>(_dark[key], property.Name);

                // Im hellen Design darf keiner gelten, sonst sähe es anders aus als bisher
                Assert.IsNull(new FrameworkElement().TryFindResource(key), property.Name);
            }
        }

        [TestMethod]
        public void Texte_haben_genug_Kontrast()
        {
            var problems = new List<string>();
            void Check(string name, Color text, Color background, double min = cMinTextContrast)
            {
                double contrast = Contrast(Over(text, background), background);
                if (contrast < min)
                    problems.Add($"{name}: {contrast:0.00}");
            }

            void CheckAll(ResourceKey[] texts, ResourceKey[] backgrounds)
            {
                foreach (var text in texts)
                    foreach (var background in backgrounds)
                        Check($"{text} auf {background}", Get(text), Get(background));
            }

            // Zeichenfläche, auch ausgewählt
            CheckAll(
                [
                    SchemeColors.GateLabel, SchemeColors.AnnotationText, SchemeColors.SignalFlagLink, SchemeColors.SignalFlagNoLink,
                    SchemeColors.SignalFlagWarningText
                ],
                [SchemeColors.DrawingArea, SchemeColors.SelectionHalo]);
            CheckAll(
                [SchemeColors.GateText],
                [
                    SchemeColors.GateBodyStandard, SchemeColors.GateBodyDelay, SchemeColors.GateBodyMds, SchemeColors.GateBodyVirtualIo,
                    SchemeColors.SignalFlagBody, SchemeColors.SignalFlagWarningBody, .. Enum.GetValues<GateColor>().Select(SchemeColors.GetGate)
                ]);
            foreach (var color in Enum.GetValues<FrameColor>())
            {
                var (_, fillKey, titleKey) = SchemeColors.GetFrame(color);
                var fill = Over(Get(fillKey), Get(SchemeColors.DrawingArea));
                Check($"Text im Rahmen {color}", Get(SchemeColors.AnnotationText), fill);
                Check($"Titel im Rahmen {color}", Get(SchemeColors.AnnotationText), Over(Get(titleKey), fill));
                Check($"Beschriftung im Rahmen {color}", Get(SchemeColors.GateLabel), fill);
                Check($"Verweis im Rahmen {color}", Get(SchemeColors.SignalFlagLink), fill);
            }

            // Leisten
            CheckAll(
                [SchemeColors.BarText, SchemeColors.ErrorText, SchemeColors.WarningText, SchemeColors.SuccessText],
                [SchemeColors.StatusBarBackground, SchemeColors.HeaderBackground, SchemeColors.HeaderHover]);
            CheckAll([SchemeColors.BarText, SchemeColors.IconLine], [SchemeColors.PanelBackground, SchemeColors.PaletteHover, SchemeColors.PaletteActive]);

            // Listen und Tabellen; ein veraltetes Prüfergebnis ist zusätzlich abgeschwächt
            ResourceKey[] listTexts = [ControlKeys.Text, SchemeColors.SecondaryText, SchemeColors.Link, SchemeColors.ErrorText, SchemeColors.WarningText];
            CheckAll(listTexts,
            [
                SchemeColors.PanelBackground, ControlKeys.InputBackground, ControlKeys.HoverBackground, ControlKeys.CheckedBackground,
                ControlKeys.ButtonBackground
            ]);
            CheckAll([ControlKeys.Text, SchemeColors.SecondaryText, SchemeColors.ErrorText], [SchemeColors.InvalidRowBackground, SchemeColors.HeaderBackground]);
            double opacity = (double)_dark[SchemeValues.OutdatedOpacity];
            var panel = Get(SchemeColors.PanelBackground);
            foreach (var text in listTexts)
                Check($"{text}, veraltet", Over(Get(text), panel, opacity), panel);

            // Dialoge und Standardelemente
            CheckAll(
                [ControlKeys.Text, SchemeColors.SecondaryText, SchemeColors.ErrorText, SchemeColors.WarningText, SchemeColors.PortOccupiedText, SchemeColors.Link],
                [ControlKeys.WindowBackground]);
            CheckAll(
                [ControlKeys.Text],
                [
                    ControlKeys.PressedBackground, ControlKeys.InputBackground, ControlKeys.MenuBarBackground, ControlKeys.PopupBackground,
                    SchemeColors.ToolbarBackground
                ]);

            // Tastenkürzel im Menü und Zeichnung im Signaldialog sind durchscheinend
            foreach (var background in new[] { ControlKeys.PopupBackground, ControlKeys.HoverBackground })
                Check($"Tastenkürzel auf {background}", Over(Get(ControlKeys.Text), Get(background), 0.7), Get(background));
            foreach (var background in new[] { ControlKeys.InputBackground, ControlKeys.CheckedBackground, ControlKeys.ButtonBackground })
                Check($"Zeichnung auf {background}", Over(Get(ControlKeys.Text), Get(background), 0.65), Get(background));

            // Ausgegraut: absichtlich schwächer, aber zu erkennen
            foreach (var background in new[] { ControlKeys.WindowBackground, ControlKeys.DisabledBackground, ControlKeys.PopupBackground, ControlKeys.InputBackground })
                Check($"Ausgegraut auf {background}", Get(ControlKeys.DisabledText), Get(background), 3);

            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        /// <summary>Gilt auch hell: Farbige Texte müssen auf jeder Hinterlegung lesbar sein, nicht nur auf ihrer eigenen Farbe.</summary>
        [TestMethod]
        [DataRow("LightScheme")]
        [DataRow("DarkScheme")]
        public void Farbige_Texte_sind_lesbar_und_unterscheidbar(string schemeName)
        {
            var scheme = ColorSchemeTests.LoadScheme(schemeName);
            Color Of(ResourceKey key) => ((SolidColorBrush)scheme[key]).Color;
            var backgrounds = new Dictionary<string, Color>
            {
                ["Zeichenfläche"] = Of(SchemeColors.DrawingArea),
                ["Auswahl"] = Of(SchemeColors.SelectionHalo)
            };
            foreach (var color in Enum.GetValues<FrameColor>())
            {
                var (_, fill, title) = SchemeColors.GetFrame(color);
                backgrounds[color.ToString()] = Over(Of(title), Over(Of(fill), Of(SchemeColors.DrawingArea)));
            }

            var texts = Enum.GetValues<TextColor>();
            var problems = (
                from text in texts
                from background in backgrounds
                let contrast = Contrast(Of(SchemeColors.GetText(text)), background.Value)
                where contrast < cMinTextContrast
                select $"{text} auf {background.Key}: {contrast:0.00}").ToList();
            problems.AddRange(
                from a in texts
                from b in texts
                where a < b
                let distance = Distance(Of(SchemeColors.GetText(a)), Of(SchemeColors.GetText(b)))
                where distance < 20
                select $"{a} und {b}: Abstand {distance:0}");

            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [TestMethod]
        public void Linien_heben_sich_vom_Hintergrund_ab()
        {
            foreach (var background in new[] { SchemeColors.DrawingArea, SchemeColors.SelectionHalo })
            {
                foreach (var line in new[] { SchemeColors.WireDriven, SchemeColors.WireUndriven, SchemeColors.WireFeedback, SchemeColors.GateOutline, SchemeColors.SelectionOutline })
                    Assert.IsGreaterThanOrEqualTo(cMinLineContrast, Contrast(Get(line), Get(background)), $"{line} auf {background}");
            }

            foreach (var line in new[] { SchemeColors.ActionPreview, SchemeColors.ActionRefused, SchemeColors.DeletionPreview, SchemeColors.SignalFlagWarningOutline })
                Assert.IsGreaterThanOrEqualTo(cMinLineContrast, Contrast(Get(line), Get(SchemeColors.DrawingArea)), $"{line}");

            foreach (var color in Enum.GetValues<GateColor>())
                Assert.IsGreaterThanOrEqualTo(cMinLineContrast, Contrast(Get(SchemeColors.GateSymbolLine), Get(SchemeColors.GetGate(color))), color.ToString());

            foreach (var line in new[] { ControlKeys.ActiveBorder, SchemeColors.InvalidInputOutline, SchemeColors.FocusOutline })
                Assert.IsGreaterThanOrEqualTo(cMinLineContrast, Contrast(Get(line), Get(ControlKeys.WindowBackground)), $"{line}");
        }

        [TestMethod]
        public void Zustaende_sind_unterscheidbar()
        {
            AssertDistinct(20, SchemeColors.WireDriven, SchemeColors.WireUndriven, SchemeColors.WireFeedback, SchemeColors.ActionPreview,
                SchemeColors.ActionRefused, SchemeColors.SelectionHalo);
            AssertDistinct(20, SchemeColors.WireDriven, SchemeColors.SelectionOutline, SchemeColors.ActionRefused, SchemeColors.WireUndriven);
            AssertDistinct(20, ControlKeys.Text, SchemeColors.ErrorText, SchemeColors.WarningText, SchemeColors.SuccessText, SchemeColors.Link);
            AssertDistinct(20, ControlKeys.ButtonBorder, ControlKeys.ActiveBorder, SchemeColors.InvalidInputOutline);
            AssertDistinct(6, ControlKeys.ButtonBackground, ControlKeys.HoverBackground, ControlKeys.PressedBackground);
            AssertDistinct(8, Enum.GetValues<GateColor>().Select(SchemeColors.GetGate).ToArray());
        }

        private void AssertDistinct(double min, params ResourceKey[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                for (int j = 0; j < i; j++)
                    Assert.IsGreaterThanOrEqualTo(min, Distance(Get(keys[i]), Get(keys[j])), $"{keys[j]} und {keys[i]}");
            }
        }
    }
}
