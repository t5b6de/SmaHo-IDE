using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Core.Tests
{
    /// <summary>Prüfungen beim Lesen der Projektdatei, unabhängig vom Editor.</summary>
    [TestClass]
    public class ProjectSerializerTests
    {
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
        public void Neuere_Formatversion_wird_abgelehnt()
        {
            string json = $$"""{ "formatVersion": {{ProjectDocument.CurrentFormatVersion + 1}}, "pages": "etwas Neues" }""";

            var ex = Assert.ThrowsExactly<InvalidDataException>(() => ProjectSerializer.Deserialize(json));

            StringAssert.Contains(ex.Message, "neueren Programmversion");
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("[]")]
        [DataRow("""{ "formatVersion": 1 }""")]
        [DataRow("""{ "formatVersion": 1, "content": null }""")]
        [DataRow("""{ "formatVersion": 1, "content": { "gates": [] } }""")]
        [DataRow("""{ "formatVersion": 1, "content": { "gates": [ { "type": "None" } ] } }""")]
        [DataRow("""{ "formatVersion": 1, "content": { "gates": [ { "type": "And", "x": -2000000 } ] } }""")]
        [DataRow("""{ "formatVersion": 1, "content": { "gates": [ { "type": "And" } ], "nets": null } }""")]
        [DataRow("""{ "formatVersion": 1, "cutId": "x", "content": { "gates": [ { "type": "And" } ] } }""")]
        [DataRow("""{ "\ud800": 1, "formatVersion": 1 }""")]
        public void Unlesbarer_Ausschnitt_wird_abgelehnt(string json)
        {
            Assert.ThrowsExactly<InvalidDataException>(() => ProjectSerializer.DeserializeFragment(json));
        }

        [TestMethod]
        public void Ausschnitt_uebersteht_Schreiben_und_Lesen()
        {
            var fragment = new FragmentDocument
            {
                CutId = Guid.NewGuid(),
                Content = new PageDocument { Gates = [new GateDocument { Type = GateType.SignalSource, Signal = "Küche", X = 1.5 }] }
            };

            string json = ProjectSerializer.SerializeFragment(fragment);
            var read = ProjectSerializer.DeserializeFragment(json);

            Assert.AreEqual(fragment.CutId, read.CutId);
            Assert.AreEqual("Küche", read.Content!.Gates[0].Signal);
            Assert.AreEqual(json, ProjectSerializer.SerializeFragment(read));
            Assert.ThrowsExactly<InvalidDataException>(() => ProjectSerializer.Deserialize(json.Replace("content", "pages")));
        }
    }
}
