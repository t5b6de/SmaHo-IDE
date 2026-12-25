using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Views.Controls;
using System.Runtime.InteropServices;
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

        [TestMethod]
        public void Menue_und_Tasten_kopieren_schneiden_aus_und_fuegen_ein()
        {
            var window = new MainWindow();
            var editor = (SchematicEditor)window.DataContext;
            var clipboard = new FakeClipboard();
            editor.Clipboard = clipboard;
            editor.LoadProject(new ProjectDocument
            {
                Pages = [new PageDocument { Title = "Bad", Gates = [new GateDocument { Type = GateType.And, Id = 0 }] }]
            });
            Layout(window);
            editor.SelectAll();

            void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Click(window.CopyMenuItem);
            Click(window.PasteMenuItem);
            Assert.AreEqual(2, editor.CurrentPage.GateCount);
            Click(window.CutMenuItem);
            Assert.AreEqual(1, editor.CurrentPage.GateCount);

            using var source = new HwndSource(new HwndSourceParameters("Test", 100, 100) { WindowStyle = 0 });
            bool PressWithControl(UIElement focused, Key key)
            {
                // Gilt nur für diesen Thread, nicht für die Tastatur des Benutzers
                var state = new byte[256];
                state[0x11] = state[0xA2] = 0x80; // Strg und linke Strg-Taste
                SetKeyboardState(state);
                try
                {
                    var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                    focused.RaiseEvent(args);
                    return args.Handled;
                }
                finally
                {
                    SetKeyboardState(new byte[256]);
                }
            }

            var tab = (TabItem)window.PagesTabControl.Items[0];
            var titleBox = ((PageTabHeader)tab.Header).TitleBox;
            clipboard.Text = null;
            editor.SelectAll();
            foreach (var key in new[] { Key.C, Key.X, Key.V })
                Assert.IsFalse(PressWithControl(titleBox, key));
            Assert.IsNull(clipboard.Text);
            Assert.AreEqual(1, editor.CurrentPage.GateCount);

            Assert.IsTrue(PressWithControl(tab, Key.C));
            Assert.IsNotNull(clipboard.Text);
            Assert.IsTrue(PressWithControl(tab, Key.X));
            Assert.AreEqual(0, editor.CurrentPage.GateCount);
            Assert.IsTrue(PressWithControl(tab, Key.V));
            Assert.AreEqual(1, editor.CurrentPage.GateCount);
        }

        [TestMethod]
        public void Neue_Seite_nimmt_dem_Plus_Reiter_den_Fokus_ab()
        {
            var tabs = new TabControl();
            _ = new SchematicEditor(tabs);
            using var source = new HwndSource(new HwndSourceParameters("Test", 800, 600) { WindowStyle = 0 }) { RootVisual = tabs };
            tabs.UpdateLayout();
            var plus = (TabItem)tabs.Items[^1]!;

            plus.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });

            // Bliebe er auf "+", legte WPF bei jeder Rückkehr ins Fenster eine weitere Seite an
            Assert.AreEqual(3, tabs.Items.Count);
            Assert.AreEqual(1, tabs.SelectedIndex);
            Assert.AreSame(tabs.Items[1], Keyboard.FocusedElement);
        }

        [DllImport("user32.dll")]
        private static extern bool SetKeyboardState(byte[] state);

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
