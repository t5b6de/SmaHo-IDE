using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Printing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels.Settings;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.ViewModels
{
    public enum PrintTarget
    {
        Printer,
        Pdf
    }

    /// <summary>Seite in der Auswahlliste des Druckdialogs.</summary>
    public sealed class PrintPageChoice(string label, bool isSelected) : SettingsViewModelBase
    {
        private bool _isSelected = isSelected;

        public string Label { get; } = label;

        public bool IsSelected
        {
            get => _isSelected;
            set => SetField(ref _isSelected, value);
        }
    }

    /// <summary>
    /// Dialog zum Drucken und zum PDF-Export. Arbeitet nur mit der <see cref="PrintSource"/>; Zeichnen der Seiten und
    /// Ausgabe laufen im Hintergrund.
    /// </summary>
    public sealed class PrintViewModel : SettingsViewModelBase
    {
        private const int cMaxNamedPages = 5;

        private readonly PrintSource _source;
        private readonly IPrintOutput? _output;
        private readonly DateTime _date;
        private readonly CancellationTokenSource _cancellation = new();

        private IReadOnlyList<PrintPage>? _pages;
        private IReadOnlyList<PrintSheet> _sheets = [];
        private PrintSettings _settings;
        private int _sheetIndex;
        private DrawingImage? _preview;
        private string _skippedText = string.Empty;
        private string _errorText = string.Empty;
        private string _busyText = string.Empty;
        private IReadOnlyList<string> _printers = [];

        /// <param name="output">null = keine Ausgabe möglich.</param>
        public PrintViewModel(PrintSource source, PrintSettings settings, PrintTarget target, IPrintOutput? output, DateTime date)
        {
            _source = source;
            _settings = settings;
            _output = output;
            _date = date;
            Target = target;
            Pages = source.Document.Pages
                .Select((page, index) => new PrintPageChoice($"{index + 1}: {page.Title}", index == source.CurrentPageIndex))
                .ToList();
            foreach (var page in Pages)
                page.PropertyChanged += (_, _) => UpdateSheets();
        }

        public PrintTarget Target { get; }
        public bool IsForPrinter => Target == PrintTarget.Printer;
        public string Title => IsForPrinter ? "Drucken" : "Als PDF exportieren";
        public string ExecuteText => IsForPrinter ? "Drucken" : "Speichern...";
        public string ProjectName => _source.ProjectName;

        /// <summary>Gewählte Optionen, wie sie als Programmeinstellung gemerkt werden.</summary>
        public PrintSettings Settings => _settings;

        public IReadOnlyList<PrintPageChoice> Pages { get; }

        public static IReadOnlyList<PaperFormat> PaperFormats { get; } = Enum.GetValues<PaperFormat>();

        /// <summary>null = auf eine Seite einpassen.</summary>
        public static IReadOnlyList<PrintScaleChoice> Scales { get; } =
        [
            new("Auf ein Blatt einpassen", null),
            .. SheetLayout.ScaleDenominators.Select(d => new PrintScaleChoice(PrintSheet.GetScaleText(d), d))
        ];

        public PrintScope Scope
        {
            get => _settings.Scope;
            set => Change(_settings with { Scope = value });
        }

        public PaperFormat Paper
        {
            get => _settings.Paper;
            set => Change(_settings with { Paper = value });
        }

        public bool IsLandscape
        {
            get => _settings.IsLandscape;
            set => Change(_settings with { IsLandscape = value });
        }

        public PrintScaleChoice Scale
        {
            get => Scales.First(s => s.Denominator == _settings.FixedScaleDenominator);
            set => Change(_settings with { FixedScaleDenominator = value.Denominator });
        }

        public bool ShowTitleBlock
        {
            get => _settings.ShowTitleBlock;
            set => Change(_settings with { ShowTitleBlock = value });
        }

        public IReadOnlyList<string> Printers
        {
            get => _printers;
            private set => SetField(ref _printers, value);
        }

        public string? Printer
        {
            get => _settings.PrinterName;
            set
            {
                // Die Liste setzt null, solange sie noch nicht gefüllt ist
                if (value == null || value == _settings.PrinterName)
                    return;

                _settings = _settings with { PrinterName = value };
                OnPropertyChanged();
            }
        }

        /// <summary>Vorschau des aktuellen Blattes; null, solange es keines gibt.</summary>
        public DrawingImage? Preview
        {
            get => _preview;
            private set => SetField(ref _preview, value);
        }

        public IReadOnlyList<PrintSheet> Sheets => _sheets;
        public PrintSheet? CurrentSheet => _sheetIndex < _sheets.Count ? _sheets[_sheetIndex] : null;

        public string SheetText => CurrentSheet is { } sheet
            ? $"Blatt {sheet.Number} von {sheet.Count}  |  Zeichnung {sheet.Page.Label}  |  {sheet.ScaleText}"
            : string.Empty;

        public bool CanShowPrevious => _sheetIndex > 0;
        public bool CanShowNext => _sheetIndex < _sheets.Count - 1;

        public void ShowPrevious() => ShowSheet(_sheetIndex - 1);
        public void ShowNext() => ShowSheet(_sheetIndex + 1);

        /// <summary>Hinweis auf übersprungene leere Seiten, sonst leer.</summary>
        public string SkippedText
        {
            get => _skippedText;
            private set => SetField(ref _skippedText, value);
        }

        public string ErrorText
        {
            get => _errorText;
            private set => SetField(ref _errorText, value);
        }

        /// <summary>Laufende Arbeit im Hintergrund, sonst leer.</summary>
        public string BusyText
        {
            get => _busyText;
            private set
            {
                if (SetField(ref _busyText, value))
                    NotifyExecutable();
            }
        }

        public bool IsBusy => BusyText.Length > 0;

        /// <summary>Während der Ausgabe gilt, was beim Start eingestellt war.</summary>
        public bool CanEdit => !IsExecuting;

        public bool CanExecute => !IsBusy && _sheets.Count > 0 && _output != null && (!IsForPrinter || Printer != null);

        public bool IsExecuting { get; private set; }

        /// <summary>Meldung nach erfolgreicher Ausgabe, sonst null.</summary>
        public string? ResultText { get; private set; }

        /// <summary>Die Ausgabe hat mindestens einmal begonnen; erst dann werden die Optionen gemerkt.</summary>
        public bool WasStarted { get; private set; }

        /// <summary>Letzte Ausgabe; läuft beim Drucken weiter, wenn der Dialog vorher geschlossen wird.</summary>
        public Task Execution { get; private set; } = Task.CompletedTask;

        /// <summary>Zeichnet die Seiten und sucht die Drucker. Einmal nach dem Öffnen aufrufen.</summary>
        public async Task LoadAsync()
        {
            BusyText = "Vorschau wird erstellt…";
            try
            {
                var rendering = StaTask.Run(() => PageRenderer.Render(_source, _cancellation.Token));
                string printerError = IsForPrinter ? await LoadPrintersAsync() : string.Empty;
                _pages = await rendering;
                UpdateSheets();
                if (ErrorText.Length == 0)
                    ErrorText = _output == null ? "Drucken und Exportieren ist hier nicht möglich." : printerError;
            }
            catch (OperationCanceledException)
            {
                // Dialog geschlossen
            }
            catch (InvalidDataException ex)
            {
                ErrorText = $"Der Schaltplan konnte nicht gezeichnet werden: {ex.Message}";
            }
            finally
            {
                BusyText = string.Empty;
            }
        }

        /// <summary>Gibt eine Fehlermeldung zurück; leer, wenn es Drucker gibt.</summary>
        private async Task<string> LoadPrintersAsync()
        {
            if (_output == null)
                return string.Empty;

            try
            {
                var printers = await StaTask.Run(_output.GetPrinters);
                if (printers.Names.Count == 0)
                {
                    _settings = _settings with { PrinterName = null };
                    return "Es ist kein Drucker eingerichtet. Bitte in den Windows-Einstellungen einen hinzufügen oder als PDF exportieren.";
                }

                string? wanted = _settings.PrinterName;
                _settings = _settings with
                {
                    PrinterName = printers.Names.Contains(wanted) ? wanted
                        : printers.Names.Contains(printers.DefaultName) ? printers.DefaultName
                        : printers.Names[0]
                };
                Printers = printers.Names;
                OnPropertyChanged(nameof(Printer));
                return string.Empty;
            }
            catch (PrintOutputException ex)
            {
                _settings = _settings with { PrinterName = null };
                return ex.Message;
            }
        }

        /// <summary>Druckt oder schreibt die PDF-Datei. Gibt false zurück und setzt <see cref="ErrorText"/>, wenn es nicht gelang.</summary>
        /// <param name="pdfPath">Zieldatei beim PDF-Export.</param>
        public async Task<bool> ExecuteAsync(string? pdfPath = null)
        {
            if (!CanExecute)
                return false;

            var execution = RunAsync(pdfPath);
            Execution = execution;
            return await execution;
        }

        private async Task<bool> RunAsync(string? pdfPath)
        {
            var job = new PrintJob(ProjectName, _date, _sheets[0].Format, _sheets);
            var output = _output!;
            WasStarted = true;
            IsExecuting = true;
            ErrorText = string.Empty;
            BusyText = IsForPrinter ? "Auftrag wird an den Drucker übergeben…" : "PDF-Datei wird erstellt…";
            try
            {
                if (IsForPrinter)
                {
                    string printer = Printer!;
                    await StaTask.Run(() => output.Print(printer, job));
                    ResultText = $"{GetSheetCountText(job)} an \"{printer}\" übergeben.";
                }
                else
                {
                    string path = pdfPath ?? throw new ArgumentNullException(nameof(pdfPath));
                    await StaTask.Run(() => output.SavePdf(path, job, _cancellation.Token));
                    ResultText = $"PDF-Datei \"{Path.GetFileName(path)}\" gespeichert ({GetSheetCountText(job)}).";
                }

                return true;
            }
            catch (PrintOutputException ex)
            {
                ErrorText = ex.Message;
                return false;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            finally
            {
                IsExecuting = false;
                BusyText = string.Empty;
            }
        }

        /// <summary>
        /// Bricht Vorschau und PDF-Export ab. Ein Druckauftrag läuft weiter, sonst käme er nur teilweise aus dem Drucker.
        /// </summary>
        public void Cancel() => _cancellation.Cancel();

        private static string GetSheetCountText(PrintJob job) => job.Sheets.Count == 1 ? "1 Blatt" : $"{job.Sheets.Count} Blätter";

        private void Change(PrintSettings settings)
        {
            if (settings == _settings)
                return;

            _settings = settings;
            OnPropertyChanged(null);
            UpdateSheets();
        }

        private void UpdateSheets()
        {
            if (_pages == null)
                return;

            var pages = _pages.Where((_, index) => Scope switch
            {
                PrintScope.AllPages => true,
                PrintScope.SelectedPages => Pages[index].IsSelected,
                _ => index == _source.CurrentPageIndex
            }).ToList();

            SkippedText = GetSkippedText(pages.Where(p => p.IsEmpty).ToList());
            try
            {
                _sheets = SheetLayout.Create(pages, new SheetFormat(Paper, IsLandscape, ShowTitleBlock), _settings.FixedScaleDenominator);
                ErrorText = _sheets.Count > 0 ? string.Empty
                    : pages.Count == 0 ? "Es ist keine Zeichnung ausgewählt."
                    : "Es gibt nichts auszugeben, weil alle gewählten Zeichnungen leer sind.";
            }
            catch (InvalidOperationException ex)
            {
                _sheets = [];
                ErrorText = ex.Message;
            }

            ShowSheet(Math.Clamp(_sheetIndex, 0, Math.Max(0, _sheets.Count - 1)));
            NotifyExecutable();
        }

        private static string GetSkippedText(IReadOnlyList<PrintPage> pages)
        {
            if (pages.Count == 0)
                return string.Empty;

            string names = string.Join(", ", pages.Take(cMaxNamedPages).Select(p => $"\"{p.Label}\""));
            string more = pages.Count > cMaxNamedPages ? $" und {pages.Count - cMaxNamedPages} weitere" : string.Empty;
            return pages.Count == 1
                ? $"Leere Zeichnung wird übersprungen: {names}"
                : $"{pages.Count} leere Zeichnungen werden übersprungen: {names}{more}";
        }

        private void ShowSheet(int index)
        {
            _sheetIndex = index;
            Preview = CurrentSheet is { } sheet ? CreatePreview(sheet) : null;
            OnPropertyChanged(nameof(CurrentSheet));
            OnPropertyChanged(nameof(SheetText));
            OnPropertyChanged(nameof(CanShowPrevious));
            OnPropertyChanged(nameof(CanShowNext));
        }

        private DrawingImage CreatePreview(PrintSheet sheet)
        {
            // Das Papier gibt dem Bild die richtige Größe, die Ausgabe selbst enthält es nicht
            var paper = new GeometryDrawing(PrintColors.Paper, null, new RectangleGeometry(new Rect(sheet.Format.PaperSizeInDips)));
            var image = new DrawingImage(new DrawingGroup { Children = { paper, SheetRenderer.Render(sheet, ProjectName, _date) } });
            image.Freeze();
            return image;
        }

        private void NotifyExecutable()
        {
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(CanEdit));
            OnPropertyChanged(nameof(CanExecute));
        }
    }

    /// <param name="Denominator">n in 1:n; null = einpassen.</param>
    public sealed record PrintScaleChoice(string Text, double? Denominator);
}
