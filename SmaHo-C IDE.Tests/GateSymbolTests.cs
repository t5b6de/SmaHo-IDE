using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Views.Symbols;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Gezeichnete Symbole der Gatter und verkürzte Signal-Flaggen.</summary>
    [STATestClass]
    public class GateSymbolTests
    {
        public static IEnumerable<object[]> GateTypes() =>
            Enum.GetValues<GateType>().Where(t => t != GateType.None).Select(t => new object[] { t });

        private static IEnumerable<GeometryDrawing> Flatten(Drawing drawing)
        {
            if (drawing is not DrawingGroup group)
                return [(GeometryDrawing)drawing]; // andere Arten (Bilder, Text) sind nicht erlaubt

            Assert.IsNull(group.Transform, "Skalieren würde die Linienstärke verändern.");
            return group.Children.SelectMany(Flatten);
        }

        [TestMethod]
        [DynamicData(nameof(GateTypes))]
        public void Jeder_Gattertyp_zeigt_sein_Symbol(GateType type)
        {
            var elements = ((Panel)new GateFactory(new IdManager()).CreatePreview(type).Content).Children;
            if (SignalFlagModel.IsSignalType(type))
            {
                Assert.HasCount(1, elements.OfType<Polygon>());
                return;
            }

            var symbol = elements.OfType<GateSymbol>().Single();
            symbol.UpdateLayout();
            Assert.AreEqual(type, symbol.Type);

            var drawing = GateSymbols.Get(type, Brushes.Black, Brushes.White);
            Assert.IsNotNull(drawing);
            Assert.IsTrue(drawing.IsFrozen);

            // Gatterkörper innen: x 12 bis 68, y 7 bis 93; nur der Negationskreis liegt auf dem Ausgangspin
            var bounds = drawing.Bounds;
            bool isNegated = type is GateType.Nand or GateType.Nor or GateType.Not;
            Assert.IsTrue(new Rect(12, 7, isNegated ? 68 : 56, 86).Contains(bounds), $"Symbol ragt heraus: {bounds}");
            Assert.AreEqual(isNegated, bounds.Right > 70);
        }

        /// <summary>Der Tooltip nennt bei jedem Gatter die Funktion und bei allen mit Nummer auch die Bezeichnung.</summary>
        [TestMethod]
        [DynamicData(nameof(GateTypes))]
        public void Jeder_Gattertyp_erklaert_sich_im_Tooltip(GateType type)
        {
            var gate = new GateFactory(new IdManager()).CreateGate(type).Item2;
            string text = (string)gate.ToolTip;

            StringAssert.Contains(text, GateTypeInfo.GetDisplayName(type));
            if (gate.ViewModel.Model.HasControllerId)
                StringAssert.Contains(text.Split('\n')[0], $"{GatePool.Get(type).Prefix}0");
        }

        [TestMethod]
        [DataRow(GateType.TFlipFlop, "Gatter B0\nT-Flipflop (Stromstoßrelais)")]
        [DataRow(GateType.And, "Gatter B0\nAND")]
        [DataRow(GateType.Mds, "Gatter M0\nModus-Schalter (Hand/Auto)\n\nIn: ")]
        [DataRow(GateType.DelayOn, "Gatter D0\nEinschaltverzögerung\n")]
        public void Tooltip_beginnt_mit_Bezeichnung_und_Funktion(GateType type, string expected)
        {
            StringAssert.StartsWith((string)new GateFactory(new IdManager()).CreateGate(type).Item2.ToolTip, expected);
        }

        [TestMethod]
        public void Alle_Linien_haben_dieselbe_Staerke_Enden_und_Ecken()
        {
            var pens = GateTypes().Select(t => GateSymbols.Get((GateType)t[0], Brushes.Black, Brushes.White)).OfType<Drawing>()
                .SelectMany(Flatten).Select(d => d.Pen).OfType<Pen>().ToList();

            Assert.HasCount(1, pens
                .Select(p => (p.Thickness, p.StartLineCap, p.EndLineCap, p.LineJoin, ((SolidColorBrush)p.Brush).Color)).Distinct());
            Assert.IsTrue(pens.Any(p => p.DashStyle.Dashes.Count > 0));
        }

        /// <summary>Ältere Dateien enthalten Leitungen, die beim früheren Ausgangspin (x = 120) beginnen.</summary>
        [TestMethod]
        public void Leitung_eines_alten_Projekts_schliesst_an_die_kuerzere_Flagge_an()
        {
            var editor = new SchematicEditor(new TabControl());
            editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Alt",
                        Gates =
                        [
                            new GateDocument { Key = 0, Type = GateType.SignalTarget, Signal = "Licht", X = 0, Y = 0 },
                            new GateDocument { Key = 1, Type = GateType.DOut, Id = 0, X = 200, Y = 60 }
                        ],
                        Nets =
                        [
                            new NetDocument
                            {
                                Segments =
                                [
                                    new SegmentDocument
                                    {
                                        From = new EndpointDocument { Gate = 0, Pin = 0 },
                                        To = new EndpointDocument { Gate = 1, Pin = 0 },
                                        Points = [new(120, 20), new(160, 20), new(160, 100), new(200, 100)]
                                    }
                                ]
                            }
                        ]
                    }
                ]
            });

            var points = editor.ExportProject().Pages.Single().Nets.Single().Segments.Single().Points;
            CollectionAssert.AreEqual(
                new List<PointDocument> { new(100, 20), new(160, 20), new(160, 100), new(200, 100) }, points);
        }
    }
}
