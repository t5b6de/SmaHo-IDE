using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using System.IO;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Speichern und Laden über die Projektdatei und den tatsächlichen Editor (ohne Fenster).</summary>
    [STATestClass]
    public class ProjectFileTests
    {
        /// <summary>
        /// Zwei Seiten: I0 -> UND-Eingang 1 und (über einen Abzweig) Eingang 3, UND -> Verzögerung mit zwei Zeiten;
        /// auf Seite 2 ein offenes Teilnetz aus zwei Eingängen.
        /// </summary>
        private static ProjectDocument CreateSample() => new()
        {
            Settings = new ProjectSettings { GridStepMillimeters = 1.25 },
            IoNames =
            [
                new IoNameDocument { Type = GateType.DIn, Id = 7, Name = "Taster Küche" },
                new IoNameDocument { Type = GateType.DIn, Id = 255, Name = "nicht platziert" },
                new IoNameDocument { Type = GateType.DOut, Id = 0, Name = "Lampe" },
                new IoNameDocument { Type = GateType.VIn, Id = 63, Name = "App \"Licht\"" },
                new IoNameDocument { Type = GateType.VOut, Id = 1, Name = "Lampe" }
            ],
            Pages =
            [
                new PageDocument
                {
                    Title = "Küche",
                    Description = "Beleuchtung",
                    Gates =
                    [
                        new GateDocument { Key = 0, Type = GateType.DIn, Id = 7, X = 0, Y = 0 },
                        new GateDocument { Key = 1, Type = GateType.And, Id = 3, X = 200, Y = -20 },
                        new GateDocument { Key = 2, Type = GateType.DelayOnOff, Id = 0, X = 400.5, Y = 0, Time1 = 25, Time2 = 54000 }
                    ],
                    Nets =
                    [
                        new NetDocument
                        {
                            Junctions = [new JunctionDocument { Key = 0, X = 140, Y = 40 }],
                            Segments =
                            [
                                Segment(Pin(0, 0), Junction(0), (80, 40), (140, 40)),
                                Segment(Junction(0), Pin(1, 0), (140, 40), (140, 0), (200, 0)),
                                Segment(Junction(0), Pin(1, 2), (140, 40), (200, 40))
                            ]
                        },
                        new NetDocument { Segments = [Segment(Pin(1, 4), Pin(2, 0), (280, 20), (400.5, 20))] }
                    ]
                },
                new PageDocument
                {
                    Title = "Seite 2",
                    Gates =
                    [
                        new GateDocument { Key = 0, Type = GateType.Or, Id = 0, X = 0, Y = 0 },
                        new GateDocument { Key = 1, Type = GateType.Mds, Id = 19, X = 0, Y = 200 }
                    ],
                    Nets = [new NetDocument { Segments = [Segment(Pin(0, 3), Pin(1, 0), (0, 80), (-30, 80), (-30, 220), (0, 220))] }]
                }
            ]
        };

        private static SegmentDocument Segment(EndpointDocument from, EndpointDocument to, params (double X, double Y)[] points) =>
            new() { From = from, To = to, Points = points.Select(p => new PointDocument(p.X, p.Y)).ToList() };

        private static EndpointDocument Pin(int gate, int pin) => new() { Gate = gate, Pin = pin };

        private static EndpointDocument Junction(int key) => new() { Junction = key };

        private static SchematicEditor CreateEditor() => new(new TabControl());

        private static string Text(SchematicEditor editor) => ProjectSerializer.Serialize(editor.ExportProject());

        [TestMethod]
        public void Datei_und_Editor_erhalten_das_Projekt_unveraendert()
        {
            string expected = ProjectSerializer.Serialize(CreateSample());
            var editor = CreateEditor();

            editor.LoadProject(ProjectSerializer.Deserialize(expected));

            Assert.AreEqual(expected, Text(editor));
        }

        [TestMethod]
        public void Neues_Projekt_beginnt_mit_benannter_Seite()
        {
            var pages = CreateEditor().ExportProject().Pages;

            Assert.HasCount(1, pages);
            Assert.AreEqual("Neuer Schaltplan 1", pages[0].Title);
        }

        [TestMethod]
        [DataRow(0.025)]
        [DataRow(10.0)]
        public void Laden_verschiebt_Elemente_neben_dem_Raster_nicht(double gridStep)
        {
            var project = CreateSample();
            project.Settings.GridStepMillimeters = gridStep;
            var editor = CreateEditor();

            editor.LoadProject(project);

            Assert.AreEqual(ProjectSerializer.Serialize(project), Text(editor));
        }

        [TestMethod]
        public void Alle_Gattertypen_lassen_sich_speichern_und_laden()
        {
            var page = new PageDocument { Title = "Alle" };
            foreach (var type in Enum.GetValues<GateType>().Where(t => t != GateType.None))
            {
                bool isDelay = DelayGateModel.IsDelayType(type);
                bool isSignal = SignalFlagModel.IsSignalType(type);
                bool usesTime2 = type is GateType.DelayOnOff or GateType.DelayTriggerPulse;
                page.Gates.Add(new GateDocument
                {
                    Key = page.Gates.Count,
                    Type = type,
                    Id = isSignal ? null : page.Gates.Count,
                    X = page.Gates.Count * 100,
                    Time1 = isDelay ? (ushort)33 : null,
                    Time2 = usesTime2 ? (ushort)44 : null,
                    Signal = isSignal ? "Licht" : null
                });
            }

            string expected = ProjectSerializer.Serialize(new ProjectDocument { Pages = [page] });
            var editor = CreateEditor();
            editor.LoadProject(ProjectSerializer.Deserialize(expected));

            Assert.AreEqual(expected, Text(editor));
        }

        [TestMethod]
        public void Speichern_und_Oeffnen_setzen_Aenderungsstatus_und_Pfad()
        {
            string path = Path.Combine(Path.GetTempPath(), $"smaho-test-{Guid.NewGuid():N}.smaho");
            try
            {
                var editor = CreateEditor();
                Assert.IsFalse(editor.IsModified);

                editor.LoadProject(CreateSample());
                Assert.IsTrue(editor.IsModified);

                editor.SaveProject(path);
                Assert.IsFalse(editor.IsModified);
                Assert.AreEqual(path, editor.ProjectPath);
                string saved = Text(editor);

                editor.GridStepMillimeters = 5;
                Assert.IsTrue(editor.IsModified);

                editor.NewProject();
                Assert.IsFalse(editor.IsModified);
                Assert.IsNull(editor.ProjectPath);
                Assert.AreEqual(2.5, editor.GridStepMillimeters);

                editor.OpenProject(path);
                Assert.IsFalse(editor.IsModified);
                Assert.AreEqual(saved, Text(editor));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void Leitung_ohne_Linienfuehrung_wird_automatisch_verlegt()
        {
            var project = CreateSample();
            project.Pages[0].Nets[1].Segments[0].Points.Clear();
            var editor = CreateEditor();

            editor.LoadProject(project);

            var points = editor.ExportProject().Pages[0].Nets[1].Segments[0].Points;
            Assert.AreEqual(new PointDocument(280, 20), points[0]);
            Assert.AreEqual(new PointDocument(400.5, 20), points[^1]);
        }

        [TestMethod]
        public void Leitungsenden_folgen_den_Anschluessen_wenn_die_Datei_nicht_mehr_passt()
        {
            var project = CreateSample();
            project.Pages[0].Gates[2].Y = 30;
            var editor = CreateEditor();

            editor.LoadProject(project);

            var points = editor.ExportProject().Pages[0].Nets[1].Segments[0].Points;
            Assert.AreEqual(new PointDocument(400.5, 50), points[^1]);
            for (int i = 1; i < points.Count; i++)
                Assert.IsTrue(points[i].X == points[i - 1].X || points[i].Y == points[i - 1].Y, "Leitung ist schräg.");
        }

        public static IEnumerable<object[]> InvalidProjects()
        {
            static object[] Case(string name, Action<ProjectDocument> damage) => [name, damage];

            yield return Case("keine Seiten", p => p.Pages.Clear());
            yield return Case("Raster 0", p => p.Settings.GridStepMillimeters = 0);
            yield return Case("ID doppelt über Seiten", p => p.Pages[1].Gates[0].Id = 3);
            yield return Case("ID zu groß", p => p.Pages[1].Gates[1].Id = 20);
            yield return Case("ID fehlt", p => p.Pages[1].Gates[1].Id = null);
            yield return Case("Signal-Flagge mit ID", p => p.Pages[0].Gates.Add(new GateDocument { Key = 9, Type = GateType.SignalTarget, Id = 0 }));
            yield return Case("Signal mit zwei Quellen", p =>
            {
                p.Pages[0].Gates.Add(new GateDocument { Key = 9, Type = GateType.SignalSource, Signal = "Licht" });
                p.Pages[1].Gates.Add(new GateDocument { Key = 9, Type = GateType.SignalSource, Signal = "licht" });
            });
            static Action<ProjectDocument> AddName(GateType type, int id, string name) =>
                p => p.IoNames.Add(new IoNameDocument { Type = type, Id = id, Name = name });
            yield return Case("Name für ein Gatter", AddName(GateType.And, 0, "X"));
            yield return Case("Name für Eingang 256", AddName(GateType.DIn, 256, "X"));
            yield return Case("Name für virtuellen Eingang 64", AddName(GateType.VIn, 64, "X"));
            yield return Case("Name für Port -1", AddName(GateType.DOut, -1, "X"));
            yield return Case("Port mit zwei Namen", AddName(GateType.DIn, 7, "X"));
            yield return Case("Name mit 33 Byte", AddName(GateType.DOut, 5, new string('a', 31) + "ä"));
            yield return Case("Name mit Steuerzeichen", AddName(GateType.DOut, 5, "a\0b"));
            yield return Case("Typ fehlt", p => p.Pages[0].Gates[0].Type = GateType.None);
            yield return Case("Zeit zu groß", p => p.Pages[0].Gates[2].Time1 = 54001);
            yield return Case("Gatterverweis doppelt", p => p.Pages[0].Gates[1].Key = 0);
            yield return Case("Anschluss unbekannt", p => p.Pages[0].Nets[1].Segments[0].To.Pin = 9);
            yield return Case("Abzweig unbekannt", p => p.Pages[0].Nets[0].Junctions.Clear());
            yield return Case("Anschluss in zwei Netzen", p => p.Pages[0].Nets[1].Segments[0].To = Pin(1, 0));
            yield return Case("zwei Ausgänge", p => p.Pages[0].Nets[0].Segments[2].To = Pin(1, 4));
            yield return Case("leeres Netz", p => p.Pages[0].Nets.Add(new NetDocument()));
            yield return Case("Netz nicht zusammenhängend", p => p.Pages[1].Nets[0].Segments.Add(Segment(Pin(0, 0), Pin(1, 1))));
        }

        [TestMethod]
        [DynamicData(nameof(InvalidProjects))]
        public void Fehlerhaftes_Projekt_wird_abgelehnt_und_das_aktuelle_bleibt_erhalten(string name, Action<ProjectDocument> damage)
        {
            var editor = CreateEditor();
            editor.LoadProject(CreateSample());
            string before = Text(editor);
            var damaged = CreateSample();
            damage(damaged);

            Assert.ThrowsExactly<InvalidDataException>(() => editor.LoadProject(damaged), name);

            Assert.AreEqual(before, Text(editor), name);
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("kein JSON")]
        [DataRow("[]")]
        [DataRow("{}")]
        [DataRow("""{ "formatVersion": "1" }""")]
        [DataRow("""{ "formatVersion": 1, "pages": null }""")]
        [DataRow("""{ "formatVersion": 1, "pages": [ null ] }""")]
        [DataRow("""{ "formatVersion": 3, "ioNames": null, "pages": [] }""")]
        [DataRow("""{ "formatVersion": 3, "ioNames": [ null ], "pages": [] }""")]
        [DataRow("""{ "formatVersion": 3, "ioNames": [ { "type": "DIn", "id": 0, "name": null } ], "pages": [] }""")]
        [DataRow("""{ "formatVersion": 1, "pages": [ { "gates": [ { "type": "Unbekannt" } ] } ] }""")]
        [DataRow("""{ "formatVersion": 1, "pages": [ { "nets": [ { "segments": [ { "points": "1;2" } ] } ] } ] }""")]
        public void Unlesbare_Datei_wird_abgelehnt(string json)
        {
            Assert.ThrowsExactly<InvalidDataException>(() => ProjectSerializer.Deserialize(json));
        }

        [TestMethod]
        [DataRow(1)]
        [DataRow(2)]
        public void Datei_mit_Format_1_oder_2_wird_gelesen_und_als_aktuelles_Format_gespeichert(int version)
        {
            string json = $$"""
                { "formatVersion": {{version}}, "settings": { "gridStepMillimeters": 2.5 }, "pages": [ { "title": "Alt", "gates": [
                    { "key": 0, "type": "DIn", "id": 4, "x": 0, "y": 0 },
                    { "key": 1, "type": "DelayOn", "id": 2, "x": 200, "y": 20, "time1": 15 } ],
                  "nets": [ { "segments": [ { "from": { "gate": 0, "pin": 0 }, "to": { "gate": 1, "pin": 0 }, "points": "80,40 200,40" } ] } ] } ] }
                """;
            var editor = CreateEditor();

            editor.LoadProject(ProjectSerializer.Deserialize(json));

            var project = editor.ExportProject();
            Assert.AreEqual(ProjectDocument.CurrentFormatVersion, project.FormatVersion);
            CollectionAssert.AreEqual(new int?[] { 4, 2 }, project.Pages[0].Gates.Select(g => g.Id).ToList());
            Assert.HasCount(1, project.Pages[0].Nets);
            Assert.IsEmpty(project.IoNames);
        }

        [TestMethod]
        public void Neuere_Formatversion_wird_abgelehnt()
        {
            string json = $$"""{ "formatVersion": {{ProjectDocument.CurrentFormatVersion + 1}}, "pages": "etwas Neues" }""";

            var ex = Assert.ThrowsExactly<InvalidDataException>(() => ProjectSerializer.Deserialize(json));

            StringAssert.Contains(ex.Message, "neueren Programmversion");
        }
    }
}
