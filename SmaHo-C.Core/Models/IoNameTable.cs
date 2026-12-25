using SmaHo_C_IDE.Models.Project;
using System.IO;

namespace SmaHo_C_IDE.Models
{
    /// <summary>
    /// Namen aller Ein-/Ausgänge eines Projekts, auch der nicht platzierten. Namen müssen nicht eindeutig sein.
    /// </summary>
    public sealed class IoNameTable
    {
        private readonly Dictionary<(GateType Type, int Id), string> _names = [];

        public IoNameTable()
        {
        }

        /// <exception cref="InvalidDataException">Port unbekannt oder doppelt, Name ungültig.</exception>
        public IoNameTable(IEnumerable<IoNameDocument> documents)
        {
            foreach (var document in documents)
            {
                if (!IoPort.IsIoType(document.Type))
                    throw new InvalidDataException($"Name \"{document.Name}\": {document.Type} ist kein Ein-/Ausgang.");
                if (document.Id < 0 || document.Id >= IoPort.GetCount(document.Type))
                    throw new InvalidDataException($"Name \"{document.Name}\": Den Port {IoPort.GetLabel(document.Type, document.Id)} gibt es nicht.");

                string label = IoPort.GetLabel(document.Type, document.Id);
                if (IoPort.ValidateName(document.Name) is string error)
                    throw new InvalidDataException($"{label}: {error}");
                if (IoPort.NormalizeName(document.Name) is not string name)
                    continue;
                if (!_names.TryAdd((document.Type, document.Id), name))
                    throw new InvalidDataException($"Der Port {label} hat mehr als einen Namen.");
            }
        }

        /// <summary>Name des Ports; null, wenn keiner vergeben ist.</summary>
        public string? GetName(GateType type, int id) => _names.GetValueOrDefault((type, id));

        /// <summary>Vergibt einen Namen, ein leerer entfernt ihn.</summary>
        /// <exception cref="ArgumentException">Port unbekannt oder Name ungültig.</exception>
        public void SetName(GateType type, int id, string? name)
        {
            if (id < 0 || id >= IoPort.GetCount(type))
                throw new ArgumentOutOfRangeException(nameof(id));
            if (IoPort.ValidateName(name) is string error)
                throw new ArgumentException(error, nameof(name));

            if (IoPort.NormalizeName(name) is string normalized)
                _names[(type, id)] = normalized;
            else
                _names.Remove((type, id));
        }

        /// <summary>Alle vergebenen Namen in fester Reihenfolge, damit gleiche Stände gleiche Dateien ergeben.</summary>
        public List<IoNameDocument> Export() => _names
            .OrderBy(n => n.Key.Type)
            .ThenBy(n => n.Key.Id)
            .Select(n => new IoNameDocument { Type = n.Key.Type, Id = n.Key.Id, Name = n.Value })
            .ToList();
    }
}
