using System.Text;

namespace SmaHo_C_IDE.Models
{
    /// <summary>
    /// Regeln für die Ein-/Ausgänge (Ports) des Controllers. Ein Port ist durch Art (<see cref="GateType.DIn"/>,
    /// <see cref="GateType.DOut"/>, <see cref="GateType.VIn"/>, <see cref="GateType.VOut"/>) und ID festgelegt;
    /// die Portnummer in der Oberfläche ist genau diese ID, gezählt ab 0.
    /// </summary>
    public static class IoPort
    {
        /// <summary>
        /// Platz für einen Namen im EEPROM (UTF-8). Für virtuelle Ports hat die Firmware noch keinen
        /// Namensbereich, dort gilt vorsorglich dieselbe Grenze.
        /// </summary>
        public const int MaxNameBytes = 32;

        /// <summary>Hinweis für den Benutzer zu den Namen virtueller Ports.</summary>
        public const string VirtualNameHint =
            "Der Controller kann Namen virtueller Ein-/Ausgänge noch nicht speichern, sie stehen nur in der Projektdatei.";

        public static bool IsIoType(GateType type) => type is GateType.DIn or GateType.DOut or GateType.VIn or GateType.VOut;

        public static bool IsVirtual(GateType type) => type is GateType.VIn or GateType.VOut;

        /// <summary>Anzahl der Ports einer Art auf dem Controller.</summary>
        public static int GetCount(GateType type) => type switch
        {
            GateType.DIn or GateType.DOut => 256,
            GateType.VIn or GateType.VOut => 64,
            _ => throw new ArgumentException($"{type} ist kein Ein-/Ausgang.", nameof(type))
        };

        /// <summary>Kürzel vor der Portnummer wie bei Siemens LOGO!: I und Q, virtuell VI und VQ, z. B. "VI12".</summary>
        public static string GetPrefix(GateType type) => type switch
        {
            GateType.DIn => "I",
            GateType.DOut => "Q",
            GateType.VIn => "VI",
            GateType.VOut => "VQ",
            _ => throw new ArgumentException($"{type} ist kein Ein-/Ausgang.", nameof(type))
        };

        public static string GetLabel(GateType type, int id) => $"{GetPrefix(type)}{id}";

        /// <summary>Entfernt Leerzeichen am Rand; null, wenn kein Name übrig bleibt.</summary>
        public static string? NormalizeName(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

        /// <summary>Länge des Namens im EEPROM. Umlaute belegen 2 Byte, Emojis 4.</summary>
        public static int GetNameByteCount(string? name) => Encoding.UTF8.GetByteCount(NormalizeName(name) ?? string.Empty);

        /// <summary>Fehlermeldung für den Benutzer oder null, wenn der Name zulässig ist. Ein leerer Name ist zulässig.</summary>
        public static string? ValidateName(string? name)
        {
            int bytes = GetNameByteCount(name);
            if (bytes > MaxNameBytes)
                return $"Der Name ist mit {bytes} Byte zu lang, höchstens {MaxNameBytes} Byte sind möglich (Umlaute und Sonderzeichen belegen mehrere Byte).";

            return NormalizeName(name)?.Any(char.IsControl) == true ? "Der Name enthält unzulässige Steuerzeichen." : null;
        }
    }
}
