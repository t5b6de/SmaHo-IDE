# V1-Konverter

Einmal-Werkzeug für den Umstieg von Firmware 1.20: macht aus dem ausgelesenen EEPROM einer Steuerung ein Projekt für die SmaHo-C IDE und einen Bericht. Es ist kein Teil der IDE.

1. **Auslesen** (sendet nur Lesebefehle; ioBroker vorher trennen):
   ```powershell
   powershell -ExecutionPolicy Bypass -File Tools\V1-Konverter\EepromLesen.ps1 -Adresse <IP-Adresse>
   ```
2. **Umwandeln** (ohne Verbindung zur Steuerung):
   ```powershell
   dotnet run --project Tools\V1-Konverter -- "<Datei>.bin"
   ```
   Neben der `.bin`-Datei entstehen `<Datei>.smaho` und der Bericht `<Datei>.txt`. Vorhandene Dateien werden nie überschrieben: für einen neuen Lauf erst umbenennen oder löschen.
3. **Bericht lesen**, vor allem "Unterschiede zum alten Verhalten", und das Projekt in der IDE anpassen (z. B. virtuelle Eingänge für ioBroker).

## Was umgewandelt wird

| Firmware 1.20 | Schaltplan |
|---|---|
| `BUTTON` | Taster der Gruppe über OR auf ein T-Flipflop, dessen Ausgang auf alle Ausgänge |
| `MDS_SIG`, `MDS_MOD` | MDS mit derselben Nummer; `output` an Out, `led_a` an On, `led_b` an Off |
| `DELAY_BTN` | Flankengetriggertes Wischrelais |
| `BLINK_SWT` | RS-Flipflop mit Ein-/Ausschaltverzögerung als Rückkopplung, damit auch ein kurzer Druck die volle Zeit ergibt |

Alles andere lehnt das Programm mit einer Meldung ab, ebenso Ausgänge mit mehreren Funktionen und MDS mit einem anderen Startmodus als AUTO. Es schreibt dann nichts.

## Fallen in den Daten

- Die Namen liegen anders als in `shcfg.h`: Eingänge ab `0xC000`, Ausgänge ab `0x8000`.
- Einträge der Eingänge ab 128 überschneiden sich mit den Gruppen 0 bis 15 und werden nicht gelesen.
- Ausgänge ab 128 sind Platzhalter und entfallen, der Bericht nennt sie.

Ausgelesene Dateien und Berichte gehören nicht ins Repository. Die Tests (`SmaHo-C.Core.Tests/V1/`) vergleichen das Verhalten beider Firmware-Versionen mit erfundenen Daten.
