using SmaHo_C_IDE.Models;
using System.Buffers.Binary;
using System.Text;
using System.Text.Unicode;

namespace SmaHo_C_IDE.Compiler
{
    public enum EepromFormatKind
    {
        /// <summary>Gültige Formatseite in der Version, die diese IDE kennt.</summary>
        Valid,

        /// <summary>Gültige Formatseite einer anderen Version. Der Aufbau des übrigen Abbilds ist damit unbekannt.</summary>
        UnknownVersion,

        /// <summary>Weder Formatseite noch Logik oder Namen, z. B. ein gelöschtes EEPROM.</summary>
        Empty,

        /// <summary>Die Seite ist leer, das Abbild aber nicht: Format 2.2 oder eine abgebrochene Übertragung.</summary>
        Missing,

        /// <summary>Format 2.2: An Stelle der Formatseite stehen die Namen von Q252 bis Q255.</summary>
        LegacyNames,

        /// <summary>Etwas anderes, z. B. eine beschädigte Formatseite oder der Inhalt einer alten Firmware.</summary>
        Damaged
    }

    /// <summary>
    /// Formatseite am Ende des EEPROM (<c>eeprom-speicherlayout.md</c>, §4.8). Sie sagt, für welches Format das Abbild erzeugt
    /// wurde; ohne gültige Seite lässt die Firmware die Logik leer. Die Version zählt nur das Speicherformat und hat nichts mit
    /// der Version der Firmware zu tun, auch wenn beide gerade gleich lauten.
    /// </summary>
    /// <param name="Version">Nur bei gültiger Prüfsumme bekannt, sonst null.</param>
    public sealed record EepromFormat(EepromFormatKind Kind, Version? Version = null)
    {
        private const int CrcOffset = EepromLayout.PageSize - 2;

        /// <summary>Format, das diese IDE schreibt.</summary>
        public static Version Current { get; } = new(2, 3);

        /// <summary>Letztes Format ohne Formatseite. Es unterscheidet sich sonst nur im Ort der Namen von Q252 bis Q255.</summary>
        public static Version Legacy { get; } = new(2, 2);

        /// <summary>Mit <see cref="Upgrade"/> entsteht ein gültiges Abbild. Ob das sinnvoll ist, muss außer bei einem leeren der Benutzer entscheiden.</summary>
        public bool CanUpgrade => Kind is not (EepromFormatKind.Valid or EepromFormatKind.UnknownVersion);

        /// <summary>Erklärung für den Benutzer, ganze Sätze.</summary>
        public string Description => Kind switch
        {
            EepromFormatKind.Valid => $"Der Inhalt hat das Format {Version}.",
            EepromFormatKind.UnknownVersion =>
                $"Der Inhalt hat das Format {Version}, diese IDE kennt nur {Legacy} und {Current}. Er gehört wahrscheinlich zu einer anderen " +
                "Version der Firmware und der IDE.",
            EepromFormatKind.Empty => "Der Speicher ist leer.",
            EepromFormatKind.Missing =>
                $"Die Formatseite fehlt. Entweder hat der Inhalt noch das Format {Legacy}, oder eine Übertragung wurde abgebrochen; dann ist die " +
                "Schaltung unvollständig.",
            EepromFormatKind.LegacyNames =>
                $"Der Inhalt hat noch das Format {Legacy}: An Stelle der Formatseite stehen die Namen von Q252 bis Q255.",
            _ =>
                "Die Formatseite ist ungültig. Entweder ist der Inhalt beschädigt oder unvollständig übertragen, oder er stammt von einer alten " +
                "Firmware. Die Schaltung kann fehlerhaft sein."
        };

        /// <param name="image">Vollständiges Abbild.</param>
        public static EepromFormat Read(byte[] image)
        {
            var page = GetPage(image);
            if (BinaryPrimitives.ReadUInt16LittleEndian(page[CrcOffset..]) == ComputeCrc(page[..CrcOffset]))
            {
                var version = new Version(page[0], page[1]);
                return new EepromFormat(version == Current ? EepromFormatKind.Valid : EepromFormatKind.UnknownVersion, version);
            }

            if (!page.ContainsAnyExcept(EepromLayout.Unused))
            {
                bool hasContent = image.AsSpan(0, EepromLayout.LogicEnd).ContainsAnyExcept(EepromLayout.Unused)
                    || image.AsSpan(EepromLayout.NamesStart).ContainsAnyExcept(EepromLayout.Unused);
                return new EepromFormat(hasContent ? EepromFormatKind.Missing : EepromFormatKind.Empty);
            }

            return new EepromFormat(HoldsNames(page) ? EepromFormatKind.LegacyNames : EepromFormatKind.Damaged);
        }

