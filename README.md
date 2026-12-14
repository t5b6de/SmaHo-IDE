# SmaHo-C IDE

Schaltplaneditor und Entwicklungsumgebung für eine selbst entwickelte Smart-Home-Steuerung auf Mikrocontroller-Basis (Logikgatter-Programmierung ähnlich Siemens LOGO!).

> **Projektstatus**: **Work in Progress (unvollständig)** – Grundfunktionen der UI und des Gatter-Editors sind angelegt; die Netz-/Verbindungslogik, fehlende Gattertypen, Undo/Redo, Projektdateien sowie der Mikrocontroller-Export/-Import befinden sich noch im Aufbau.

---

## Enthaltene Projekte (`SmaHo-C IDE.sln`)

| Projekt | Technologie | Beschreibung | Stand |
|---|---|---|---|
| **SmaHo-C IDE** | .NET 8 / WPF (C#) | Grafischer Schaltplaneditor für Logikgatter-Schaltungen | Teilimplementiert (`dev`) |
| **SmaHo-C Debugger** | .NET 8 / WPF (C#) | TCP-Protokoll-Debugger zur Rohpaket-Kommunikation mit dem Controller (`0x5A`-Framing, EEPROM-Blöcke, CRC-8) | Grundfunktionalität vorhanden |

---

## Aktueller Funktionsstand (`SmaHo-C IDE`)

### Bereits implementiert
- **Hauptfenster & Navigation** (`MainWindow.xaml`)
  - Menüleiste angelegt (`Datei`, `Bearbeiten`, `Werkzeuge`, `Hilfe` – noch ohne hinterlegte Aktionen).
  - Linke Werkzeugleiste mit Modus-Umschaltung (`Select`, `AddGate`, `Connect`, `Remove`) inkl. Tooltips, `Esc`-Abbruch und Statusleiste mit Live-Diagnose & Seitenzählern.
  - Dynamische Mehrseiten-Zeichenfläche über Tabs (`PagesTabControl` mit `+`-Tab für neue Seiten à `1600 × 1130` px).
- **Gatter-Verwaltung & Platzierung**
  - ID-Pool-Verwaltung je Gatterkategorie (`IdManager`) inkl. ID-Freigabe beim Löschen.
  - Implementierte Gatter-Controls mit Ein-/Ausgangs-Ankern und ID-Anzeige:
    - Digitaler Eingang (`DIn`, `I{id}`)
    - Digitaler Ausgang (`DOut`, `O{id}`)
    - `AND` (`B{id}`, 4 Eingänge, 1 Ausgang)
    - `OR` (`B{id}`, 4 Eingänge, 1 Ausgang)
  - Verschieben von Gattern, Verzweigungspunkten (Lötpunkten mit Fang-Ring) und einzelnen orthogonalen Leitungsteilstücken auf der Zeichenfläche (`Select`-Modus) sowie Löschen von Gattern oder einzelnen Leitungen (`Remove`-Modus mit hervorgehobener Oberlayer-Linie).
- **Netz- & Graph-Verdrahtung (`NetGraphManager`, `MultiPolylineConnector`)**
  - Seitenweite Netze: 1 Ausgang kann bis zu 15 Eingänge treiben; richtungsunabhängiges Verbinden von Pins, Knotenpunkten und bestehenden Leitungen (inkl. T-Abzweigungen mit Lötpunkt).
  - Offene Teilnetze (mehrere verbundene Eingänge ohne Ausgang) werden gestrichelt in Orange dargestellt und lassen sich nachträglich mit einem Ausgang oder weiteren Teilnetzen zusammenführen.
  - Kurzschluss-Schutz (maximal 1 Ausgang pro Netz) mit Live-Vorschau (Blau = gültig, Gold = Rückkopplungshinweis, Rot = ungültig).
  - Trennen einzelner Leitungssegmente (`Remove`-Modus) inkl. Bereinigung überflüssiger Verzweigungspunkte und automatischer Aufspaltung in unabhängige Teilnetze per BFS.
  - Rückkopplungs-/Zyklus-Erkennung im gerichteten Gatter-Graphen per BFS mit Warnhinweis.

### Noch unvollständig / offene Baustellen
1. **Fehlende Gatter-Controls**:
   - Im Menü bereits als `(geplant)` deaktiviert: `NAND`, `NOR`, `XOR`, `NOT`.
   - Weitere in `GateType` definierte Typen noch ohne View: `VIn`, `VOut`, `RSFlipFlop`, `TFlipFlop`, `Mds`, `DelayOn`, `DelayOff`, `DelayOnOff`, `DelayStoreOn`, `DelayPulse`, `DelayTriggerPulse`, `DelayStairLight`.
2. **Eigenschaftsdialoge & seitenübergreifende Signale**:
   - Dialoge zur Konfiguration von Gatter-Parametern und Benennung virtueller Ein-/Ausgänge über mehrere Tabs hinweg fehlen noch.
3. **Undo/Redo, Projektdateien & Controller-Anbindung**:
   - `Strg+Z` / `Strg+Y`, Speichern/Laden sowie C-Struct-Export/-Import stehen noch aus.

---

## Geplante Funktionen (Roadmap)

- **Vollständige Bearbeitungsfunktionen**:
  - `Strg+Z` (Rückgängig) und `Strg+Y` (Wiederholen) für alle Schaltplan-Aktionen. *(Copy/Paste vorerst nicht vorgesehen.)*
  - **Eigenschaftsdialoge** für Gatter (z. B. Zeitparameter bei Verzögerungsgliedern, Spezialgatter-Einstellungen).
  - **Seitenübergreifende Signale** über benannte virtuelle Gatter / Querverweise (Signal auf Seite A auf einen Bezeichner legen und auf anderen Seiten per Auswahl/Dialog wieder abgreifen).
- **Projekt-Speicherung**:
  - Speichern und Laden von Projektdateien inkl. Seitenstruktur und Gatter-Positionen.
- **Controller-Kompilierung & Upload**:
  - Übersetzen des Schaltplans in die C-Struct-/Binärstruktur des Mikrocontrollers (128-Byte-EEPROM-Pages mit CRC-8, Protokollanalogie in `SmaHo-C Debugger`). *(Genaue Binärspezifikation folgt.)*
  - **Hinweis zu Rückkopplungen**: Der Mikrocontroller arbeitet Gatter sequenziell in Ticks ab. Rückkopplungen (z. B. ein rückgekoppeltes `NOT`-Gatter als Taktgeber) führen zu keinem Laufzeitfehler, erzeugen jedoch lastabhängige Frequenzen und potenziell nicht deterministische Zwischenzustände (Warnung/Hinweis in IDE & Doku vorgesehen).
- **Rücklesen & Auto-Layout**:
  - Auslesen der aktiven Logik vom Controller und automatische Generierung eines Schaltplans ohne gespeicherte Koordinaten (Auto-Layout).

---

## Projektstruktur & Dokumentation für KI-Assistenten

Für eine kompakte Einarbeitung von Sprachmodellen liegen strukturierte Projektzusammenfassungen im Repository:

- [AGENTS.md](AGENTS.md) – Schlanker Einstiegspunkt mit Architektur, Status und bekannten Stolperstellen.
- [docs/architecture.md](docs/architecture.md) – Klassenübersicht, Anchor-System und `SmaHo-C Debugger`-Protokoll.
- [docs/routing-and-nets.md](docs/routing-and-nets.md) – Analyse der Verbindungs-/Netz-Logik und geplantes Graph-Modell.
- [docs/roadmap-and-specs.md](docs/roadmap-and-specs.md) – Fehlende Gattertypen, Undo/Redo, C-Binärformat und Auto-Layout.
