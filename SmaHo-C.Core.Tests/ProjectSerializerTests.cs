using Microsoft.VisualStudio.TestTools.UnitTesting;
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
    }
}
