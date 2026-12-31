using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Core.Tests
{
    /// <summary>Texte und Rahmen in Projektdatei und Zwischenablage; der Compiler übergeht sie.</summary>
    [TestClass]
    public class AnnotationTests
    {
        private static TextDocument Text(string text = "Hinweis") => new() { X = 10, Y = -20, Text = text, Size = TextSize.Large, IsBold = true, Color = TextColor.Purple, HasFrame = true, HasBackground = true, FrameColor = FrameColor.Red };

        private static FrameDocument Frame() =>
            new() { X = -40, Y = 0, Width = 200, Height = 120, Title = "Küche\nund Bad", TitlePosition = FrameTitlePosition.BottomRight, WrapTitle = true, Color = FrameColor.Green };

        [TestMethod]
        public void Datei_uebersteht_Schreiben_und_Lesen()
        {
            var project = ProjectDocument.CreateEmpty();
            project.Pages[0].Texts.Add(Text("Zeile 1\nZeile 2"));
            project.Pages[0].Frames.Add(Frame());

            string json = ProjectSerializer.Serialize(project);
            var page = ProjectSerializer.Deserialize(json).Pages[0];

            Assert.AreEqual(Text("Zeile 1\nZeile 2"), page.Texts.Single());
            Assert.AreEqual(Frame(), page.Frames.Single());
            StringAssert.Contains(json, "\"color\": \"Green\"");
            StringAssert.Contains(json, "\"color\": \"Purple\"");
            StringAssert.Contains(json, "\"frameColor\": \"Red\"");
            StringAssert.Contains(json, "\"size\": \"Large\"");
            StringAssert.Contains(json, "\"titlePosition\": \"BottomRight\"");
        }

        [TestMethod]
        public void Rahmen_aus_Format_5_behaelt_Titel_oben_links_in_einer_Zeile()
        {
            const string content = """ "frames": [ { "x": 0, "y": 0, "width": 100, "height": 80, "title": "Alt", "color": "Blue" } ] """;
            var expected = new FrameDocument
            {
                Width = 100, Height = 80, Title = "Alt", TitlePosition = FrameTitlePosition.TopLeft, WrapTitle = false, Color = FrameColor.Blue
            };

            var file = ProjectSerializer.Deserialize($$"""{ "formatVersion": 5, "pages": [ { {{content}} } ] }""");
            var fragment = ProjectSerializer.DeserializeFragment($$"""{ "formatVersion": 5, "content": { {{content}} } }""");

            Assert.AreEqual(expected, AnnotationRules.Check(file.Pages[0].Frames.Single()));
            Assert.AreEqual(expected, AnnotationRules.Check(fragment.Content!.Frames.Single()));
        }

        [TestMethod]
        public void Text_aus_Format_6_bleibt_ohne_Rahmen_in_der_Standardfarbe()
        {
            var file = ProjectSerializer.Deserialize("""{ "formatVersion": 6, "pages": [ { "texts": [ { "x": 0, "y": 0, "text": "Alt", "size": "Large" } ] } ] }""");

            var expected = new TextDocument { Text = "Alt", Size = TextSize.Large, Color = TextColor.Default, HasFrame = false, HasBackground = false };
            Assert.AreEqual(expected, AnnotationRules.Check(file.Pages[0].Texts.Single()));
        }

        [TestMethod]
        public void Mehrzeiliger_Titel_bricht_immer_um()
        {
            Assert.IsTrue(AnnotationRules.Check(Frame() with { Title = "a\r\nb", WrapTitle = false }).WrapTitle);
            Assert.IsFalse(AnnotationRules.Check(Frame() with { Title = "a\r\n", WrapTitle = false }).WrapTitle);
        }

        [TestMethod]
        public void Aeltere_Datei_ohne_Texte_und_Rahmen_bleibt_lesbar()
        {
            var page = ProjectSerializer.Deserialize("""{ "formatVersion": 4, "pages": [ { "title": "Alt" } ] }""").Pages[0];

            Assert.IsEmpty(page.Texts);
            Assert.IsEmpty(page.Frames);
        }

        [TestMethod]
        [DataRow("\"texts\": null")]
        [DataRow("\"texts\": [ null ]")]
        [DataRow("\"texts\": [ { \"text\": null } ]")]
        [DataRow("\"texts\": [ { \"text\": \"A\", \"size\": \"Riesig\" } ]")]
        [DataRow("\"texts\": [ { \"text\": \"A\", \"size\": 1 } ]")]
        [DataRow("\"texts\": [ { \"text\": \"A\", \"color\": \"Pink\" } ]")]
        [DataRow("\"texts\": [ { \"text\": \"A\", \"frameColor\": 1 } ]")]
        [DataRow("\"frames\": null")]
        [DataRow("\"frames\": [ null ]")]
        [DataRow("\"frames\": [ { \"width\": 100, \"height\": 100, \"color\": \"Pink\" } ]")]
        [DataRow("\"frames\": [ { \"width\": 100, \"height\": 100, \"titlePosition\": \"Center\" } ]")]
        [DataRow("\"frames\": [ { \"width\": 100, \"height\": 100, \"titlePosition\": 1 } ]")]
        [DataRow("\"frames\": [ { \"width\": \"breit\", \"height\": 100 } ]")]
        public void Unlesbare_Angaben_werden_abgelehnt(string content)
        {
            Assert.ThrowsExactly<InvalidDataException>(
                () => ProjectSerializer.Deserialize($$"""{ "formatVersion": 5, "pages": [ { {{content}} } ] }"""));
            Assert.ThrowsExactly<InvalidDataException>(
                () => ProjectSerializer.DeserializeFragment($$"""{ "formatVersion": 5, "content": { "gates": [ { "type": "And" } ], {{content}} } }"""));
        }

        [TestMethod]
        public void Ausschnitt_darf_nur_aus_Text_oder_Rahmen_bestehen()
        {
            foreach (var content in new[] { new PageDocument { Texts = [Text()] }, new PageDocument { Frames = [Frame()] } })
            {
                string json = ProjectSerializer.SerializeFragment(new FragmentDocument { Content = content });
                Assert.AreEqual(json, ProjectSerializer.SerializeFragment(ProjectSerializer.DeserializeFragment(json)));
            }
        }

        [TestMethod]
        [DataRow("")]
        [DataRow(" \n\t ")]
        [DataRow("a\0b")]
        [DataRow("a\u001bb")]
        public void Ungueltiger_Text_wird_abgelehnt(string text) =>
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Text(text)));

        [TestMethod]
        public void Laengen_sind_begrenzt()
        {
            Assert.IsNull(AnnotationRules.ValidateText(new string('a', AnnotationRules.MaxTextLength)));
            Assert.IsNotNull(AnnotationRules.ValidateText(new string('a', AnnotationRules.MaxTextLength + 1)));
            Assert.IsNull(AnnotationRules.ValidateTitle(new string('a', AnnotationRules.MaxTitleLength)));
            Assert.IsNotNull(AnnotationRules.ValidateTitle(new string('a', AnnotationRules.MaxTitleLength + 1)));
            Assert.IsNull(AnnotationRules.ValidateTitle("zwei\nZeilen"));
            Assert.IsNotNull(AnnotationRules.ValidateTitle("a\0b"));
        }

        [TestMethod]
        public void Umbrueche_und_Leerraum_werden_vereinheitlicht()
        {
            Assert.AreEqual("  a\nb\nc", AnnotationRules.NormalizeText("\r\n  a\r\nb\rc \r\n\r\n"));
            Assert.AreEqual("Bad", AnnotationRules.NormalizeTitle("  Bad "));
            Assert.AreEqual("a\nb\nc", AnnotationRules.NormalizeTitle("\r\n a\r\nb\rc \r\n"));
            Assert.IsNull(AnnotationRules.NormalizeTitle("  "));
        }

        [TestMethod]
        [DataRow(double.NaN)]
        [DataRow(double.PositiveInfinity)]
        [DataRow(-1e7)]
        public void Ungueltige_Position_wird_abgelehnt(double value)
        {
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Text() with { X = value }));
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Text() with { Y = value }));
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Frame() with { X = value }));
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Frame() with { Y = value }));
        }

        [TestMethod]
        [DataRow(double.NaN)]
        [DataRow(double.PositiveInfinity)]
        [DataRow(-100.0)]
        [DataRow(0.0)]
        [DataRow(39.9)]
        [DataRow(1e7)]
        public void Ungueltige_Rahmengroesse_wird_abgelehnt(double value)
        {
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Frame() with { Width = value }));
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Frame() with { Height = value }));
        }

        [TestMethod]
        public void Unbekannte_Groesse_Farbe_und_Lage_werden_abgelehnt()
        {
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Text() with { Size = (TextSize)99 }));
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Text() with { Color = (TextColor)99 }));
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Text() with { FrameColor = (FrameColor)99 }));
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Frame() with { Color = (FrameColor)99 }));
            Assert.ThrowsExactly<InvalidDataException>(() => AnnotationRules.Check(Frame() with { TitlePosition = (FrameTitlePosition)99 }));
        }

        [TestMethod]
        public void EEPROM_Abbild_Meldungen_und_Auslastung_sind_mit_und_ohne_gleich()
        {
            var builder = new SchematicBuilder();
            var page = builder.AddPage();
            page.AddFirmwareExample();
            page.Add(GateType.And, 5); // unverbunden, ergibt Warnungen
            var without = EepromCompiler.Compile(builder.Document);

            page.Page.Texts.AddRange([Text(), Text("I0")]);
            page.Page.Frames.Add(Frame());

            // Auch eine Seite ohne Gatter und selbst ungültige Angaben gehen den Compiler nichts an
            builder.AddPage().Page.Frames.Add(new FrameDocument { Width = -1 });
            var with = EepromCompiler.Compile(builder.Document);

            Assert.IsNotNull(without.Image);
            CollectionAssert.AreEqual(without.Image, with.Image);
            Assert.IsNotEmpty(without.Messages);
            CollectionAssert.AreEqual(without.Messages.Select(m => m.Text).ToList(), with.Messages.Select(m => m.Text).ToList());
            CollectionAssert.AreEqual(without.Usage.ToList(), with.Usage.ToList());
        }
    }
}