        /// <summary>
        /// Liefert das Abbild im aktuellen Format, <paramref name="image"/> bleibt unverändert. Alte Namen von Q252 bis Q255 ziehen
        /// an ihre neue Adresse um, aus einer beschädigten Seite wird nichts übernommen.
        /// </summary>
        /// <exception cref="InvalidOperationException">Die Formatseite ist gültig.</exception>
        public static byte[] Upgrade(byte[] image)
        {
            var format = Read(image);
            if (!format.CanUpgrade)
                throw new InvalidOperationException($"Ein Abbild im Format {format.Version} lässt sich nicht umstellen.");

            byte[] upgraded = [.. image];
            if (format.Kind == EepromFormatKind.LegacyNames)
                GetPage(image).CopyTo(upgraded.AsSpan(EepromLayout.NamesStart));
            WritePage(upgraded);
            return upgraded;
        }

        /// <summary>
        /// Übernimmt die reservierten Bytes aus dem Inhalt der Steuerung: Dort können einmal Einstellungen stehen, die diese IDE
        /// nicht kennt. Nur wenn beide Seiten gültig sind, sonst kommt <paramref name="target"/> unverändert zurück.
        /// </summary>
        public static byte[] KeepReserved(byte[] current, byte[] target)
        {
            if (Read(current).Kind != EepromFormatKind.Valid || Read(target).Kind != EepromFormatKind.Valid)
                return target;

            // Gleiche Version, also unterscheiden sich die Seiten nur in den reservierten Bytes und der Prüfsumme darüber
            byte[] merged = [.. target];
            GetPage(current).CopyTo(merged.AsSpan(EepromLayout.FormatPageStart));
            return merged;
        }

        /// <summary>Schreibt eine neue Formatseite, reservierte Bytes bleiben unbenutzt.</summary>
        internal static void WritePage(byte[] image)
        {
            var page = image.AsSpan(EepromLayout.FormatPageStart, EepromLayout.PageSize);
            page.Fill(EepromLayout.Unused);
            page[0] = (byte)Current.Major;
            page[1] = (byte)Current.Minor;
            BinaryPrimitives.WriteUInt16LittleEndian(page[CrcOffset..], ComputeCrc(page[..CrcOffset]));
        }

        private static ReadOnlySpan<byte> GetPage(byte[] image) => image.AsSpan(EepromLayout.FormatPageStart, EepromLayout.PageSize);

        /// <summary>
        /// Streng, damit eine beschädigte Formatseite nicht als Name durchgeht: Jeder der vier Plätze ist ganz leer oder enthält
        /// einen zulässigen, mit 0x00 aufgefüllten Namen.
        /// </summary>
        private static bool HoldsNames(ReadOnlySpan<byte> page)
        {
            for (int start = 0; start < page.Length; start += IoPort.MaxNameBytes)
            {
                var slot = page.Slice(start, IoPort.MaxNameBytes);
                if (!slot.ContainsAnyExcept(EepromLayout.Unused))
                    continue;

                var name = slot.TrimEnd((byte)0);
                if (name.Contains((byte)0) || !Utf8.IsValid(name))
                    return false;

                string text = Encoding.UTF8.GetString(name);
                if (IoPort.NormalizeName(text) == null || IoPort.ValidateName(text) != null)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// CRC-16/CCITT-FALSE wie in den Paketen, aber im EEPROM Little Endian. Bewusst ein zweites Mal statt eines Verweises:
        /// Diese Bibliothek und die des Protokolls kennen einander nicht.
        /// </summary>
        private static ushort ComputeCrc(ReadOnlySpan<byte> data)
        {
            ushort crc = 0xFFFF;
            foreach (byte value in data)
            {
                crc ^= (ushort)(value << 8);
                for (int bit = 0; bit < 8; bit++)
                    crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1);
            }

            return crc;
        }
    }
}
