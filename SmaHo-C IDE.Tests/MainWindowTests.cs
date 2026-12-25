using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Hauptfenster, ohne es anzuzeigen.</summary>
    [STATestClass]
    public class MainWindowTests
    {
        [TestMethod]
        public void Beenden_schliesst_ueber_den_normalen_Weg()
        {
            var window = new MainWindow();
            int closingCount = 0;
            bool isClosed = false;
            bool refuse = true;
            window.Closing += (_, e) =>
            {
                closingCount++;
                e.Cancel = refuse;
            };
            window.Closed += (_, _) => isClosed = true;

            // Closing gehört zu OnClosing, in dem auch die Nachfrage steht; ein Abbruch muss wirken
            window.ExitMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.AreEqual(1, closingCount);
            Assert.IsFalse(isClosed);

            refuse = false;
            window.ExitMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.AreEqual(2, closingCount);
            Assert.IsTrue(isClosed);
        }

        [TestMethod]
        public void Menueeintrag_prueft_und_klappt_die_Meldungsliste_auf()
        {
            var window = new MainWindow();
            var editor = (SchematicEditor)window.DataContext;
            Assert.AreEqual(Visibility.Collapsed, Layout(window).ContentArea.Visibility);

            window.CheckSchematicMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

            Assert.IsTrue(editor.Check.IsClean);
            Assert.AreEqual(Visibility.Visible, Layout(window).ContentArea.Visibility);
            Assert.IsFalse(editor.IsModified);
        }

        [TestMethod]
        public void Meldungsliste_springt_bei_Doppelklick_und_Klick_auf_die_Fundstelle()
        {
            var window = new MainWindow();
            var editor = (SchematicEditor)window.DataContext;
            editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument { Title = "Flur" },
                    new PageDocument { Title = "Bad", Gates = [new GateDocument { Type = GateType.And, Id = 0 }] }
                ]
            });
            editor.CheckSchematic();
            var panel = Layout(window);
            var item = (ListBoxItem)panel.MessageList.ItemContainerGenerator.ContainerFromIndex(0);

            item.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });
            Assert.AreEqual(1, window.PagesTabControl.SelectedIndex);

            window.PagesTabControl.SelectedIndex = 0;
            var button = FindChild<Button>(item)!;
            Assert.AreEqual("B0 (Seite 2: Bad)", button.Content);

            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.AreEqual(1, window.PagesTabControl.SelectedIndex);
        }

        [TestMethod]
        public void Entf_loescht_die_Auswahl_aber_nicht_beim_Schreiben_im_Textfeld()
        {
            var window = new MainWindow();
            var editor = (SchematicEditor)window.DataContext;
            editor.LoadProject(new ProjectDocument
            {
                Pages = [new PageDocument { Title = "Bad", Gates = [new GateDocument { Type = GateType.And, Id = 0 }] }]
            });
            Layout(window);
            using var source = new HwndSource(new HwndSourceParameters("Test", 100, 100) { WindowStyle = 0 });
            void PressDelete(UIElement focused) =>
                focused.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Delete) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

            var tab = (TabItem)window.PagesTabControl.Items[0];
            var titleBox = ((PageTabHeader)tab.Header).TitleBox;
            editor.SelectAll();

            PressDelete(titleBox);
            Assert.AreEqual(1, editor.CurrentPage.GateCount);

            PressDelete(tab);
            Assert.AreEqual(0, editor.CurrentPage.GateCount);
        }

        private static CheckResultPanel Layout(MainWindow window)
        {
            // Ohne Fenster ordnet WPF den Inhalt nur auf ausdrücklichen Wunsch an
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(1200, 800));
            content.Arrange(new Rect(0, 0, 1200, 800));
            content.UpdateLayout();
            return window.CheckPanel;
        }

        private static T? FindChild<T>(DependencyObject parent)
            where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if ((child as T ?? FindChild<T>(child)) is { } match)
                    return match;
            }

            return null;
        }
    }
}
