using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Printing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Dialogs;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Druckdialog und Menüeinträge, immer mit <see cref="FakePrintOutput"/> und eigener Einstellungsdatei.</summary>
    [STATestClass]
    public sealed class PrintDialogTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;
        private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;
        private readonly FakePrintOutput _output = new();

        private AppSettingsStore Store => new(Path.Combine(_folder, "settings.json"));

        public PrintDialogTests()
        {
            // Wie im laufenden Programm: Nach dem Warten geht es im Thread der Oberfläche weiter
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        }

        public void Dispose()
        {
            SynchronizationContext.SetSynchronizationContext(_previousContext);
            Directory.Delete(_folder, recursive: true);
        }

        private static T Wait<T>(Task<T> task)
        {
            Wait((Task)task);
            return task.Result;
        }

        private static void Wait(Task task)
        {
            var end = DateTime.UtcNow.AddSeconds(30);
            while (!task.IsCompleted)
            {
                Assert.IsTrue(DateTime.UtcNow < end, "Zeitüberschreitung");
                ProcessPending();
                Thread.Sleep(5);
            }

            task.GetAwaiter().GetResult();
        }

        private static void ProcessPending() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static PageDocument Page(string title, params (double X, double Y)[] gates) => new()
        {
            Title = title,
            Gates = gates.Select((p, i) => new GateDocument { Key = i, Type = GateType.VIn, Id = title.Length * 10 + i, X = p.X, Y = p.Y }).ToList()
        };

        /// <summary>Flur und Garage mit Inhalt, Garage 1:1 über zwei Blätter A4 quer; dazwischen und am Ende je eine leere Seite.</summary>
        private static ProjectDocument CreateSample() => new()
        {
            Pages = [Page("Flur", (0, 0)), Page("Keller"), Page("Garage", (0, 0), (1500, 0)), Page("Dachboden")]
        };

        private PrintViewModel Load(PrintSettings? settings = null, PrintTarget target = PrintTarget.Printer, int currentPage = 0, IPrintOutput? output = null)
        {
            var print = new PrintViewModel(
                new PrintSource(CreateSample(), ["", "", "", ""], currentPage, "Haus"),
                settings ?? new PrintSettings(), target, output ?? _output, new DateTime(2026, 3, 9));
            Wait(print.LoadAsync());
            return print;
        }

        private static string PageTitles(PrintViewModel print) => string.Join(",", print.Sheets.Select(s => s.Page.Title));

        // ---- Umfang, Vorschau, Meldungen ----

        [TestMethod]
        public void Umfang_bestimmt_die_Blaetter_und_nennt_leere_Seiten()
        {
            var print = Load();
            Assert.AreEqual("Flur", PageTitles(print));
            Assert.AreEqual("", print.SkippedText);
            Assert.IsTrue(print.CanExecute);

            print.Scope = PrintScope.AllPages;
            Assert.AreEqual("Flur,Garage", PageTitles(print));
            Assert.AreEqual("2 leere Zeichnungen werden übersprungen: \"2: Keller\", \"4: Dachboden\"", print.SkippedText);

            print.Scope = PrintScope.SelectedPages;
            Assert.AreEqual("Flur", PageTitles(print), "Vorausgewählt ist die aktuelle Zeichnung");
            print.Pages[1].IsSelected = print.Pages[2].IsSelected = true;
            print.Pages[0].IsSelected = false;
            Assert.AreEqual("Garage", PageTitles(print));
            Assert.AreEqual("Leere Zeichnung wird übersprungen: \"2: Keller\"", print.SkippedText);
        }

        [TestMethod]
        public void Ohne_Blaetter_ist_keine_Ausgabe_moeglich()
        {
            var print = Load(currentPage: 1);
            Assert.IsNull(print.Preview);
            Assert.IsFalse(print.CanExecute);
            StringAssert.Contains(print.ErrorText, "leer");

            print.Scope = PrintScope.SelectedPages;
            print.Pages[1].IsSelected = false;
            StringAssert.Contains(print.ErrorText, "keine Zeichnung ausgewählt");

            print.Scope = PrintScope.AllPages;
            Assert.AreEqual("", print.ErrorText);
            Assert.IsTrue(print.CanExecute);
        }

        [TestMethod]
        public void Vorschau_zeigt_das_ganze_Papier_und_blaettert()
        {
            var print = Load(new PrintSettings { Scope = PrintScope.AllPages, FixedScaleDenominator = 1 });
            Assert.AreEqual("Flur,Garage,Garage", PageTitles(print));
            Assert.AreEqual(297.0 / 210, print.Preview!.Width / print.Preview.Height, 1e-3);
            StringAssert.StartsWith(print.SheetText, "Blatt 1 von 3  |  Zeichnung 1: Flur");
            Assert.IsFalse(print.CanShowPrevious);

            print.ShowNext();
            print.ShowNext();
            StringAssert.StartsWith(print.SheetText, "Blatt 3 von 3");
            Assert.IsFalse(print.CanShowNext);

            print.IsLandscape = false;
            Assert.AreEqual(210.0 / 297, print.Preview!.Width / print.Preview.Height, 1e-3);
            print.Scale = PrintViewModel.Scales[0];
            StringAssert.StartsWith(print.SheetText, "Blatt 2 von 2", "Das aktuelle Blatt gibt es nicht mehr");
        }

        [TestMethod]
        public void Drucker_wird_gemerkt_sonst_gilt_der_Standarddrucker()
        {
            Assert.AreEqual("Keller", Load().Printer);
            Assert.AreEqual("Büro", Load(new PrintSettings { PrinterName = "Büro" }).Printer);
            Assert.AreEqual("Keller", Load(new PrintSettings { PrinterName = "Verschrottet" }).Printer);

            _output.Printers = new PrinterList(["Büro"], null);
            Assert.AreEqual("Büro", Load().Printer);
        }

        [TestMethod]
        public void Ohne_Drucker_erscheint_eine_Meldung_Pdf_geht_trotzdem()
        {
            _output.Printers = new PrinterList([], null);

            var print = Load(new PrintSettings { PrinterName = "Büro" });
            Assert.IsFalse(print.CanExecute);
            StringAssert.Contains(print.ErrorText, "kein Drucker eingerichtet");
            Assert.IsNotNull(print.Preview);

            Assert.IsTrue(Load(target: PrintTarget.Pdf).CanExecute);

            _output.Error = new PrintOutputException("Druckdienst aus");
            Assert.AreEqual("Druckdienst aus", Load().ErrorText);
        }

        // ---- Ausgabe ----

        [TestMethod]
        public void Drucken_und_Pdf_bekommen_dieselben_Blaetter()
        {
            var settings = new PrintSettings { Scope = PrintScope.AllPages, FixedScaleDenominator = 1, Paper = PaperFormat.A3, ShowTitleBlock = false };
            var print = Load(settings);
            Assert.IsTrue(Wait(print.ExecuteAsync()));
            var pdf = Load(settings, PrintTarget.Pdf);
            Assert.IsTrue(Wait(pdf.ExecuteAsync("Haus.pdf")));

            Assert.AreEqual("Keller", _output.Printed.Single().Target);
            Assert.AreEqual("Haus.pdf", _output.Saved.Single().Target);
            var (printed, saved) = (_output.Printed[0].Job, _output.Saved[0].Job);
            Assert.AreEqual(new SheetFormat(PaperFormat.A3, true, false), printed.Format);
            Assert.AreEqual(printed.Format, saved.Format);
            CollectionAssert.AreEqual(
                printed.Sheets.Select(s => (s.Page.Number, s.Part, s.Origin, s.ScaleDenominator)).ToList(),
                saved.Sheets.Select(s => (s.Page.Number, s.Part, s.Origin, s.ScaleDenominator)).ToList());

            var paginator = printed.CreatePaginator();
            Assert.AreEqual(printed.Sheets.Count, paginator.PageCount);
            Assert.AreEqual(printed.Format.PaperSizeInDips, paginator.GetPage(0).Size);
        }

        [TestMethod]
        public void Fehler_bleibt_im_Dialog_stehen_und_ein_neuer_Versuch_ist_moeglich()
        {
            var print = Load(target: PrintTarget.Pdf);
            _output.Error = new PrintOutputException("Datei ist geöffnet");

            Assert.IsFalse(Wait(print.ExecuteAsync("a.pdf")));
            Assert.AreEqual("Datei ist geöffnet", print.ErrorText);
            Assert.IsNull(print.ResultText);

            _output.Error = null;
            Assert.IsTrue(Wait(print.ExecuteAsync("b.pdf")));
            Assert.AreEqual("", print.ErrorText);
            StringAssert.Contains(print.ResultText, "\"b.pdf\"");
        }

        [TestMethod]
        public void Oberflaeche_bleibt_waehrend_der_Ausgabe_bedienbar_und_Abbrechen_beendet_sie()
        {
            var print = Load(target: PrintTarget.Pdf);
            using var started = new ManualResetEventSlim();
            _output.DuringOutput = cancellation =>
            {
                Assert.AreEqual(ApartmentState.STA, Thread.CurrentThread.GetApartmentState());
                started.Set();
                cancellation.WaitHandle.WaitOne(TimeSpan.FromSeconds(20));
                cancellation.ThrowIfCancellationRequested();
            };

            var execution = print.ExecuteAsync("a.pdf");
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(10)), "Läuft in einem anderen Thread");
            Assert.IsFalse(execution.IsCompleted);
            Assert.IsTrue(print.IsBusy);
            Assert.IsFalse(print.CanEdit);
            Assert.IsFalse(print.CanExecute);

            print.Cancel();
            Assert.IsFalse(Wait(execution));
            Assert.AreEqual("", print.ErrorText);
            Assert.IsEmpty(_output.Saved);
        }

        [TestMethod]
        public void Dialogfelder_zeigen_und_aendern_die_Optionen()
        {
            var print = Load(new PrintSettings { Paper = PaperFormat.A2, FixedScaleDenominator = 2, IsLandscape = false });
            var dialog = new PrintPreviewDialog(print);
            var content = (FrameworkElement)dialog.Content;
            void Layout()
            {
                content.Measure(new Size(960, 640));
                content.Arrange(new Rect(0, 0, 960, 640));
                content.UpdateLayout();
                ProcessPending();
            }

            Layout();
            Assert.AreEqual(PaperFormat.A2, dialog.PaperBox.SelectedItem);
            Assert.AreEqual(2.0, ((PrintScaleChoice)dialog.ScaleBox.SelectedItem).Denominator);
            Assert.AreEqual("Keller", dialog.PrinterBox.SelectedItem);
            Assert.IsFalse(dialog.LandscapeButton.IsChecked);
            Assert.AreEqual(Visibility.Collapsed, dialog.ErrorLabel.Visibility);
            Assert.IsFalse(dialog.PageList.IsEnabled);

            dialog.PaperBox.SelectedItem = PaperFormat.A3;
            dialog.LandscapeButton.IsChecked = true;
            dialog.TitleBlockBox.IsChecked = false;
            dialog.ScaleBox.SelectedIndex = 0;
            dialog.PrinterBox.SelectedItem = "Büro";
            dialog.SelectedPagesButton.IsChecked = true;
            Layout();

            Assert.AreEqual(
                new PrintSettings { Paper = PaperFormat.A3, ShowTitleBlock = false, PrinterName = "Büro", Scope = PrintScope.SelectedPages },
                print.Settings);
            Assert.IsTrue(dialog.PageList.IsEnabled);
            Assert.AreSame(print.Preview, dialog.PreviewImage.Source);

            dialog.ExecuteButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Wait(print.Execution);
            Assert.AreEqual("Büro", _output.Printed.Single().Target);
        }

        // ---- Hauptfenster ----

        private MainWindow CreateWindow()
        {
            var window = new MainWindow(Store, _output);
            Editor(window).LoadProject(CreateSample());
            return window;
        }

        private static SchematicEditor Editor(MainWindow window) => (SchematicEditor)window.DataContext;

        /// <summary>Druckt sofort, wie ein Benutzer, der den Dialog bestätigt.</summary>
        private static Action<PrintViewModel> Confirm(Action<PrintViewModel>? change = null) => print =>
        {
            Wait(print.LoadAsync());
            change?.Invoke(print);
            Wait(print.ExecuteAsync("test.pdf"));
        };

        [TestMethod]
        public void Menue_und_Strg_P_oeffnen_den_Dialog()
        {
            var window = CreateWindow();
            var targets = new List<PrintTarget>();
            window.ShowPrintDialog = print => targets.Add(print.Target);

            window.PrintMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            window.ExportPdfMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            using var source = new HwndSource(new HwndSourceParameters("Test", 100, 100) { WindowStyle = 0 });
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.P) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            KeyboardState.WithControl(() => ((TabItem)window.PagesTabControl.Items[0]).RaiseEvent(args));

            Assert.IsTrue(args.Handled);
            CollectionAssert.AreEqual(new[] { PrintTarget.Printer, PrintTarget.Pdf, PrintTarget.Printer }, targets);
        }

        [TestMethod]
        public void Ausgabe_laesst_Projekt_Verlauf_Auswahl_und_Ausschnitt_unveraendert()
        {
            var window = CreateWindow();
            var editor = Editor(window);
            window.PagesTabControl.SelectedIndex = 2;
            var page = editor.CurrentPage;
            page.Viewport.ZoomToCenter(2);
            page.Viewport.ScrollBy(123, 45);
            editor.SelectAll();
            page.DeleteSelection();
            editor.Undo();
            page = editor.CurrentPage;
            editor.SelectAll();
            var selection = page.Selection.Elements.ToList();
            string content = ProjectSerializer.Serialize(editor.ExportProject());
            var before = (editor.IsModified, editor.UndoText, editor.RedoText, page.Zoom, page.Viewport.VisibleCenter);
            Assert.IsTrue(editor.CanRedo);

            window.ShowPrintDialog = Confirm(p => p.Scope = PrintScope.AllPages);
            Wait(window.PrintAsync(PrintTarget.Printer));

            Assert.HasCount(1, _output.Printed);
            Assert.AreSame(page, editor.CurrentPage);
            CollectionAssert.AreEqual(selection, page.Selection.Elements.ToList());
            Assert.AreEqual(before, (editor.IsModified, editor.UndoText, editor.RedoText, page.Zoom, page.Viewport.VisibleCenter));
            Assert.AreEqual(content, ProjectSerializer.Serialize(editor.ExportProject()));
            StringAssert.Contains(editor.StatusText, "\"Keller\" übergeben");
        }

        [TestMethod]
        public void Optionen_werden_erst_bei_der_Ausgabe_gemerkt()
        {
            var window = CreateWindow();
            window.ShowPrintDialog = print => print.Paper = PaperFormat.A1;
            Wait(window.PrintAsync(PrintTarget.Pdf));
            Assert.AreEqual(new PrintSettings(), Editor(window).AppSettings.Print);
            Assert.IsFalse(File.Exists(Path.Combine(_folder, "settings.json")));

            window.ShowPrintDialog = Confirm(p =>
            {
                p.Paper = PaperFormat.A3;
                p.Scale = PrintViewModel.Scales.Single(s => s.Denominator == 2.5);
            });
            Wait(window.PrintAsync(PrintTarget.Pdf));

            var expected = new PrintSettings { Paper = PaperFormat.A3, FixedScaleDenominator = 2.5 };
            Assert.AreEqual(expected, Store.Load(out bool isDamaged).Print);
            Assert.IsFalse(isDamaged);
            window = CreateWindow();
            window.ShowPrintDialog = print => Assert.AreEqual(expected, print.Settings);
            Wait(window.PrintAsync(PrintTarget.Pdf));
        }

        [TestMethod]
        [DataRow("0")]
        [DataRow("-1")]
        [DataRow("3.7")]
        [DataRow("1e999")]
        public void Ungueltiger_Massstab_ergibt_nur_fuer_den_Druck_Standardwerte(string scale)
        {
            File.WriteAllText(Path.Combine(_folder, "settings.json"),
                $$"""{ "gridDisplay": { "style": "Lines" }, "print": { "paper": "A1", "fixedScaleDenominator": {{scale}} } }""");

            var settings = Store.Load(out bool isDamaged);

            Assert.IsTrue(isDamaged);
            Assert.AreEqual(new PrintSettings(), settings.Print);
            Assert.AreEqual(GridDisplayStyle.Lines, settings.GridDisplay.Style);
        }

        [TestMethod]
        [DataRow("{ \"print\": null }")]
        [DataRow("{ \"print\": { \"paper\": \"A9\" } }")]
        [DataRow("{ \"print\": { \"scope\": 7 } }")]
        public void Unlesbare_Druckoptionen_ergeben_Standardwerte(string content)
        {
            File.WriteAllText(Path.Combine(_folder, "settings.json"), content);

            Assert.AreEqual(new AppSettings(), Store.Load(out bool isDamaged));
            Assert.IsTrue(isDamaged);
        }

        [TestMethod]
        public void Fenster_ohne_Ausgabe_kann_nicht_drucken()
        {
            var window = new MainWindow();
            Editor(window).LoadProject(CreateSample());
            window.ShowPrintDialog = print =>
            {
                Wait(print.LoadAsync());
                Assert.IsFalse(print.CanExecute);
                Assert.IsFalse(Wait(print.ExecuteAsync()));
                StringAssert.Contains(print.ErrorText, "nicht möglich");
            };

            Wait(window.PrintAsync(PrintTarget.Printer));
        }
    }
}
