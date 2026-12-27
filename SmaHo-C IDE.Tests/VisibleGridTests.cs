using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Sichtbares Raster: Abstand je Zoomstufe, Lage und Verhalten als reine Anzeige.</summary>
    [STATestClass]
    public class VisibleGridTests
    {
        private static readonly GridDisplaySettings Lines = new() { Style = GridDisplayStyle.Lines };

        [TestMethod]
        [DataRow(2.5, 8.0, 1)]
        [DataRow(2.5, 1.0, 1)]
        [DataRow(2.5, 0.8, 1)]
        [DataRow(2.5, 0.79, 2)]
        [DataRow(2.5, 0.4, 2)]
        [DataRow(2.5, 0.39, 5)]
        [DataRow(2.5, 0.1, 10)]
        [DataRow(10, 0.1, 2)]
        [DataRow(0.025, 8.0, 10)]
        [DataRow(0.025, 1.0, 100)]
        [DataRow(0.025, 0.1, 1000)]
        public void Beim_Herauszoomen_wird_nur_jede_nte_Linie_gezeigt(double stepMillimeters, double zoom, int expected)
        {
            Assert.AreEqual(expected, GridSpacing.GetInterval(stepMillimeters * DrawingGrid.UnitsPerMillimeter, zoom));
        }

        [TestMethod]
        public void Abstand_ist_bei_jedem_Zoom_gross_genug_aber_nicht_groesser_als_noetig()
        {
            foreach (double step in DrawingGrid.AvailableStepsMillimeters.Select(s => s * DrawingGrid.UnitsPerMillimeter))
            {
                for (double zoom = SchematicViewport.MinZoom; zoom <= SchematicViewport.MaxZoom; zoom *= 1.03)
                {
                    int interval = GridSpacing.GetInterval(step, zoom);
                    double distance = step * zoom * interval;
                    Assert.IsGreaterThanOrEqualTo(GridSpacing.MinScreenDistance - 1e-6, distance);
                    if (interval > 1)
                        Assert.IsLessThan(2.5 * GridSpacing.MinScreenDistance, distance);
                }
            }
        }

        [TestMethod]
        [DataRow(0, 0)]
        [DataRow(3, 14)]
        [DataRow(10, 0)]
        [DataRow(-3, 6)]
        [DataRow(-10, 0)]
        [DataRow(-13, 6)]
        [DataRow(-99_997, 14)]
        public void Linien_liegen_auch_bei_negativen_Koordinaten_auf_dem_Raster(double origin, double expected)
        {
            Assert.AreEqual(expected, GridSpacing.GetFirstLine(origin, distance: 10, zoom: 2), 1e-6);
        }

        private static SchematicViewport CreateViewport(double step, GridDisplaySettings display)
        {
            var viewport = new SchematicViewport();
            viewport.SetGrid(step, display);
            Layout(viewport);
            return viewport;
        }

        private static void Layout(FrameworkElement element)
        {
            element.Measure(new Size(300, 200));
            element.Arrange(new Rect(0, 0, 300, 200));
            element.UpdateLayout();
        }

        /// <summary>Helligkeit der Bildpunkte einer Zeile bzw. des ganzen Bildes, wie sie auf dem Bildschirm erscheinen.</summary>
        private static byte[,] Render(SchematicViewport viewport)
        {
            Layout(viewport);
            const int width = 240, height = 150;
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(viewport.GridLayer);
            var bytes = new byte[width * height * 4];
            bitmap.CopyPixels(bytes, width * 4, 0);

            var pixels = new byte[width, height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    pixels[x, y] = bytes[(y * width + x) * 4];
            return pixels;
        }

        private static List<int> DarkColumns(byte[,] pixels, int y) =>
            Enumerable.Range(0, pixels.GetLength(0)).Where(x => pixels[x, y] < 0xEF).ToList();

        private static bool IsNear(double position, IEnumerable<int> pixels) => pixels.Any(p => Math.Abs(p + 0.5 - position) <= 1.0);

        [TestMethod]
        [DataRow(GridDisplayStyle.Lines)]
        [DataRow(GridDisplayStyle.Dots)]
        public void Gezeichnetes_Raster_folgt_Zoom_und_Verschieben(GridDisplayStyle style)
        {
            var viewport = CreateViewport(20, new GridDisplaySettings { Style = style });

            foreach (var (scrollX, scrollY, zoom) in new[] { (0.0, 0.0, 1.0), (-737.0, -411.0, 1.0), (55.0, 23.0, 1.44), (-300.0, 90.0, 0.5) })
            {
                viewport.ZoomToCenter(zoom);
                viewport.ScrollBy(scrollX, scrollY);
                var pixels = Render(viewport);

                // Zu jeder Rasterkoordinate im Bild muss dort etwas gezeichnet sein, dazwischen nichts
                var toScreen = viewport.Canvas.RenderTransform;
                var inverse = toScreen.Inverse;
                double left = Math.Ceiling(inverse.Transform(new Point(5, 5)).X / 20) * 20;
                double top = Math.Ceiling(inverse.Transform(new Point(5, 5)).Y / 20) * 20;
                var first = toScreen.Transform(new Point(left, top));
                double spacing = 20 * zoom;

                int row = (int)Math.Floor(first.Y);
                var columns = Enumerable.Range(Math.Max(0, row - 1), 3).SelectMany(y => DarkColumns(pixels, y)).Distinct().ToList();
                int blankRow = (int)Math.Floor(first.Y + spacing / 2);
                var blankRowColumns = DarkColumns(pixels, blankRow);
                for (double x = first.X; x < 235; x += spacing)
                {
                    Assert.IsTrue(IsNear(x, columns), $"Zoom {zoom}, x = {x}");
                    Assert.IsFalse(IsNear(x + spacing / 2, blankRowColumns), $"Zoom {zoom}, zwischen den Linien bei {x}");
                }
            }
        }

        [TestMethod]
        public void Ausgeschaltetes_Raster_zeichnet_nur_den_Hintergrund()
        {
            var pixels = Render(CreateViewport(20, new GridDisplaySettings { IsVisible = false }));

            Assert.IsTrue(pixels.Cast<byte>().All(p => p == 0xEF));
        }

        [TestMethod]
        public void Raster_folgt_Rastermass_und_Einstellungen_auf_allen_Seiten()
        {
            var tabs = new TabControl();
            var editor = new SchematicEditor(tabs);
            editor.LoadProject(new ProjectDocument { Pages = [new PageDocument { Title = "1" }, new PageDocument { Title = "2" }] });
            List<GridLayer> Layers() => tabs.Items.OfType<TabItem>().Select(t => t.Content).OfType<SchematicViewport>().Select(v => v.GridLayer).ToList();

            Assert.HasCount(2, Layers());
            Assert.IsTrue(Layers().All(l => l.LineDistance == 10));

            editor.GridStepMillimeters = 5;
            Assert.IsTrue(Layers().All(l => l.LineDistance == 20));

            editor.ApplyAppSettings(new AppSettings { GridDisplay = Lines });
            Assert.IsTrue(Layers().All(l => l.DisplayStyle == GridDisplayStyle.Lines));

            // Neue Seiten und durch Undo neu aufgebaute Seiten übernehmen die Darstellung
            tabs.SelectedIndex = 2;
            Assert.HasCount(3, Layers());
            Assert.IsTrue(Layers().All(l => l is { DisplayStyle: GridDisplayStyle.Lines, LineDistance: 20 }));
            editor.Undo();
            editor.Redo();
            Assert.HasCount(3, Layers());
            Assert.IsTrue(Layers().All(l => l is { DisplayStyle: GridDisplayStyle.Lines, LineDistance: 20 }));

            editor.ApplyAppSettings(new AppSettings { GridDisplay = new GridDisplaySettings { IsVisible = false } });
            Assert.IsTrue(Layers().All(l => l.LineDistance == null));
        }

        [TestMethod]
        public void Raster_ist_reine_Anzeige()
        {
            // Trefferprüfung gelingt nur in einem (hier unsichtbaren) Fenster
            var viewport = new SchematicViewport();
            using var window = new HwndSource(new HwndSourceParameters("Test", 300, 200) { WindowStyle = 0 }) { RootVisual = viewport };
            viewport.SetGrid(20, Lines);
            Layout(viewport);
            Assert.AreSame(viewport.Surface, viewport.InputHitTest(new Point(40, 40)));
            Assert.IsTrue(VisualTreeHelper.GetDescendantBounds(viewport.Canvas).IsEmpty);

            var editor = new SchematicEditor(new TabControl());
            string before = ProjectSerializer.Serialize(editor.ExportProject());
            editor.ApplyAppSettings(new AppSettings { GridDisplay = Lines });
            Assert.AreEqual(before, ProjectSerializer.Serialize(editor.ExportProject()));
            Assert.IsFalse(editor.IsModified);
        }
    }
}
