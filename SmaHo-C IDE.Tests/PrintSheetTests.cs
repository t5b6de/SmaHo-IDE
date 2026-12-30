using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Printing;
using SmaHo_C_IDE.Views.Coloring;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>
    /// Seitenaufteilung, gezeichnete Blätter und PDF-Datei. Die PDF-Tests benutzen den Windows-Drucker
    /// "Microsoft Print to PDF" mit fester Zieldatei; auf Papier oder andere Drucker geht nie etwas.
    /// </summary>
    [STATestClass]
    public sealed class PrintSheetTests : IDisposable
    {
        private static readonly SheetFormat A4 = new(PaperFormat.A4, IsLandscape: true, ShowTitleBlock: true);
        private static readonly DateTime Date = new(2026, 3, 9);

        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;

        public void Dispose() => Directory.Delete(_folder, recursive: true);

        /// <summary>Seite mit einem Rechteck ohne Linie, dessen Maße genau stimmen.</summary>
        private static PrintPage Page(double width, double height, double x = 0, double y = 0, int number = 1)
        {
            var drawing = new GeometryDrawing(Brushes.Black, null, new RectangleGeometry(new Rect(x, y, width, height)));
            drawing.Freeze();
            return new PrintPage(number, $"Seite {number}", [new PrintElement(drawing, drawing.Bounds)]);
        }

        private static PrintPage EmptyPage(int number) => new(number, "Leer", []);

        private static PrintSheet Fit(PrintPage page, SheetFormat? format = null) => SheetLayout.Create([page], format ?? A4, null).Single();

        // ---- Aufteilung und Maßstab ----

        [TestMethod]
        [DataRow(PaperFormat.A4, 297.0, 210.0)]
        [DataRow(PaperFormat.A3, 420.0, 297.0)]
        [DataRow(PaperFormat.A2, 594.0, 420.0)]
        [DataRow(PaperFormat.A1, 841.0, 594.0)]
        public void Blatt_hat_Papiergroesse_und_alles_liegt_innerhalb_der_Raender(PaperFormat paper, double width, double height)
        {
            Assert.AreEqual(new Size(width, height), new SheetFormat(paper, true, true).PaperSize);
            Assert.AreEqual(new Size(height, width), new SheetFormat(paper, false, true).PaperSize);

            foreach (bool isLandscape in new[] { true, false })
            {
                var format = new SheetFormat(paper, isLandscape, true);
                var inner = Rect.Inflate(new Rect(format.PaperSize), -9.999, -9.999);
                Assert.IsTrue(inner.Contains(format.DrawingArea));
                Assert.IsTrue(inner.Contains(format.TitleBlock));
                Assert.IsLessThan(format.TitleBlock.Top, format.DrawingArea.Bottom);
                Assert.IsGreaterThan(format.DrawingArea.Height, (format with { ShowTitleBlock = false }).DrawingArea.Height);
            }
        }

        [TestMethod]
        public void Einpassen_vergroessert_nie_und_zentriert()
        {
            var sheet = Fit(Page(100, 60, x: -500, y: 200));

            Assert.AreEqual(1, sheet.ScaleDenominator);
            Assert.AreEqual("1:1", sheet.ScaleText);
            Assert.AreEqual(1, sheet.PartCount);
            var center = sheet.VisibleArea.TopLeft + new Vector(sheet.VisibleArea.Width, sheet.VisibleArea.Height) / 2;
            Assert.AreEqual(-450, center.X, 1e-6);
            Assert.AreEqual(230, center.Y, 1e-6);
        }

        [TestMethod]
        public void Eins_zu_eins_entspricht_vier_Einheiten_je_Millimeter()
        {
            // 40 Einheiten = 10 mm = 10 / 25,4 * 96 WPF-Einheiten
            var drawing = SheetRenderer.Render(Fit(Page(40, 40), A4 with { ShowTitleBlock = false }), "P", Date);

            Assert.AreEqual(10 / 25.4 * 96, drawing.Bounds.Width, 1e-3);
            Assert.AreEqual(10 / 25.4 * 96, drawing.Bounds.Height, 1e-3);
        }

        [TestMethod]
        [DataRow(5000.0, 100.0)]
        [DataRow(100.0, 5000.0)]
        [DataRow(1108.1, 10.0)]
        [DataRow(150_000.0, 90_000.0)]
        public void Einpassen_zeigt_alles_auf_einem_Blatt_im_angegebenen_Massstab(double width, double height)
        {
            var page = Page(width, height);
            var sheet = Fit(page);

            Assert.IsTrue(Rect.Inflate(sheet.VisibleArea, 1e-6, 1e-6).Contains(page.Bounds));
            Assert.IsGreaterThan(1, sheet.ScaleDenominator);

            // Der gerundete Text im Schriftfeld ist der wirklich benutzte Maßstab
            Assert.AreEqual(sheet.ScaleDenominator, double.Parse(sheet.ScaleText[2..], CultureInfo.CurrentCulture), 1e-9);

            // Und er ist nicht kleiner als nötig
            var smaller = SheetLayout.GetVisibleSize(A4, sheet.ScaleDenominator - 0.011);
            Assert.IsTrue(smaller.Width < width || smaller.Height < height);
        }

        [TestMethod]
        public void Fester_Massstab_verteilt_lueckenlos_auf_mehrere_Blaetter()
        {
            var area = SheetLayout.GetVisibleSize(A4, 1);
            var page = Page(area.Width * 2.5, area.Height * 1.5, x: -300, y: 70);

            var sheets = SheetLayout.Create([page], A4, 1);

            Assert.HasCount(6, sheets);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5, 6 }, sheets.Select(s => s.Part).ToList());
            Assert.IsTrue(sheets.All(s => s.PartCount == 6 && s.Count == 6 && s.ScaleDenominator == 1));
            for (int i = 0; i < 6; i++)
            {
                Assert.AreEqual(sheets[0].Origin.X + i % 3 * area.Width, sheets[i].Origin.X, 1e-6);
                Assert.AreEqual(sheets[0].Origin.Y + i / 3 * area.Height, sheets[i].Origin.Y, 1e-6);
            }

            var covered = sheets.Aggregate(Rect.Empty, (all, s) => Rect.Union(all, s.VisibleArea));
            Assert.IsTrue(covered.Contains(page.Bounds));
        }

        [TestMethod]
        public void Genau_passender_Inhalt_braucht_kein_zweites_Blatt()
        {
            var area = SheetLayout.GetVisibleSize(A4, 2);

            Assert.HasCount(1, SheetLayout.Create([Page(area.Width, area.Height)], A4, 2));
            Assert.HasCount(2, SheetLayout.Create([Page(area.Width + 1, area.Height)], A4, 2));
        }

        [TestMethod]
        public void Leere_Seiten_ergeben_kein_Blatt_und_zaehlen_nicht_mit()
        {
            var sheets = SheetLayout.Create([EmptyPage(1), Page(10, 10, number: 2), EmptyPage(3), Page(9000, 10, number: 4)], A4, 5);

            CollectionAssert.AreEqual(new[] { 2, 4, 4 }, sheets.Select(s => s.Page.Number).ToList());
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, sheets.Select(s => s.Number).ToList());
            Assert.IsTrue(sheets.All(s => s.Count == 3));
            Assert.IsEmpty(SheetLayout.Create([EmptyPage(1)], A4, null));
        }

        [TestMethod]
        public void Zu_viele_Blaetter_werden_abgelehnt()
        {
            var error = Assert.ThrowsExactly<InvalidOperationException>(() => SheetLayout.Create([Page(200_000, 200_000)], A4, 1));
            StringAssert.Contains(error.Message, "500");

            Assert.HasCount(1, SheetLayout.Create([Page(200_000, 200_000)], A4, null));
        }

        // ---- Schriftfeld ----

        [TestMethod]
        public void Schriftfeld_nennt_Projekt_Seite_Blatt_Massstab_und_Datum()
        {
            var sheet = SheetLayout.Create([Page(10, 10), Page(9000, 10, number: 2)], A4, 5)[1];

            var cells = SheetRenderer.GetTitleBlockCells(sheet, "Haus", Date);

            CollectionAssert.AreEqual(
                new[] { "Projekt=Haus", "Zeichnung (Teil 1 von 2)=2: Seite 2", "Blatt=2 von 3", "Maßstab=1:5", "Datum=09.03.2026" },
                cells.Select(c => $"{c.Label}={c.Value}").ToList());
            Assert.AreEqual(1, cells.Sum(c => c.Share), 1e-9);
        }

        [TestMethod]
        public void Schriftfeld_steht_im_Blatt_und_laesst_sich_abschalten()
        {
            string with = GetText(SheetRenderer.Render(Fit(Page(10, 10)), "Haus", Date));
            StringAssert.Contains(with, "Haus");
            StringAssert.Contains(with, "1 von 1");
            StringAssert.Contains(with, "09.03.2026");

            Assert.AreEqual("", GetText(SheetRenderer.Render(Fit(Page(10, 10), A4 with { ShowTitleBlock = false }), "Haus", Date)));
        }

        [TestMethod]
        public void Lange_Namen_bleiben_in_ihrem_Feld()
        {
            string name = string.Concat(Enumerable.Repeat("Sehr langer Name ", 30));
            var page = new PrintPage(1, name, Page(10, 10).Elements);
            foreach (var paper in Enum.GetValues<PaperFormat>())
            {
                var format = new SheetFormat(paper, false, true);
                var bounds = SheetRenderer.Render(Fit(page, format), name, Date).Bounds;
                Assert.IsLessThan(new Rect(format.PaperSizeInDips).Right - 9.8 * SheetFormat.DipsPerMillimeter, bounds.Right);
            }
        }

        // ---- Zeichnen ----

        private static ProjectDocument CreateSample() => new()
        {
            IoNames = [new IoNameDocument { Type = GateType.DIn, Id = 0, Name = "Taster" }],
            Pages =
            [
                new PageDocument
                {
                    Title = "Flur",
                    Gates =
                    [
                        new GateDocument { Key = 0, Type = GateType.DIn, Id = 0, X = 0, Y = 0 },
                        new GateDocument { Key = 1, Type = GateType.DIn, Id = 1, X = 0, Y = 200 },
                        new GateDocument { Key = 2, Type = GateType.And, Id = 0, X = 300, Y = 0 },
                        new GateDocument { Key = 3, Type = GateType.And, Id = 1, X = 300, Y = 200 },
                        new GateDocument { Key = 4, Type = GateType.SignalSource, Signal = "Licht", X = 500, Y = 0 }
                    ],
                    // Die beiden Leitungen kreuzen sich bei (200, 220)
                    Nets =
                    [
                        Net(0, 3, new(80, 40), new(200, 40), new(200, 260), new(300, 260)),
                        Net(1, 2, new(80, 240), new(150, 240), new(150, 220), new(240, 220), new(240, 60), new(300, 60))
                    ],
                    Frames = [new FrameDocument { X = -20, Y = -40, Width = 450, Height = 400, Title = "Rahmentitel" }],
                    Texts = [new TextDocument { X = 0, Y = 400, Text = "Hinweis" }]
                },
                new PageDocument { Title = "Leer" },
                new PageDocument { Title = "Bad", Gates = [new GateDocument { Type = GateType.SignalTarget, Signal = "Licht" }] }
            ]
        };

        private static NetDocument Net(int from, int to, params PointDocument[] points) => new()
        {
            Segments =
            [
                new SegmentDocument
                {
                    From = new EndpointDocument { Gate = from, Pin = 0 },
                    To = new EndpointDocument { Gate = to, Pin = points[^1].Y % 200 / 20 is 1 ? 0 : points[^1].Y % 200 == 60 ? 2 : 1 },
                    Points = [.. points]
                }
            ]
        };

        private static IReadOnlyList<PrintPage> RenderSample(string wireOrder = "") =>
            StaTask.Run(() => PageRenderer.Render(new PrintSource(CreateSample(), [wireOrder, "", ""], 0, "Haus"))).GetAwaiter().GetResult();

        private static IEnumerable<Drawing> Flatten(Drawing drawing) =>
            drawing is DrawingGroup group ? group.Children.SelectMany(Flatten) : [drawing];

        private static string GetText(Drawing drawing) =>
            string.Join("|", Flatten(drawing).OfType<GlyphRunDrawing>().Select(g => string.Concat(g.GlyphRun.Characters)));

        [TestMethod]
        public void Seiten_enthalten_Gatter_Namen_Rahmen_Texte_und_Signale()
        {
            var pages = RenderSample();

            CollectionAssert.AreEqual(new[] { "1: Flur", "2: Leer", "3: Bad" }, pages.Select(p => p.Label).ToList());
            CollectionAssert.AreEqual(new[] { false, true, false }, pages.Select(p => p.IsEmpty).ToList());
            string text = string.Join("|", pages[0].Elements.Select(e => GetText(e.Drawing)));
            foreach (string part in new[] { "Taster", "I0", "B1", "Rahmentitel", "Hinweis", "Licht", "Bad" })
                StringAssert.Contains(text, part);
            StringAssert.Contains(GetText(pages[2].Elements.Single().Drawing), "Flur");

            // Lage in Zeicheneinheiten: Der Rahmen reicht mit halber Linienstärke am weitesten nach links oben
            Assert.AreEqual(-20.75, pages[0].Bounds.X, 1e-6);
            Assert.AreEqual(-40.75, pages[0].Bounds.Y, 1e-6);
        }

        [TestMethod]
        public void Rahmentitel_wird_mit_Lage_und_allen_Zeilen_gedruckt()
        {
            var project = new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Flur",
                        Frames =
                        [
                            new FrameDocument
                            {
                                Width = 300, Height = 200, Title = "Oben\nUnten", TitlePosition = FrameTitlePosition.BottomRight, WrapTitle = true
                            }
                        ]
                    }
                ]
            };

            var pages = StaTask.Run(() => PageRenderer.Render(new PrintSource(project, [""], 0, "Haus"))).GetAwaiter().GetResult();

            var drawing = pages[0].Elements.Single().Drawing;
            Assert.AreEqual("Oben|Unten", GetText(drawing));
            foreach (var line in Flatten(drawing).OfType<GlyphRunDrawing>())
                Assert.IsTrue(new Rect(200, 150, 100, 50).Contains(line.Bounds), line.Bounds.ToString());
        }

        [TestMethod]
        public void Ausgabe_enthaelt_weder_Bilder_noch_Farben_der_Oberflaeche()
        {
            var uiColors = new[] { SchemeColors.SelectionOutline, SchemeColors.SelectionHalo, SchemeColors.SelectionBand, SchemeColors.DrawingArea, SchemeColors.GridDot, SchemeColors.GridLine }
                .Select(k => ((SolidColorBrush)new FrameworkElement().FindResource(k)).Color).ToHashSet();

            var drawings = RenderSample().SelectMany(p => p.Elements).SelectMany(e => Flatten(e.Drawing)).ToList();

            Assert.IsTrue(drawings.All(d => d is GeometryDrawing or GlyphRunDrawing));
            foreach (var drawing in drawings.OfType<GeometryDrawing>())
            {
                foreach (var brush in new[] { drawing.Brush, drawing.Pen?.Brush }.OfType<Brush>())
                    Assert.DoesNotContain(((SolidColorBrush)brush).Color, uiColors);
            }
        }

        [TestMethod]
        public void Kreuzungsbogen_liegt_wie_im_Editor_auf_der_zuletzt_gezeichneten_Leitung()
        {
            // Kreuzung bei (200, 220): Der Bogen einer waagerechten Leitung geht nach oben, der einer senkrechten nach rechts.
            // Geprüft wird je eine Stelle, die der andere Bogen nicht berührt
            var above = new Point(197.17, 217.17);
            var right = new Point(202.83, 222.83);
            var pages = RenderSample("1 2");
            Assert.IsTrue(HasLineAt(pages, above));
            Assert.IsFalse(HasLineAt(pages, right));

            pages = RenderSample("2 1");
            Assert.IsFalse(HasLineAt(pages, above));
            Assert.IsTrue(HasLineAt(pages, right));

            // Nur Leitungen haben keine Füllung und erstrecken sich über beide Richtungen
            static bool HasLineAt(IReadOnlyList<PrintPage> pages, Point point) => pages[0].Elements
                .SelectMany(e => Flatten(e.Drawing)).OfType<GeometryDrawing>()
                .Any(d => d.Brush == null && d.Pen != null && d.Bounds.Width > 100 && d.Geometry.StrokeContains(d.Pen, point));
        }

        [TestMethod]
        public void Geteilte_Blaetter_enthalten_nur_ihren_Ausschnitt()
        {
            var pages = RenderSample();
            var tiny = new SheetFormat(PaperFormat.A4, false, false);
            var far = pages[0].Elements.Concat([new PrintElement(Page(10, 10, x: 1500).Elements[0].Drawing, new Rect(1500, 0, 10, 10))]).ToList();

            var sheets = SheetLayout.Create([new PrintPage(1, "Flur", far)], tiny, 1);

            Assert.HasCount(3, sheets);
            StringAssert.Contains(GetText(SheetRenderer.Render(sheets[0], "Haus", Date)), "Taster");
            Assert.AreEqual("", GetText(SheetRenderer.Render(sheets[2], "Haus", Date)));
        }

        // ---- PDF ----

        private PrintJob CreateJob(SheetFormat? format = null)
        {
            format ??= A4;
            return new PrintJob("Häuschen", Date, format, SheetLayout.Create(RenderSample(), format, null));
        }

        private static void RequirePdfPrinter()
        {
            if (PdfFilePrinter.FindPrinter() == null)
                Assert.Inconclusive("Der Windows-Drucker \"Microsoft Print to PDF\" fehlt auf diesem Rechner.");
        }

        [TestMethod]
        [DataRow(PaperFormat.A4, true, 297, 210)]
        [DataRow(PaperFormat.A1, false, 594, 841)]
        public void Pdf_hat_alle_Blaetter_in_Papiergroesse_und_ersetzt_die_vorhandene_Datei(PaperFormat paper, bool isLandscape, int width, int height)
        {
            RequirePdfPrinter();
            string path = Path.Combine(_folder, "Schaltplan Größe.pdf");
            File.WriteAllText(path, "alt");

            PdfFilePrinter.Save(path, CreateJob(new SheetFormat(paper, isLandscape, true)), CancellationToken.None);

            string content = Encoding.Latin1.GetString(File.ReadAllBytes(path));
            StringAssert.StartsWith(content, "%PDF-");
            var boxes = Regex.Matches(content, @"/MediaBox\s*\[\s*0(?:\.0)?\s+0(?:\.0)?\s+([\d.]+)\s+([\d.]+)");
            Assert.HasCount(2, boxes);
            foreach (Match box in boxes)
            {
                Assert.AreEqual(width, double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture) / 72 * 25.4, 0.1);
                Assert.AreEqual(height, double.Parse(box.Groups[2].Value, CultureInfo.InvariantCulture) / 72 * 25.4, 0.1);
            }

            // Vektoren mit eingebetteten Schriften samt Zeichentabelle (durchsuchbar), keine Bilder
            StringAssert.Contains(content, "/ToUnicode");
            Assert.IsFalse(Regex.IsMatch(content, @"/Subtype\s*/Image"));
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(_folder), "Keine Reste neben der Datei");
        }

        [TestMethod]
        public void Gesperrte_Pdf_Datei_ergibt_verstaendliche_Meldung_und_bleibt_erhalten()
        {
            string path = Path.Combine(_folder, "offen.pdf");
            File.WriteAllText(path, "alt");
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var error = Assert.ThrowsExactly<PrintOutputException>(() => PdfFilePrinter.Save(path, CreateJob(), CancellationToken.None));
                StringAssert.Contains(error.Message, "\"offen.pdf\" ist in einem anderen Programm geöffnet");
            }

            Assert.AreEqual("alt", File.ReadAllText(path));
            Assert.HasCount(1, Directory.GetFiles(_folder));
        }

        [TestMethod]
        public void Schreibgeschuetzte_Pdf_Datei_bleibt_erhalten()
        {
            string path = Path.Combine(_folder, "fest.pdf");
            File.WriteAllText(path, "alt");
            File.SetAttributes(path, FileAttributes.ReadOnly);
            try
            {
                var error = Assert.ThrowsExactly<PrintOutputException>(() => PdfFilePrinter.Save(path, CreateJob(), CancellationToken.None));
                StringAssert.Contains(error.Message, "schreibgeschützt");
                Assert.AreEqual("alt", File.ReadAllText(path));
            }
            finally
            {
                File.SetAttributes(path, FileAttributes.Normal);
            }
        }

        [TestMethod]
        public void Abbruch_und_fehlender_Ordner_lassen_nichts_zurueck()
        {
            RequirePdfPrinter();
            string path = Path.Combine(_folder, "alt.pdf");
            File.WriteAllText(path, "alt");

            Assert.ThrowsExactly<OperationCanceledException>(() => PdfFilePrinter.Save(path, CreateJob(), new CancellationToken(canceled: true)));
            Assert.AreEqual("alt", File.ReadAllText(path));

            Assert.ThrowsExactly<PrintOutputException>(
                () => PdfFilePrinter.Save(Path.Combine(_folder, "fehlt", "x.pdf"), CreateJob(), CancellationToken.None));
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(_folder));
        }
    }
}
