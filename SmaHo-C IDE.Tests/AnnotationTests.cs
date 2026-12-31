using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Coloring;
using SmaHo_C_IDE.Views.Controls;
using SmaHo_C_IDE.Views.Dialogs;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Texte und Rahmen auf der Zeichenfläche, auch gemischt mit Gattern.</summary>
    [STATestClass]
    public class AnnotationTests
    {
        private readonly FakeClipboard _clipboard = new();
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;
        private ModifierKeys _modifiers;

        /// <summary>
        /// Rahmen (0,0)-(400,300) mit Titel. Darin UND (100,100) und NOT (240,100), verbunden, und ein Text (20,260).
        /// Draußen ODER (500,100), verbunden mit NOT, und ein zweiter Rahmen (600,0)-(700,100) ohne Titel.
        /// Das UND am Rand (360,160) ragt aus dem Rahmen heraus.
        /// </summary>
        public AnnotationTests()
        {
            _editor = new SchematicEditor(_tabs) { Clipboard = _clipboard, GetMousePosition = _ => null };
            _editor.LoadProject(CreateSample());
        }

        private static ProjectDocument CreateSample() => new()
        {
            Pages =
            [
                new PageDocument
                {
                    Title = "Flur",
                    Gates =
                    [
                        new GateDocument { Key = 0, Type = GateType.And, Id = 0, X = 100, Y = 100 },
                        new GateDocument { Key = 1, Type = GateType.Not, Id = 1, X = 240, Y = 100 },
                        new GateDocument { Key = 2, Type = GateType.Or, Id = 2, X = 500, Y = 100 },
                        new GateDocument { Key = 3, Type = GateType.And, Id = 3, X = 360, Y = 160 }
                    ],
                    Nets = [Net(0, 4, 1, 0), Net(1, 1, 2, 0)],
                    Frames =
                    [
                        new FrameDocument { Width = 400, Height = 300, Title = "Licht", Color = FrameColor.Blue },
                        new FrameDocument { X = 600, Width = 100, Height = 100 }
                    ],
                    Texts = [new TextDocument { X = 20, Y = 260, Text = "Hinweis" }]
                },
                new PageDocument { Title = "Bad" }
            ]
        };

        private static NetDocument Net(int fromGate, int fromPin, int toGate, int toPin) => new()
        {
            Segments =
            [
                new SegmentDocument
                {
                    From = new EndpointDocument { Gate = fromGate, Pin = fromPin },
                    To = new EndpointDocument { Gate = toGate, Pin = toPin }
                }
            ]
        };

        private EditorPage Page
        {
            get
            {
                var page = _editor.CurrentPage;
                page.EditState.GetModifiers = () => _modifiers;
                return page;
            }
        }

        private Canvas Canvas => Page.Viewport.Canvas;
        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());
        private PageDocument Document => _editor.ExportProject().Pages[0];
        private List<LogicGateBaseControl> Gates => Canvas.Children.OfType<LogicGateBaseControl>().ToList();
        private List<FrameAnnotation> Frames => Canvas.Children.OfType<FrameAnnotation>().ToList();
        private List<TextAnnotation> Texts => Canvas.Children.OfType<TextAnnotation>().ToList();
        private FrameHandles Handles => Canvas.Children.OfType<FrameHandles>().Single();

        /// <summary>Klick auf den oberen Rand des großen Rahmens, rechts neben dem Titel und neben den Griffen.</summary>
        private static readonly Point FrameEdge = new(300, 1);
        private static readonly Point SecondFrameEdge = new(630, 0);
        private static readonly Point TextPoint = new(30, 268);

        private static void Raise(UIElement element, RoutedEvent routedEvent, int clickCount = 1)
        {
            var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routedEvent };
            typeof(MouseButtonEventArgs).GetProperty(nameof(args.ClickCount))!.SetValue(args, clickCount);
            element.RaiseEvent(args);
        }

        private void Release() => Raise(Page.Viewport.Surface, Mouse.MouseUpEvent);

        private void Press(Point pos, ModifierKeys modifiers = ModifierKeys.None, int clickCount = 1)
        {
            _modifiers = modifiers;
            Page.HandleSelectMouseDown(pos, clickCount);
            _modifiers = ModifierKeys.None;
        }

        private void Click(Point pos, ModifierKeys modifiers = ModifierKeys.None, int clickCount = 1)
        {
            Press(pos, modifiers, clickCount);
            Release();
        }

        private void StartDrag(Point from, Vector distance, ModifierKeys modifiers = ModifierKeys.None)
        {
            Press(from);
            _modifiers = modifiers;
            Page.HandleSelectMouseMove(from + distance / 2);
            Page.HandleSelectMouseMove(from + distance);
            _modifiers = ModifierKeys.None;
        }

        private void Drag(Point from, Vector distance, ModifierKeys modifiers = ModifierKeys.None)
        {
            StartDrag(from, distance, modifiers);
            Release();
        }

        private void AnswerDialog(Action<GateSettingsViewModelBase> edit, bool result = true) => Page.ShowSettingsDialog = (settings, _) =>
        {
            edit(settings);
            return result;
        };

        private void AssertStep(string before, string description)
        {
            string after = Text;
            Assert.AreNotEqual(before, after);
            Assert.AreEqual($"Rückgängig: {description}", _editor.UndoText);

            _editor.Undo();
            Assert.AreEqual(before, Text);
            _editor.Redo();
            Assert.AreEqual(after, Text);
        }

        private static Point[] Positions(PageDocument page) =>
        [
            .. page.Gates.Select(g => new Point(g.X, g.Y)),
            .. page.Frames.Select(f => new Point(f.X, f.Y)),
            .. page.Texts.Select(t => new Point(t.X, t.Y))
        ];

        /// <summary>Prüft die Verschiebung je Element in der Reihenfolge von <see cref="Positions"/>.</summary>
        private void AssertMoved(PageDocument before, Vector offset, params int[] moved)
        {
            var expected = Positions(before).Select((p, i) => moved.Contains(i) ? p + offset : p).ToArray();
            CollectionAssert.AreEqual(expected, Positions(Document));
        }

        // Reihenfolge in Positions
        private const int And = 0, Not = 1, Or = 2, AndAtEdge = 3, BigFrame = 4, SmallFrame = 5, Note = 6;

        // ---- Projekt ----

        [TestMethod]
        public void Export_ergibt_wieder_dieselbe_Beschreibung()
        {
            var project = CreateSample();
            string expected = string.Join("\n", project.Pages[0].Frames.Cast<object>().Concat(project.Pages[0].Texts));

            Assert.AreEqual(expected, string.Join("\n", Document.Frames.Cast<object>().Concat(Document.Texts)));
            string text = Text;
            _editor.LoadProject(ProjectSerializer.Deserialize(text));
            Assert.AreEqual(text, Text);
        }

        [TestMethod]
        public void Ungueltige_Angaben_lassen_das_Projekt_unveraendert()
        {
            string before = Text;
            var pages = new[]
            {
                new PageDocument { Texts = [new TextDocument { Text = " " }] },
                new PageDocument { Frames = [new FrameDocument { Width = 10, Height = 100 }] },
                new PageDocument { Frames = [new FrameDocument { Width = 100, Height = 100, X = double.NaN }] }
            };

            foreach (var page in pages)
                Assert.ThrowsExactly<InvalidDataException>(() => _editor.LoadProject(new ProjectDocument { Pages = [page] }));

            Assert.AreEqual(before, Text);
        }

        [TestMethod]
        public void Rahmen_liegen_hinter_Texten_und_diese_hinter_Gattern()
        {
            Assert.IsLessThan(Panel.GetZIndex(Texts[0]), Panel.GetZIndex(Frames[0]));
            Assert.IsLessThan(Panel.GetZIndex(Gates[0]), Panel.GetZIndex(Texts[0]));
            Assert.IsFalse(Frames[0].IsHitTestVisible);
            Assert.IsFalse(Texts[0].IsHitTestVisible);
        }

        [TestMethod]
        public void Rahmen_hat_dieselben_runden_Ecken_wie_ein_Gatter()
        {
            var body = ((Canvas)Gates[0].Content).Children.OfType<System.Windows.Shapes.Rectangle>().First();
            var frame = Frames[0];
            Assert.IsTrue(body.RadiusX > 0);

            foreach (bool isSelected in new[] { false, true })
            {
                frame.IsSelected = isSelected;
                frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                frame.Arrange(new Rect(frame.DesiredSize));
                frame.UpdateLayout();

                var drawing = VisualTreeHelper.GetDrawing(frame);
                var outlines = drawing.Children.OfType<GeometryDrawing>().Select(d => (RectangleGeometry)d.Geometry).ToList();
                Assert.AreEqual(isSelected ? 2 : 1, outlines.Count);
                Assert.IsTrue(outlines.All(o => o.RadiusX == body.RadiusX && o.RadiusY == body.RadiusY));

                // Der hinterlegte Titel ist auf die runden Ecken beschnitten
                var clip = drawing.Children.OfType<DrawingGroup>().Select(g => g.ClipGeometry).OfType<RectangleGeometry>().Single();
                Assert.AreEqual(body.RadiusX, clip.RadiusX);
            }
        }

        [TestMethod]
        public void Leitungen_werden_mit_und_ohne_Texte_und_Rahmen_gleich_verlegt()
        {
            string Routes() => string.Join("|", Document.Nets.SelectMany(n => n.Segments).SelectMany(s => s.Points));
            string with = Routes();

            var project = CreateSample();
            project.Pages[0].Frames.Clear();
            project.Pages[0].Texts.Clear();
            _editor.LoadProject(project);

            Assert.AreEqual(Routes(), with);
        }

        [TestMethod]
        public void Schaltplanpruefung_beachtet_sie_nicht()
        {
            _editor.CheckSchematic();
            string with = _editor.Check.SummaryText;
            int messages = _editor.Check.Messages.Count;

            var project = CreateSample();
            project.Pages[0].Frames.Clear();
            project.Pages[0].Texts.Clear();
            _editor.LoadProject(project);
            _editor.CheckSchematic();

            Assert.AreEqual(_editor.Check.SummaryText, with);
            Assert.HasCount(messages, _editor.Check.Messages);
        }

        // ---- Anlegen und bearbeiten ----

        [TestMethod]
        public void Text_wird_gesetzt_und_sofort_bearbeitet()
        {
            _editor.StartPlacing(Helper.AnnotationType.Text);
            string before = Text;
            AnswerDialog(s =>
            {
                var text = (TextSettingsViewModel)s;
                Assert.AreEqual(string.Empty, text.Text);
                text.Text = "Zeile 1\r\nZeile 2\r\n";
                text.Size = TextSize.Large;
                text.IsBold = true;
            });

            Page.PlaceText(new Point(803, 398));

            Assert.AreEqual(new TextDocument { X = 800, Y = 400, Text = "Zeile 1\nZeile 2", Size = TextSize.Large, IsBold = true }, Document.Texts[1]);
            Assert.AreEqual(EditMode.AddText, _editor.CurrentEditMode);
            AssertStep(before, "Text platziert");
        }

        [TestMethod]
        [DataRow("", true)]
        [DataRow("  \r\n ", true)]
        [DataRow("verworfen", false)]
        public void Leerer_oder_abgebrochener_Text_wird_nicht_angelegt(string input, bool confirmed)
        {
            string before = Text;
            AnswerDialog(s => ((TextSettingsViewModel)s).Text = input, confirmed);

            Page.PlaceText(new Point(800, 400));

            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Klick_mit_dem_Textwerkzeug_setzt_genau_einen_Text()
        {
            _editor.StartPlacing(Helper.AnnotationType.Text);
            var mouse = Mouse.GetPosition(Canvas);
            foreach (var element in Frames.Cast<IPageElement>().Concat(Texts))
                element.SetPosition(mouse.X + 5000, mouse.Y);
            AnswerDialog(s => ((TextSettingsViewModel)s).Text = "Neu");

            Raise(Page.Viewport.Surface, Mouse.MouseDownEvent);
            Raise(Page.Viewport.Surface, Mouse.MouseDownEvent, clickCount: 2);

            Assert.HasCount(2, Texts);
        }

        private void DrawFrame(Point from, Point to)
        {
            Page.StartFrame(from);
            Page.UpdateFramePreview(from + (to - from) / 2);
            Page.UpdateFramePreview(to);
            Release();
        }

        [TestMethod]
        public void Rahmen_wird_in_jeder_Richtung_aufgezogen()
        {
            _editor.StartPlacing(Helper.AnnotationType.Frame);
            string before = Text;

            DrawFrame(new Point(1003, 602), new Point(798, 499));

            Assert.AreEqual(new FrameDocument { X = 800, Y = 500, Width = 200, Height = 100, WrapTitle = true }, Document.Frames[2]);
            Assert.HasCount(3, Frames, "Vorschau entfernt");
            AssertStep(before, "Rahmen platziert");
        }

        [TestMethod]
        public void Zu_kleiner_Rahmen_oder_blosser_Klick_legt_nichts_an()
        {
            _editor.StartPlacing(Helper.AnnotationType.Frame);

            DrawFrame(new Point(800, 500), new Point(1000, 520));
            Page.StartFrame(new Point(800, 500));
            Release();

            Assert.HasCount(2, Frames);
            Assert.IsFalse(_editor.CanUndo);
            Assert.IsFalse(Page.IsOperationRunning);
        }

        [TestMethod]
        public void Esc_verwirft_einen_begonnenen_Rahmen()
        {
            _editor.StartPlacing(Helper.AnnotationType.Frame);
            Page.StartFrame(new Point(800, 500));
            Page.UpdateFramePreview(new Point(1000, 700));
            Assert.HasCount(3, Frames);
            Assert.HasCount(2, Page.Describe().Frames, "Vorschau gehört nicht zum Projekt");

            _editor.HandleEscape();
            Release();

            Assert.HasCount(2, Frames);
            Assert.IsFalse(_editor.CanUndo);
            Assert.AreEqual(EditMode.AddFrame, _editor.CurrentEditMode);
        }

        [TestMethod]
        public void Doppelklick_aendert_Text_und_Rahmen_als_je_einen_Schritt()
        {
            string before = Text;
            AnswerDialog(s => ((TextSettingsViewModel)s).Text = "Geändert");
            Click(TextPoint);
            Click(TextPoint, clickCount: 2);
            Assert.AreEqual("Geändert", Document.Texts[0].Text);
            AssertStep(before, "Text geändert");

            before = Text;
            AnswerDialog(s =>
            {
                var frame = (FrameSettingsViewModel)s;
                Assert.AreEqual("Licht", frame.TitleText);
                frame.TitleText = " ";
                frame.Color = FrameColor.Red;
            });
            Click(FrameEdge);
            Click(FrameEdge, clickCount: 2);
            Assert.IsNull(Document.Frames[0].Title);
            Assert.AreEqual(FrameColor.Red, Document.Frames[0].Color);
            AssertStep(before, "Rahmen geändert");
        }

        [TestMethod]
        public void Doppelklick_auf_einen_Griff_oeffnet_den_Dialog()
        {
            int dialogs = 0;
            AnswerDialog(_ => dialogs++, result: false);

            Click(new Point(200, 0));
            Click(new Point(200, 0), clickCount: 2);
            Assert.AreEqual(1, dialogs);
            Click(new Point(200, 0));
            Click(new Point(200, 0), clickCount: 2);

            Assert.AreEqual(2, dialogs);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        [DataRow(EditMode.AddGate)]
        [DataRow(EditMode.AddText)]
        [DataRow(EditMode.AddFrame)]
        [DataRow(EditMode.Connect)]
        [DataRow(EditMode.SplitWire)]
        public void Doppelklick_oeffnet_den_Dialog_mit_jedem_Werkzeug_und_setzt_nichts(EditMode mode)
        {
            _editor.AddGateType(GateType.And);
            _editor.CurrentEditMode = mode;
            var mouse = Mouse.GetPosition(Canvas);
            foreach (var (gate, i) in Gates.Select((g, i) => (g, i)))
                gate.SetPosition(mouse.X + 3000 + 200 * i, mouse.Y + 3000);
            Texts[0].SetPosition(mouse.X - 5, mouse.Y - 5);
            int dialogs = 0;
            AnswerDialog(_ => dialogs++, result: false);

            Raise(Page.Viewport.Surface, Mouse.MouseDownEvent);
            Release();
            Assert.AreEqual(0, dialogs);
            Raise(Page.Viewport.Surface, Mouse.MouseDownEvent, clickCount: 2);
            Release();

            Assert.AreEqual(1, dialogs);
            Assert.AreEqual(4, Page.GateCount);
            Assert.HasCount(1, Texts);
            Assert.HasCount(2, Frames);
        }

        [TestMethod]
        public void Loeschwerkzeug_entfernt_den_Rahmen_ohne_Inhalt()
        {
            _editor.CurrentEditMode = EditMode.Remove;
            var mouse = Mouse.GetPosition(Canvas);
            foreach (var gate in Gates)
                gate.SetPosition(mouse.X + 3000, mouse.Y + 3000);
            Frames[0].SetPosition(mouse.X, mouse.Y);

            Raise(Page.Viewport.Surface, Mouse.MouseDownEvent);

            Assert.HasCount(1, Frames);
            Assert.HasCount(1, Texts);
            Assert.AreEqual(4, Page.GateCount);
            Assert.AreEqual("Rückgängig: Rahmen gelöscht", _editor.UndoText);
        }

        // ---- Vorschau und Aussehen von Texten ----

        private static List<Drawing> Draw(AnnotationControl element)
        {
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            element.Arrange(new Rect(element.DesiredSize));
            element.UpdateLayout();
            return Flatten(VisualTreeHelper.GetDrawing(element)).ToList();

            static IEnumerable<Drawing> Flatten(Drawing? drawing) => drawing switch
            {
                null => [],
                DrawingGroup group => group.Children.SelectMany(Flatten),
                _ => [drawing]
            };
        }

        private static Color GetColor(ResourceKey key) => ((SolidColorBrush)new FrameworkElement().FindResource(key)).Color;

        private static Color GetTextColor(AnnotationControl element) =>
            ((SolidColorBrush)Draw(element).OfType<GlyphRunDrawing>().First().ForegroundBrush).Color;

        private static Color? GetOutline(AnnotationControl element) =>
            Draw(element).OfType<GeometryDrawing>().Select(d => (d.Pen?.Brush as SolidColorBrush)?.Color).LastOrDefault(c => c != null);

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Text_zeigt_Eingaben_sofort_und_uebernimmt_sie_erst_mit_OK(bool confirmed)
        {
            string before = Text;
            var text = Texts[0];
            var bounds = text.Bounds;
            AnswerDialog(s =>
            {
                var settings = (TextSettingsViewModel)s;
                settings.Color = TextColor.Red;
                Assert.AreEqual(GetColor(SchemeColors.AnnotationTextRed), GetTextColor(text));
                settings.HasFrame = true;
                settings.HasBackground = true;
                settings.FrameColor = FrameColor.Green;
                Assert.AreEqual(GetColor(SchemeColors.FrameGreenOutline), GetOutline(text), "Auswahl verdeckt die Farbe nicht");
                settings.Text = "Ein deutlich längerer Hinweis";
                Assert.IsGreaterThan(bounds.Width + 50, text.Width);

                Assert.AreEqual(before, Text, "Projekt noch unverändert");
                Assert.IsFalse(_editor.CanUndo);
            }, confirmed);

            Click(TextPoint);
            Click(TextPoint, clickCount: 2);

            if (confirmed)
            {
                Assert.AreEqual(
                    new TextDocument
                    {
                        X = 20, Y = 260, Text = "Ein deutlich längerer Hinweis", Color = TextColor.Red,
                        HasFrame = true, HasBackground = true, FrameColor = FrameColor.Green
                    },
                    Document.Texts[0]);
                Assert.IsGreaterThan(bounds.Width + 50, text.Width);
                AssertStep(before, "Text geändert");
            }
            else
            {
                Assert.AreEqual(before, Text);
                Assert.AreEqual(bounds, text.Bounds);
                Assert.AreEqual(GetColor(SchemeColors.AnnotationText), GetTextColor(text));
                Assert.IsFalse(_editor.CanUndo);
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Rahmen_zeigt_Eingaben_sofort_und_uebernimmt_sie_erst_mit_OK(bool confirmed)
        {
            string before = Text;
            var frame = Frames[0];
            var title = frame.TitleBounds;
            AnswerDialog(s =>
            {
                var settings = (FrameSettingsViewModel)s;
                settings.TitleText = "Flur\nunten";
                settings.TitlePosition = FrameTitlePosition.BottomRight;
                settings.Color = FrameColor.Red;
                Assert.AreEqual("Flur\nunten", frame.DisplayedTitle);
                Assert.AreEqual(frame.Bounds.BottomRight, frame.TitleBounds.BottomRight);
                Assert.AreEqual(GetColor(SchemeColors.FrameRedOutline), GetOutline(frame));

                settings.TitleText = new string('a', AnnotationRules.MaxTitleLength + 1);
                Assert.AreEqual("Flur\nunten", frame.DisplayedTitle, "Ungültiges ändert die Vorschau nicht");
                settings.TitleText = "Flur\nunten";
                Assert.AreEqual(before, Text, "Projekt noch unverändert");
            }, confirmed);

            Click(FrameEdge);
            Click(FrameEdge, clickCount: 2);

            Assert.AreEqual(GetColor(SchemeColors.SelectionOutline), GetOutline(frame), "wieder als ausgewählt gezeigt");
            if (confirmed)
            {
                Assert.AreEqual("Flur\nunten", Document.Frames[0].Title);
                AssertStep(before, "Rahmen geändert");
            }
            else
            {
                Assert.AreEqual(before, Text);
                Assert.AreEqual("Licht", frame.DisplayedTitle);
                Assert.AreEqual(title, frame.TitleBounds);
                Assert.IsFalse(_editor.CanUndo);
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Neuer_Text_erscheint_beim_Tippen_und_gehoert_erst_mit_OK_zur_Seite(bool confirmed)
        {
            string before = Text;
            AnswerDialog(s =>
            {
                Assert.HasCount(2, Texts);
                ((TextSettingsViewModel)s).Text = "Neu";
                Assert.AreEqual(new Point(800, 400), Texts[1].Position);
                Assert.IsGreaterThan(10, Texts[1].Width);
                ((TextSettingsViewModel)s).Text = "";
                Assert.AreEqual(0, Texts[1].Width);
                ((TextSettingsViewModel)s).Text = "Neu";
                Assert.AreEqual(before, Text);
            }, confirmed);

            Page.PlaceText(new Point(800, 400));

            Assert.HasCount(confirmed ? 2 : 1, Texts);
            Assert.HasCount(confirmed ? 2 : 1, Document.Texts);
        }

        [TestMethod]
        public void Fehler_im_Dialog_beendet_die_Vorschau()
        {
            string before = Text;
            Page.ShowSettingsDialog = (s, _) =>
            {
                ((TextSettingsViewModel)s).Text = "Neu";
                throw new InvalidOperationException();
            };

            Assert.ThrowsExactly<InvalidOperationException>(() => Page.PlaceText(new Point(800, 400)));

            Assert.HasCount(1, Texts);
            Assert.AreEqual(before, Text);
        }

        [TestMethod]
        [DataRow(true, false)]
        [DataRow(false, true)]
        [DataRow(true, true)]
        public void Text_mit_Rahmen_oder_Hintergrund_sieht_aus_wie_ein_Rahmen_mit_Titel(bool hasFrame, bool hasBackground)
        {
            var plain = new TextAnnotation(new TextDocument { Text = "Hinweis" });
            var text = new TextAnnotation(new TextDocument { Text = "Hinweis", HasFrame = hasFrame, HasBackground = hasBackground, FrameColor = FrameColor.Blue });
            var body = ((Canvas)Gates[0].Content).Children.OfType<System.Windows.Shapes.Rectangle>().First();
            Assert.AreEqual(new Size(plain.Width + 12, plain.Height + 4), text.Bounds.Size);
            Assert.IsEmpty(Draw(plain).OfType<GeometryDrawing>());

            var parts = Draw(text).OfType<GeometryDrawing>().ToList();

            foreach (var geometry in parts.Select(p => (RectangleGeometry)p.Geometry))
            {
                Assert.AreEqual(new Rect(text.Bounds.Size), geometry.Rect);
                Assert.AreEqual(body.RadiusX, geometry.RadiusX);
                Assert.AreEqual(body.RadiusY, geometry.RadiusY);
            }

            Assert.AreEqual(hasFrame ? GetColor(SchemeColors.FrameBlueOutline) : null, GetOutline(text));
            CollectionAssert.AreEqual(
                hasBackground ? new[] { GetColor(SchemeColors.FrameBlueFill), GetColor(SchemeColors.FrameBlueTitle) } : [],
                parts.Select(p => p.Brush).OfType<SolidColorBrush>().Select(b => b.Color).ToList());

            text.IsSelected = true;
            Assert.AreEqual(GetColor(SchemeColors.SelectionOutline), GetOutline(text));
        }

        [TestMethod]
        public void Fetter_Text_in_normaler_Groesse_hat_dieselbe_Schrift_wie_ein_Rahmentitel()
        {
            var frame = new FrameAnnotation(new FrameDocument { Width = 200, Height = 100, Title = "Hinweis", WrapTitle = true });
            var bold = new TextAnnotation(new TextDocument { Text = "Hinweis", IsBold = true, HasFrame = true, HasBackground = true });
            var normal = new TextAnnotation(new TextDocument { Text = "Hinweis" });

            var title = GetGlyphs(frame);
            var text = GetGlyphs(bold);

            Assert.AreEqual(title.FontRenderingEmSize, text.FontRenderingEmSize);
            Assert.AreEqual(title.FontRenderingEmSize, GetGlyphs(normal).FontRenderingEmSize);
            Assert.AreEqual(title.GlyphTypeface.Weight, text.GlyphTypeface.Weight);
            Assert.AreNotEqual(title.GlyphTypeface.Weight, GetGlyphs(normal).GlyphTypeface.Weight);
            Assert.AreEqual(frame.TitleBounds.Width, bold.Width, 0.1);
            Assert.AreEqual(frame.TitleBounds.Height, bold.Height, 0.1);

            static GlyphRun GetGlyphs(AnnotationControl element) => Draw(element).OfType<GlyphRunDrawing>().Single().GlyphRun;
        }

        [TestMethod]
        public void Rahmenfarbe_eines_Textes_ist_nur_mit_Rahmen_oder_Hintergrund_waehlbar()
        {
            var settings = new TextSettingsViewModel(new TextDocument { Text = "A" });
            var changed = new List<string?>();
            settings.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            Assert.IsFalse(settings.UsesFrameColor);
            settings.HasBackground = true;
            Assert.IsTrue(settings.UsesFrameColor);
            Assert.Contains(nameof(settings.UsesFrameColor), changed);
            settings.HasBackground = false;
            settings.HasFrame = true;
            Assert.IsTrue(settings.UsesFrameColor);
        }

        [TestMethod]
        [DataRow(10, 10, 100, 50, 300, 250)]     // Mitte ist frei
        [DataRow(100, 350, 300, 50, 424, 250)]   // rechts daneben
        [DataRow(550, 350, 300, 50, 126, 250)]   // links daneben
        [DataRow(0, 100, 1000, 300, 300, 424)]   // darunter
        [DataRow(0, 0, 1000, 800, 300, 250)]     // überall verdeckt
        public void Dialog_weicht_dem_Element_aus(double x, double y, double width, double height, double left, double top)
        {
            var offset = new Vector(-2000, 50); // zweiter Bildschirm links

            var position = GateSettingsDialog.FindPosition(
                new Size(400, 300), Rect.Offset(new Rect(0, 0, 1000, 800), offset), Rect.Offset(new Rect(x, y, width, height), offset));

            Assert.AreEqual(new Point(left, top) + offset, position);
        }

        // ---- Auswählen ----

        [TestMethod]
        public void Rahmen_ist_nur_an_Rand_und_Titel_anklickbar()
        {
            Click(FrameEdge);
            Assert.AreSame(Frames[0], Page.Selection.Elements.Single());
            Click(new Point(2, 150));
            Assert.AreSame(Frames[0], Page.Selection.Elements.Single());
            Click(new Point(15, 14));
            Assert.AreSame(Frames[0], Page.Selection.Elements.Single(), "Titel");

            Click(new Point(50, 60));
            Assert.IsTrue(Page.Selection.IsEmpty, "Fläche");
            Click(new Point(620, 14));
            Assert.IsTrue(Page.Selection.IsEmpty, "Ecke ohne Titel");
        }

        [TestMethod]
        public void Auswahlrahmen_beginnt_auch_innerhalb_eines_Rahmens()
        {
            Drag(new Point(90, 90), new Vector(240, 130));

            CollectionAssert.AreEqual(new[] { Gates[And], Gates[Not] }, Page.Selection.Elements.ToList());
        }

        [TestMethod]
        public void Auswahlrahmen_waehlt_nur_vollstaendig_enthaltene_Texte_und_Rahmen()
        {
            Drag(new Point(-50, -50), new Vector(500, 400));
            CollectionAssert.AreEqual(new IPageElement[] { Gates[0], Gates[1], Gates[3], Frames[0], Texts[0] }, Page.Selection.Elements.ToList());
            StringAssert.Contains(_editor.StatusText, "5 Elemente ausgewählt");

            Drag(new Point(590, -10), new Vector(50, 200));
            Assert.IsTrue(Page.Selection.IsEmpty);
        }

        [TestMethod]
        public void Zusatztaste_erweitert_gemischt_mit_Gattern()
        {
            Page.Selection.Set([Gates[Or]]);
            Click(TextPoint, ModifierKeys.Shift);
            Click(SecondFrameEdge, ModifierKeys.Control);
            CollectionAssert.AreEqual(new IPageElement[] { Gates[Or], Frames[1], Texts[0] }, Page.Selection.Elements.ToList());

            Click(TextPoint, ModifierKeys.Shift);
            CollectionAssert.AreEqual(new IPageElement[] { Gates[Or], Frames[1] }, Page.Selection.Elements.ToList());

            // Erst das Loslassen ohne Ziehen wählt allein aus
            Press(SecondFrameEdge);
            Assert.HasCount(2, Page.Selection.Elements);
            Release();
            Assert.AreSame(Frames[1], Page.Selection.Elements.Single());

            _editor.SelectAll();
            Assert.HasCount(7, Page.Selection.Elements);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Leitungen_haben_Vorrang_vor_einem_Text_darunter()
        {
            var wire = Document.Nets[0].Segments[0].Points;
            Texts[0].SetPosition(wire[0].X, wire[0].Y - 5);

            Press(new Point(wire[0].X + 10, wire[0].Y));

            Assert.IsTrue(Page.IsOperationRunning);
            Assert.IsTrue(Page.Selection.IsEmpty);
            Release();
        }

        // ---- Verschieben ----

        [TestMethod]
        public void Rahmen_nimmt_vollstaendig_Enthaltenes_mit()
        {
            string before = Text;
            var old = Document;
            var innerWire = old.Nets[0].Segments[0].Points;

            Drag(FrameEdge, new Vector(-101, 199));

            AssertMoved(old, new Vector(-100, 200), And, Not, BigFrame, Note);
            CollectionAssert.AreEqual(
                innerWire.Select(p => new PointDocument(p.X - 100, p.Y + 200)).ToList(), Document.Nets[0].Segments[0].Points);
            Assert.AreEqual(1, Page.Selection.Elements.Count, "Der Inhalt wird nicht ausgewählt");
            AssertStep(before, "Rahmen verschoben");
        }

        [TestMethod]
        public void Mit_Alt_bewegt_sich_nur_der_Rahmen()
        {
            string before = Text;
            var old = Document;

            Drag(FrameEdge, new Vector(-100, 200), ModifierKeys.Alt);

            AssertMoved(old, new Vector(-100, 200), BigFrame);
            AssertStep(before, "Rahmen verschoben");
        }

        [TestMethod]
        public void Innerer_Rahmen_wandert_mit_aeusserem_aber_nicht_umgekehrt()
        {
            Frames[1].SetPosition(280, 200);
            Frames[1].SetBounds(new Rect(300, 210, 60, 60));
            var old = Document;

            Drag(new Point(300, 225), new Vector(0, 20));
            AssertMoved(old, new Vector(0, 20), SmallFrame);

            old = Document;
            Drag(new Point(300, 1), new Vector(0, -100));
            AssertMoved(old, new Vector(0, -100), And, Not, BigFrame, SmallFrame, Note);
        }

        [TestMethod]
        public void Ziehen_an_einem_Gatter_nimmt_ausgewaehlten_Rahmen_samt_Inhalt_mit()
        {
            string before = Text;
            var old = Document;
            Page.Selection.Set([Gates[Or], Frames[0]]);

            var gate = Gates[Or];
            gate.BeginDrag(new Point(5, 5), new Point(0, 0));
            gate.DragTo(new Point(505, 205), new Point(0, 100));
            gate.CompleteDrag();

            AssertMoved(old, new Vector(0, 100), And, Not, Or, BigFrame, Note);
            AssertStep(before, "Auswahl verschoben");
        }

        [TestMethod]
        public void Gatter_im_Rahmen_bewegt_sich_allein()
        {
            var old = Document;
            var gate = Gates[And];
            gate.BeginDrag(new Point(5, 5), new Point(0, 0));
            gate.DragTo(new Point(125, 125), new Point(20, 20));
            gate.CompleteDrag();

            AssertMoved(old, new Vector(20, 20), And);
            Assert.AreEqual("Rückgängig: Gatter verschoben", _editor.UndoText);
        }

        [TestMethod]
        public void Text_rastet_erst_beim_Verschieben_ein()
        {
            Texts[0].SetPosition(23, 257);
            string before = Text;

            Click(TextPoint);
            Assert.AreEqual(before, Text);

            Drag(TextPoint, new Vector(52, 0));
            Assert.AreEqual(new Point(80, 260), new Point(Document.Texts[0].X, Document.Texts[0].Y));
            Assert.AreEqual("Rückgängig: Text verschoben", _editor.UndoText);
        }

        [TestMethod]
        public void Esc_beim_Verschieben_stellt_Stand_und_Auswahl_wieder_her()
        {
            string before = Text;
            Page.Selection.Set([Gates[Or], Frames[0], Texts[0]]);

            StartDrag(TextPoint, new Vector(100, 100));
            Assert.AreNotEqual(before, ProjectSerializer.Serialize(new ProjectDocument { Pages = [Page.Describe()] }));
            _editor.HandleEscape();

            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            CollectionAssert.AreEqual(new IPageElement[] { Gates[Or], Frames[0], Texts[0] }, Page.Selection.Elements.ToList());
        }

        // ---- Größe ändern ----

        [TestMethod]
        [DataRow(0, 150, -50, 90, -50, 0, 450, 300)]
        [DataRow(400, 150, 50, 90, 0, 0, 450, 300)]
        [DataRow(200, 0, 90, 50, 0, 50, 400, 250)]
        [DataRow(200, 300, 90, 50, 0, 0, 400, 350)]
        [DataRow(0, 0, -21, -39, -20, -40, 420, 340)]
        [DataRow(400, 300, -100, 20, 0, 0, 300, 320)]
        public void Griffe_aendern_die_Groesse_ohne_den_Inhalt_zu_bewegen(
            double x, double y, double dx, double dy, double left, double top, double width, double height)
        {
            Click(FrameEdge);
            Assert.AreSame(Frames[0], Handles.Frame);
            string before = Text;
            var old = Document;

            Drag(new Point(x, y), new Vector(dx, dy));

            var frame = Document.Frames[0];
            Assert.AreEqual(new Rect(left, top, width, height), new Rect(frame.X, frame.Y, frame.Width, frame.Height));
            CollectionAssert.AreEqual(old.Gates.Select(g => (g.X, g.Y)).ToList(), Document.Gates.Select(g => (g.X, g.Y)).ToList());
            Assert.AreEqual(old.Texts[0], Document.Texts[0]);
            AssertStep(before, "Rahmengröße geändert");
        }

        [TestMethod]
        public void Mindestgroesse_bleibt_erhalten()
        {
            Click(FrameEdge);
            Drag(new Point(400, 300), new Vector(-1000, -1000));
            Assert.AreEqual(new Rect(0, 0, 40, 40), Frames[0].Bounds);

            _editor.Undo();
            Click(FrameEdge);
            Drag(new Point(0, 0), new Vector(1000, 1000));
            Assert.AreEqual(new Rect(360, 260, 40, 40), Frames[0].Bounds);
        }

        [TestMethod]
        public void Esc_beim_Aendern_der_Groesse_stellt_den_Stand_wieder_her()
        {
            Click(FrameEdge);
            string before = Text;

            StartDrag(new Point(400, 300), new Vector(100, 100));
            Assert.AreEqual(500, Frames[0].Width);
            _editor.HandleEscape();

            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            Assert.AreSame(Frames[0], Handles.Frame);
        }

        [TestMethod]
        public void Griffe_gibt_es_nur_bei_einem_allein_ausgewaehlten_Rahmen()
        {
            Assert.IsNull(Handles.Frame);
            Click(FrameEdge);
            Assert.IsNotNull(Handles.Frame);
            Click(TextPoint, ModifierKeys.Shift);
            Assert.IsNull(Handles.Frame);
            Click(FrameEdge);
            _editor.CurrentEditMode = EditMode.Connect;
            Assert.IsNull(Handles.Frame);
        }

        // ---- Titel eines Rahmens ----

        private const string LongTitle = "Beleuchtung im Flur und im Treppenhaus mit Bewegungsmelder und Nachtabsenkung";

        /// <summary>Lädt eine Seite mit genau einem Rahmen (100,100)-(400,300).</summary>
        private FrameAnnotation LoadFrame(string title, FrameTitlePosition position = FrameTitlePosition.TopLeft, bool wrap = true,
            double width = 300, double height = 200)
        {
            var document = new FrameDocument
            {
                X = 100, Y = 100, Width = width, Height = height, Title = title, TitlePosition = position, WrapTitle = wrap
            };
            _editor.LoadProject(new ProjectDocument { Pages = [new PageDocument { Title = "Titel", Frames = [document] }] });
            return Frames.Single();
        }

        private static List<Rect> GetTextAreas(FrameAnnotation frame)
        {
            frame.InvalidateVisual();
            frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            frame.Arrange(new Rect(frame.DesiredSize));
            frame.UpdateLayout();
            return [.. Flatten(VisualTreeHelper.GetDrawing(frame)).OfType<GlyphRunDrawing>()
                .Select(g => Rect.Offset(g.Bounds, (Vector)frame.Position))];

            static IEnumerable<Drawing> Flatten(Drawing drawing) =>
                drawing is DrawingGroup group ? group.Children.SelectMany(Flatten) : [drawing];
        }

        [TestMethod]
        [DataRow(FrameTitlePosition.TopLeft, 0.0, 0.0)]
        [DataRow(FrameTitlePosition.TopCenter, 0.5, 0.0)]
        [DataRow(FrameTitlePosition.TopRight, 1.0, 0.0)]
        [DataRow(FrameTitlePosition.MiddleLeft, 0.0, 0.5)]
        [DataRow(FrameTitlePosition.MiddleCenter, 0.5, 0.5)]
        [DataRow(FrameTitlePosition.MiddleRight, 1.0, 0.5)]
        [DataRow(FrameTitlePosition.BottomLeft, 0.0, 1.0)]
        [DataRow(FrameTitlePosition.BottomCenter, 0.5, 1.0)]
        [DataRow(FrameTitlePosition.BottomRight, 1.0, 1.0)]
        public void Titel_liegt_an_der_gewaehlten_Stelle_und_ist_nur_dort_anklickbar(FrameTitlePosition position, double x, double y)
        {
            var frame = LoadFrame("Licht im Flur\nBad", position);
            var title = frame.TitleBounds;

            Assert.AreEqual(100 + x * (300 - title.Width), title.X, 1e-6);
            Assert.AreEqual(100 + y * (200 - title.Height), title.Y, 1e-6);
            Assert.IsGreaterThan(30, title.Height, "zwei Zeilen");
            Assert.IsLessThan(150, title.Width);

            // Beide Zeilen liegen im hinterlegten Bereich und sind für sich ausgerichtet
            var lines = GetTextAreas(frame);
            Assert.HasCount(2, lines);
            foreach (var line in lines)
            {
                Assert.IsTrue(title.Contains(line), $"{line} in {title}");
                double offset = x switch
                {
                    0 => line.Left - title.Left,
                    1 => title.Right - line.Right,
                    _ => (line.Left + line.Right - title.Left - title.Right) / 2 + 6
                };
                Assert.AreEqual(6, offset, 2);
            }

            // Am inneren Rand des Bereichs und an allen neun möglichen Stellen
            var center = new Point(title.X + title.Width / 2, y == 1 ? title.Top + 2 : title.Bottom - 2);
            foreach (double otherX in new[] { 0.15, 0.5, 0.85 })
            {
                foreach (double otherY in new[] { 118.0, 200.0, 282.0 })
                {
                    var point = new Point(100 + 300 * otherX, otherY);
                    Click(center);
                    Assert.AreSame(frame, Page.Selection.Elements.Single());
                    Click(point);
                    Assert.AreEqual(!title.Contains(point), Page.Selection.IsEmpty, point.ToString());
                }
            }

            Drag(center, new Vector(40, 60));
            Assert.AreEqual(new Point(140, 160), Frames.Single().Position);
            Assert.AreEqual(title.Location + new Vector(40, 60), Frames.Single().TitleBounds.Location);
        }

        [TestMethod]
        public void Hinterlegung_ist_nur_im_Inneren_des_Rahmens_abgerundet()
        {
            foreach (var position in Enum.GetValues<FrameTitlePosition>())
            {
                AssertCorners(LoadFrame("Licht", position));
                AssertCorners(LoadFrame(LongTitle, position, width: 160));
                AssertCorners(LoadFrame(new string('i', 100), position, width: 160, height: 40));
            }

            static void AssertCorners(FrameAnnotation frame)
            {
                GetTextAreas(frame);
                var background = (RectangleGeometry)VisualTreeHelper.GetDrawing(frame).Children.OfType<DrawingGroup>()
                    .Single(g => g.ClipGeometry != null).Children.OfType<GeometryDrawing>().Single().Geometry;
                Assert.AreEqual(4, background.RadiusX);
                Assert.AreEqual(4, background.RadiusY);

                var title = Rect.Offset(frame.TitleBounds, -(Vector)frame.Position);
                foreach (var (x, inwardX) in new[] { (title.Left, 1), (title.Right, -1) })
                {
                    foreach (var (y, inwardY) in new[] { (title.Top, 1), (title.Bottom, -1) })
                    {
                        bool isInside = x > 0.01 && x < frame.Width - 0.01 && y > 0.01 && y < frame.Height - 0.01;
                        var corner = new Point(x + inwardX * 0.5, y + inwardY * 0.5);
                        Assert.AreEqual(!isInside, background.FillContains(corner), $"{corner} in {title}");
                    }
                }
            }
        }

        [TestMethod]
        public void Schaltflaechen_im_Dialog_waehlen_jede_Lage()
        {
            var settings = new FrameSettingsViewModel(new FrameDocument { Title = "Bad", TitlePosition = FrameTitlePosition.BottomRight });
            var dialog = new GateSettingsDialog(settings);
            var content = (FrameworkElement)dialog.Content;
            content.Measure(new Size(600, 600));
            content.Arrange(new Rect(0, 0, 600, 600));
            content.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var buttons = FindAll(content).ToDictionary(b => b.Name);
            Assert.HasCount(6, buttons);
            AssertChecked("BottomButton", "RightButton");

            var chosen = new List<FrameTitlePosition>();
            foreach (string row in new[] { "TopButton", "MiddleButton", "BottomButton" })
            {
                foreach (string column in new[] { "LeftButton", "CenterButton", "RightButton" })
                {
                    buttons[row].IsChecked = true;
                    buttons[column].IsChecked = true;
                    AssertChecked(row, column);
                    chosen.Add(settings.TitlePosition);
                }
            }

            CollectionAssert.AreEqual(Enum.GetValues<FrameTitlePosition>(), chosen);

            void AssertChecked(string row, string column) => CollectionAssert.AreEquivalent(
                new[] { row, column }, buttons.Values.Where(b => b.IsChecked == true).Select(b => b.Name).ToList());

            static IEnumerable<RadioButton> FindAll(DependencyObject parent) =>
                Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(parent)).Select(i => VisualTreeHelper.GetChild(parent, i))
                    .SelectMany(child => (child is RadioButton button ? new[] { button } : []).Concat(FindAll(child)));
        }

        [TestMethod]
        public void Langer_Titel_bricht_an_der_Rahmenbreite_um()
        {
            var wide = LoadFrame(LongTitle, width: 800);
            Assert.AreEqual(20, wide.TitleBounds.Height);

            var frame = LoadFrame(LongTitle, width: 160);
            Assert.AreEqual(LongTitle, frame.DisplayedTitle);
            Assert.IsGreaterThan(50, frame.TitleBounds.Height);
            Assert.IsLessThanOrEqualTo(160, frame.TitleBounds.Width);
            Assert.IsTrue(GetTextAreas(frame).All(frame.TitleBounds.Contains));

            // Auch ein einzelnes zu langes Wort
            foreach (double height in new[] { 200.0, 40.0 })
            {
                frame = LoadFrame("Flur " + new string('W', 60), width: 160, height: height);
                Assert.AreEqual(height == 40, frame.DisplayedTitle!.EndsWith('…'));
                Assert.IsGreaterThan(30, frame.TitleBounds.Height);
                Assert.IsTrue(GetTextAreas(frame).All(frame.TitleBounds.Contains));
            }
        }

        [TestMethod]
        [DataRow("1\n2\n3\n4\n5", "1\n2…")]
        [DataRow("1\n2", "1\n2")]
        [DataRow("1\n\n\n\n5", "1…")]
        public void Zu_hoher_Titel_endet_mit_Auslassungszeichen(string title, string expected)
        {
            foreach (var position in Enum.GetValues<FrameTitlePosition>())
            {
                var frame = LoadFrame(title, position, height: 40);

                Assert.AreEqual(expected, frame.DisplayedTitle);
                Assert.AreEqual(new Rect(100, 100, 300, 40), frame.Bounds);
                Assert.IsTrue(frame.Bounds.Contains(frame.TitleBounds));
                Assert.IsTrue(GetTextAreas(frame).All(frame.TitleBounds.Contains));
                Assert.AreEqual(title, Document.Frames[0].Title, "Gespeichert wird der ganze Titel");
            }
        }

        [TestMethod]
        public void Kuerzen_trennt_keine_zusammengesetzten_Zeichen()
        {
            const string emoji = "👩‍🔧";
            var frame = LoadFrame(string.Concat(Enumerable.Repeat(emoji, 20)), width: 60, height: 40);

            string shown = frame.DisplayedTitle!;
            Assert.EndsWith("…", shown);
            Assert.AreEqual("", shown[..^1].Replace(emoji, "").Replace("\n", ""));
        }

        [TestMethod]
        public void Titel_passt_sich_beim_Ziehen_sofort_an()
        {
            var frame = LoadFrame(LongTitle, FrameTitlePosition.BottomRight);
            double height = frame.TitleBounds.Height;
            Click(new Point(200, 101));
            string before = Text;

            StartDrag(new Point(100, 200), new Vector(200, 0));
            Assert.AreEqual(100, frame.Width);
            Assert.IsGreaterThan(height, frame.TitleBounds.Height);
            Assert.AreEqual(frame.Bounds.BottomRight, frame.TitleBounds.BottomRight);
            Page.HandleSelectMouseMove(new Point(300, 200));
            Release();
            AssertStep(before, "Rahmengröße geändert");

            Click(new Point(350, 101));
            string shown = Frames.Single().DisplayedTitle!;
            Assert.IsFalse(shown.EndsWith('…'));
            StartDrag(new Point(350, 100), new Vector(0, 160));
            Assert.AreEqual(40, Frames.Single().Height);
            Assert.EndsWith("…", Frames.Single().DisplayedTitle!);
            _editor.HandleEscape();
            Assert.AreEqual(shown, Frames.Single().DisplayedTitle);
        }

        [TestMethod]
        public void Dialog_aendert_Lage_und_Zeilen_als_einen_Schritt()
        {
            string before = Text;
            AnswerDialog(s =>
            {
                var frame = (FrameSettingsViewModel)s;
                Assert.AreEqual(FrameTitlePosition.TopLeft, frame.TitlePosition);
                frame.TitleText = "Licht\r\nFlur\r\n";
                frame.TitlePosition = FrameTitlePosition.BottomCenter;
                Assert.IsNull(frame.Validate());
            });

            Click(FrameEdge);
            Click(FrameEdge, clickCount: 2);

            Assert.AreEqual("Licht\nFlur", Document.Frames[0].Title);
            Assert.AreEqual(FrameTitlePosition.BottomCenter, Document.Frames[0].TitlePosition);
            Assert.AreEqual(Frames[0].Bounds.Bottom, Frames[0].TitleBounds.Bottom);
            AssertStep(before, "Rahmen geändert");
            Assert.AreEqual("Licht\r\nFlur".ReplaceLineEndings(), new FrameSettingsViewModel(Document.Frames[0]).TitleText);

            string text = Text;
            _editor.LoadProject(ProjectSerializer.Deserialize(text));
            Assert.AreEqual(text, Text);
        }

        [TestMethod]
        public void Kopieren_behaelt_Lage_und_Zeilen_des_Titels()
        {
            LoadFrame("Licht\nFlur", FrameTitlePosition.BottomRight);
            Click(new Point(200, 101));
            _editor.Copy();
            _editor.Paste(atMouse: false);

            var frames = Document.Frames;
            Assert.HasCount(2, frames);
            Assert.AreEqual(frames[0], frames[1] with { X = frames[0].X, Y = frames[0].Y });
        }

        [TestMethod]
        public void Gatter_und_Leitungen_haben_Vorrang_vor_dem_Titel()
        {
            var project = CreateSample();
            var document = project.Pages[0].Frames[0];
            (document.Title, document.TitlePosition, document.WrapTitle) = ("1\n2\n3\n4\n5\n6\n7\n8\n9\n10\n11", FrameTitlePosition.TopCenter, true);
            _editor.LoadProject(project);
            var wire = Document.Nets[0].Segments[0].Points;
            var point = new Point((wire[0].X + wire[1].X) / 2, wire[0].Y);
            Frames[0].SetPosition(point.X - 200, 0);
            Assert.IsTrue(Frames[0].TitleBounds.Contains(point));

            Press(point);

            Assert.IsTrue(Page.IsOperationRunning);
            Assert.IsTrue(Page.Selection.IsEmpty);
            Release();
        }

        /// <summary>Rahmen aus einer Datei vor Format 6, dessen Titel nicht in die Breite passt.</summary>
        private FrameAnnotation LoadOldFrame()
        {
            string json = $$"""
                { "formatVersion": 5, "pages": [ { "title": "Alt", "frames": [
                    { "x": 100, "y": 100, "width": 160, "height": 200, "title": "{{LongTitle}}", "color": "Blue" } ] } ] }
                """;
            _editor.LoadProject(ProjectSerializer.Deserialize(json));
            return Frames.Single();
        }

        private static void AssertSingleLine(FrameAnnotation frame)
        {
            Assert.AreEqual(new Point(100, 100), frame.TitleBounds.Location);
            Assert.AreEqual(20, frame.TitleBounds.Height);
            Assert.IsTrue(GetTextAreas(frame).All(frame.TitleBounds.Contains));
        }

        [TestMethod]
        public void Titel_aus_alter_Datei_sieht_aus_wie_bisher()
        {
            AssertSingleLine(LoadOldFrame());

            // Auch nach dem Speichern im neuen Format, dem Kopieren und einer anderen Farbe
            _editor.LoadProject(ProjectSerializer.Deserialize(Text));
            AssertSingleLine(Frames.Single());

            AnswerDialog(s => ((FrameSettingsViewModel)s).Color = FrameColor.Red);
            Click(new Point(200, 101));
            Click(new Point(200, 101), clickCount: 2);
            Assert.AreEqual(FrameColor.Red, Document.Frames[0].Color);
            AssertSingleLine(Frames.Single());

            _editor.Copy();
            _editor.Paste(atMouse: false);
            Assert.IsTrue(Frames.All(f => f.TitleBounds.Height == 20));
        }

        [TestMethod]
        public void Titel_aus_alter_Datei_bricht_nach_einer_Aenderung_um()
        {
            LoadOldFrame();
            string before = Text;
            AnswerDialog(s => ((FrameSettingsViewModel)s).TitlePosition = FrameTitlePosition.TopRight);
            Click(new Point(200, 101));
            Click(new Point(200, 101), clickCount: 2);
            Assert.IsGreaterThan(50, Frames.Single().TitleBounds.Height);
            AssertStep(before, "Rahmen geändert");
            _editor.Undo();
            AssertSingleLine(Frames.Single());

            // Zurück an den Anfang gezogen ist nichts geändert
            Click(new Point(200, 101));
            StartDrag(new Point(260, 200), new Vector(40, 0));
            Assert.IsGreaterThan(30, Frames.Single().TitleBounds.Height);
            Page.HandleSelectMouseMove(new Point(260, 200));
            Release();
            Assert.AreEqual(before, Text);
            AssertSingleLine(Frames.Single());

            Drag(new Point(260, 200), new Vector(40, 0));
            Assert.IsGreaterThan(30, Frames.Single().TitleBounds.Height);
            AssertStep(before, "Rahmengröße geändert");
        }

        // ---- Löschen und Zwischenablage ----

        [TestMethod]
        public void Loeschen_eines_Rahmens_behaelt_den_Inhalt()
        {
            string before = Text;
            Click(FrameEdge);

            Assert.IsTrue(_editor.DeleteSelection());

            Assert.HasCount(1, Document.Frames);
            Assert.HasCount(1, Document.Texts);
            Assert.HasCount(4, Document.Gates);
            Assert.AreEqual("Rahmen gelöscht.", _editor.StatusText);
            AssertStep(before, "Rahmen gelöscht");
        }

        [TestMethod]
        public void Gemischte_Auswahl_loeschen_ist_ein_Schritt()
        {
            string before = Text;
            _editor.SelectAll();

            Assert.IsTrue(_editor.DeleteSelection());

            Assert.IsTrue(Page.IsEmpty);
            Assert.AreEqual("7 Elemente gelöscht.", _editor.StatusText);
            AssertStep(before, "Auswahl gelöscht");
        }

        [TestMethod]
        public void Gemischte_Auswahl_kopieren_und_auf_anderer_Seite_einfuegen()
        {
            Page.Selection.Set([Gates[And], Gates[Not], Frames[0], Texts[0]]);
            _editor.Copy();
            Assert.AreEqual("4 Elemente kopiert.", _editor.StatusText);
            _tabs.SelectedIndex = 1;
            string before = Text;

            // Mitte des Rahmens als Ziel
            _editor.GetMousePosition = _ => new Point(1200, 1150);
            _editor.Paste(atMouse: true);

            var page = _editor.ExportProject().Pages[1];
            Assert.AreEqual(new Point(1000, 1000), new Point(page.Frames[0].X, page.Frames[0].Y));
            Assert.AreEqual("Licht", page.Frames[0].Title);
            Assert.AreEqual(new Point(1020, 1260), new Point(page.Texts[0].X, page.Texts[0].Y));
            Assert.AreEqual(new Point(1100, 1100), new Point(page.Gates[0].X, page.Gates[0].Y));
            Assert.HasCount(1, page.Nets);
            Assert.AreEqual("4 Elemente eingefügt.", _editor.StatusText);
            Assert.HasCount(4, Page.Selection.Elements);
            AssertStep(before, "Auswahl eingefügt");
        }

        [TestMethod]
        public void Nur_Texte_oder_Rahmen_ausschneiden_und_einfuegen()
        {
            foreach (var (point, name) in new[] { (TextPoint, "Text"), (SecondFrameEdge, "Rahmen") })
            {
                string before = Text;
                Click(point);
                _editor.Cut();
                Assert.AreEqual($"{name} ausgeschnitten.", _editor.StatusText);
                AssertStep(before, $"{name} ausgeschnitten");

                before = Text;
                _editor.GetMousePosition = _ => new Point(903, 907);
                _editor.Paste(atMouse: true);
                Assert.HasCount(1, Document.Texts);
                Assert.HasCount(2, Document.Frames);
                var pasted = Page.Selection.Elements.Single().Position;
                Assert.AreEqual(_editor.CurrentPage.EditState.Grid.Snap(pasted), pasted);
                AssertStep(before, $"{name} eingefügt");
            }
        }

        [TestMethod]
        public void Kopierter_Rahmen_enthaelt_nur_Ausgewaehltes()
        {
            Click(FrameEdge);
            _editor.Copy();

            var content = ProjectSerializer.DeserializeFragment(_clipboard.Text!).Content!;

            Assert.HasCount(1, content.Frames);
            Assert.IsEmpty(content.Gates);
            Assert.IsEmpty(content.Texts);
        }

        [TestMethod]
        public void Ungueltiger_Text_in_der_Zwischenablage_aendert_nichts()
        {
            string before = Text;
            _clipboard.Text = $$"""{ "formatVersion": {{ProjectDocument.CurrentFormatVersion}}, "content": { "texts": [ { "text": " " } ] } }""";

            _editor.Paste(atMouse: false);

            Assert.AreEqual(before, Text);
            Assert.AreEqual(StatusSeverity.Error, _editor.StatusSeverity);
        }

        // ---- Seite und Ansicht ----

        [TestMethod]
        public void Loeschen_einer_Seite_nur_mit_Text_oder_Rahmen_fragt_nach()
        {
            var window = new MainWindow();
            var editor = (SchematicEditor)window.DataContext;
            var contents = new[]
            {
                new PageDocument { Title = "Text", Texts = [new TextDocument { Text = "A" }] },
                new PageDocument { Title = "Rahmen", Frames = [new FrameDocument { Width = 100, Height = 100 }] },
                new PageDocument { Title = "Leer" }
            };
            editor.LoadProject(new ProjectDocument { Pages = [.. contents, new PageDocument { Title = "Rest" }] });
            var questions = new List<string>();
            bool answer = false;
            window.Confirm = question =>
            {
                questions.Add(question);
                return answer;
            };
            void Delete(int index) => ((PageTabHeader)((TabItem)window.PagesTabControl.Items[index]).Header).DeleteItem
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

            Delete(0);
            Delete(1);
            Assert.HasCount(4, editor.ExportProject().Pages);
            StringAssert.Contains(questions[0], "enthält 1 Text.");
            StringAssert.Contains(questions[1], "enthält 1 Rahmen.");

            Delete(2);
            Assert.HasCount(2, questions, "Leere Seite ohne Rückfrage");
            answer = true;
            Delete(0);
            CollectionAssert.AreEqual(new[] { "Rahmen", "Rest" }, editor.ExportProject().Pages.Select(p => p.Title).ToList());
        }

        [TestMethod]
        public void Umfang_nennt_jede_Art()
        {
            Assert.AreEqual("4 Gatter, 2 Rahmen und 1 Text", Page.ContentText);
        }

        [TestMethod]
        public void Alles_anzeigen_und_Bildlauf_beruecksichtigen_Texte_und_Rahmen()
        {
            using var window = new HwndSource(new HwndSourceParameters("Test", 800, 600) { WindowStyle = 0 }) { RootVisual = _tabs };
            void ProcessLayout() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            // Beim Öffnen wird auch eine Seite ohne Gatter eingepasst
            _editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Seite",
                        Frames = [new FrameDocument { X = -3000, Y = -2000, Width = 200, Height = 100 }],
                        Texts = [new TextDocument { X = 3000, Y = 2000, Text = "Ende" }]
                    }
                ]
            });
            ProcessLayout();
            AssertAllVisible();

            Page.Viewport.ZoomToCenter(1.0);
            Page.Viewport.InvalidateExtent();
            ProcessLayout();
            var bars = Page.Viewport.Children.OfType<System.Windows.Controls.Primitives.ScrollBar>().ToList();
            Assert.IsLessThan(-3000, bars[0].Minimum);
            Assert.IsLessThan(-2000, bars[1].Minimum);
            Assert.IsGreaterThan(3000, bars[0].Maximum + bars[0].ViewportSize);

            _editor.ZoomToFit();
            AssertAllVisible();

            void AssertAllVisible()
            {
                var visible = new Rect(Page.Viewport.Surface.RenderSize);
                var transform = Canvas.RenderTransform;
                foreach (var element in Frames.Cast<IPageElement>().Concat(Texts))
                    Assert.IsTrue(visible.Contains(transform.TransformBounds(element.Bounds)), element.ToString());
            }
        }

        [TestMethod]
        public void Dialog_hat_eine_Ansicht_fuer_Text_und_Rahmen()
        {
            Assert.IsTrue(HasView<TextSettingsView>(new TextSettingsViewModel(new TextDocument { Text = "A\nB" })));
            Assert.IsTrue(HasView<FrameSettingsView>(new FrameSettingsViewModel(new FrameDocument { Title = "Bad" })));

            static bool HasView<T>(GateSettingsViewModelBase settings)
            {
                var content = (FrameworkElement)new GateSettingsDialog(settings).Content;
                content.Measure(new Size(600, 600));
                content.Arrange(new Rect(0, 0, 600, 600));
                content.UpdateLayout();
                return Descendants(content).OfType<T>().Any();
            }

            static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                {
                    var child = VisualTreeHelper.GetChild(parent, i);
                    yield return child;
                    foreach (var descendant in Descendants(child))
                        yield return descendant;
                }
            }
        }

        [TestMethod]
        public void Jede_Farbe_und_Groesse_ist_waehlbar()
        {
            CollectionAssert.AreEquivalent(Enum.GetValues<FrameColor>(), FrameSettingsViewModel.Colors.Select(c => c.Color).ToList());
            Assert.HasCount(Enum.GetValues<FrameColor>().Length, FrameSettingsViewModel.Colors.Select(c => SchemeColors.GetFrame(c.Color).Outline).Distinct());
            CollectionAssert.AreEquivalent(Enum.GetValues<TextColor>(), TextSettingsViewModel.Colors.Select(c => c.Color).ToList());
            Assert.HasCount(Enum.GetValues<TextColor>().Length, TextSettingsViewModel.Colors.Select(c => SchemeColors.GetText(c.Color)).Distinct());
            CollectionAssert.AreEquivalent(Enum.GetValues<TextSize>(), TextSettingsViewModel.Sizes.Select(s => s.Size).ToList());
            Assert.HasCount(4, Enum.GetValues<TextSize>().Select(TextAnnotation.GetFontSize).Distinct());
        }
    }
}
