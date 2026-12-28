using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Views.Controls;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Printing
{
    /// <summary>
    /// Zeichnet die Seiten eines Projekts für die Ausgabe. Dazu entsteht aus dem Projektmodell eine eigene, nie angezeigte
    /// Kopie des Schaltplans: Auswahl, Griffe, Vorschau und Raster kommen darin nicht vor, und der Editor bleibt unberührt.
    /// </summary>
    public static class PageRenderer
    {
        /// <summary>Braucht einen STA-Thread mit eigenem Dispatcher (<see cref="Helper.StaTask"/>), damit die Oberfläche frei bleibt.</summary>
        /// <exception cref="InvalidDataException">Das Projekt ist fehlerhaft.</exception>
        public static IReadOnlyList<PrintPage> Render(PrintSource source, CancellationToken cancellation = default)
        {
            // Standardeinstellungen und Druckfarben statt der Einstellungen und des Farbschemas des Benutzers
            var tabs = new IsolatedTabControl { Resources = PrintColors.CreateResources() };
            new SchematicEditor(tabs).LoadProject(source.Document, source.WireOrders);
            cancellation.ThrowIfCancellationRequested();

            // Datenbindungen und Bögen an Kreuzungen werden erst über den Dispatcher berechnet
            ProcessPending();

            var pages = new List<PrintPage>();
            foreach (var viewport in tabs.Items.OfType<TabItem>().Select(t => t.Content).OfType<SchematicViewport>())
            {
                cancellation.ThrowIfCancellationRequested();
                viewport.Measure(new Size(100, 100));
                viewport.Arrange(new Rect(0, 0, 100, 100));
                viewport.UpdateLayout();

                pages.Add(new PrintPage(pages.Count + 1, source.Document.Pages[pages.Count].Title, GetElements(viewport.Canvas)));
            }

            return pages;
        }

        /// <summary>
        /// Sucht Stile und Farben nur bei sich selbst und bei Windows, nie bei der App: Dort liegen die Stile des dunklen Designs,
        /// und sie gehören zum Thread der Oberfläche.
        /// </summary>
        private sealed class IsolatedTabControl : TabControl
        {
            public IsolatedTabControl()
            {
                InheritanceBehavior = InheritanceBehavior.SkipToThemeNext;
            }
        }

        private static void ProcessPending() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static List<PrintElement> GetElements(Canvas canvas)
        {
            var elements = new List<PrintElement>();
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(canvas); i++)
            {
                if (GetDrawing((Visual)VisualTreeHelper.GetChild(canvas, i)) is not { } drawing || drawing.Bounds.IsEmpty)
                    continue;

                drawing.Freeze();
                elements.Add(new PrintElement(drawing, drawing.Bounds));
            }

            return elements;
        }

        /// <summary>Zeichnung eines Elements samt Unterelementen in den Koordinaten seines Besitzers; null, wenn nichts zu sehen ist.</summary>
        private static DrawingGroup? GetDrawing(Visual visual)
        {
            if (visual is UIElement { Visibility: not Visibility.Visible })
                return null;

            var group = new DrawingGroup();
            if (VisualTreeHelper.GetDrawing(visual) is { } own)
                group.Children.Add(own);

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
            {
                if (VisualTreeHelper.GetChild(visual, i) is Visual child && GetDrawing(child) is { } drawing)
                    group.Children.Add(drawing);
            }

            if (group.Children.Count == 0)
                return null;

            var matrix = VisualTreeHelper.GetTransform(visual)?.Value ?? Matrix.Identity;
            var offset = VisualTreeHelper.GetOffset(visual);
            matrix.Translate(offset.X, offset.Y);
            if (!matrix.IsIdentity)
                group.Transform = new MatrixTransform(matrix);
            group.ClipGeometry = VisualTreeHelper.GetClip(visual);
            group.Opacity = VisualTreeHelper.GetOpacity(visual);
            return group;
        }
    }
}
