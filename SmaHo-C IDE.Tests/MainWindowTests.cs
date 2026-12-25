using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Windows;
using System.Windows.Controls;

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
    }
}
