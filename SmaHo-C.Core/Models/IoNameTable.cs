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
            foreach (var (document, error) in Check(documents))
            {
                if (error != null)
                    throw new InvalidDataException(error);
                if (IoPort.NormalizeName(document.Name) is string name)
                    _names.Add((document.Type, document.Id), name);
            }
        }

        /// <summary>Prüft gespeicherte Namen einzeln; der Fehlertext ist null, wenn der Eintrag zulässig ist.</summary>
        public static IEnumerable<(IoNameDocument Document, string? Error)> Check(IEnumerable<IoNameDocument> documents)
        {
            var named = new HashSet<(GateType, int)>();
            foreach (var document in documents)
                yield return (document, GetError(document));

            string? GetError(IoNameDocument document)
            {
                if (!IoPort.HasNames(document.Type))
                    return $"Name \"{document.Name}\": {document.Type} ist kein Ein-/Ausgang mit Namen.";

                string label = IoPort.GetLabel(document.Type, document.Id);
                if (document.Id < 0 || document.Id >= IoPort.GetCount(document.Type))
                    return $"Name \"{document.Name}\": Den Port {label} gibt es nicht.";
                if (IoPort.ValidateName(document.Name) is string error)
                    return $"{label}: {error}";

                return IoPort.NormalizeName(document.Name) != null && !named.Add((document.Type, document.Id))
                    ? $"Der Port {label} hat mehr als einen Namen."
                    : null;
            }
        }

        /// <summary>Name des Ports; null, wenn keiner vergeben ist.</summary>
        public string? GetName(GateType type, int id) => _names.GetValueOrDefault((type, id));

        /// <summary>Vergibt einen Namen, ein leerer entfernt ihn.</summary>
        /// <exception cref="ArgumentException">Port unbekannt oder Name ungültig.</exception>
        public void SetName(GateType type, int id, string? name)
        {
            if (!IoPort.HasNames(type))
                throw new ArgumentException($"{type} ist kein Ein-/Ausgang mit Namen.", nameof(type));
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
