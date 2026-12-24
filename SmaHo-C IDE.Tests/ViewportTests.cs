using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Ausschnitt der Seiten beim ersten Anzeigen, in einem unsichtbaren Fenster mit echtem Layout.</summary>
    [STATestClass]
    public class ViewportTests
    {
        private static void ProcessLayout() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        [TestMethod]
        public void Jede_Seite_wird_beim_ersten_Anzeigen_eingepasst()
        {
            var tabs = new TabControl();
            using var window = new HwndSource(new HwndSourceParameters("Test", 800, 600) { WindowStyle = 0 }) { RootVisual = tabs };
            var editor = new SchematicEditor(tabs);
            ProcessLayout();

            editor.LoadProject(new ProjectDocument
            {
                Pages = Enumerable.Range(0, 3).Select(i => new PageDocument
                {
                    Title = "Seite",
                    Gates =
                    [
                        new GateDocument { Key = 0, Type = GateType.And, Id = 2 * i },
                        new GateDocument { Key = 1, Type = GateType.And, Id = 2 * i + 1, X = 3000, Y = 2000 }
                    ]
                }).ToList()
            });

            for (int i = 0; i < 3; i++)
            {
                tabs.SelectedIndex = i;
                ProcessLayout();

                var viewport = editor.CurrentPage.Viewport;
                Assert.IsLessThan(0.5, viewport.Zoom, $"Seite {i + 1}");
                var visible = new Rect(viewport.Surface.RenderSize);
                foreach (var gate in viewport.Canvas.Children.OfType<LogicGateBaseControl>())
                    Assert.IsTrue(visible.Contains(gate.TranslatePoint(new Point(), viewport.Surface)), $"Seite {i + 1}");
            }
        }
    }
}
