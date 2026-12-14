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
  - Linke Werkzeugleiste mit Modus-Umschaltung (`Select`, `AddGate`, `Connect`, `Remove`) über `EditMode`-Binding.
  - Dynamische Mehrseiten-Zeichenfläche über Tabs (`PagesTabControl` mit `+`-Tab für neue Seiten à `1600 × 1130` px).
- **Gatter-Verwaltung & Platzierung**
  - ID-Pool-Verwaltung je Gatterkategorie (`IdManager`) inkl. ID-Freigabe beim Löschen.
  - Implementierte Gatter-Controls mit Ein-/Ausgangs-Ankern und ID-Anzeige:
    - Digitaler Eingang (`DIn`, `I{id}`)
    - Digitaler Ausgang (`DOut`, `O{id}`)
    - `AND` (`B{id}`, 4 Eingänge, 1 Ausgang)
    - `OR` (`B{id}`, 4 Eingänge, 1 Ausgang)
  - Verschieben von Gattern auf der Zeichenfläche (`Select`-Modus) und Löschen von Gattern samt zugehöriger Verbindungen (`Remove`-Modus).
- **Basis-Verbindungen**
  - Zeichnen einer temporären Hilfslinie zwischen zwei Gatter-Ankern (`Connect`-Modus, Fangradius `8 px`).
  - Orthogonale 3-Segment-Verbindungslinien (`GateConnectionViewModel`), die sich beim Verschieben der Gatter vertikal mitbewegen.

### Noch unvollständig / offene Baustellen
1. **Netz- und Verbindungslogik (`MultiPolylineConnector` & `EditorPage.GetNearestAnchor`)**:
   - Abzweigen von bzw. Anschließen an bestehende Verbindungslinien (T-Verbindungen mit Verbindungspunkt) fehlt.
   - Seitenweite Netz-Zusammenführung (1 Ausgang → bis zu 15 Eingänge) und Prüfung auf mehrere Ausgänge im selben Netz ("Kurzschluss") fehlen aktuell über mehrere `MultiPolylineConnector`-Instanzen hinweg.
   - Zwischenzustände (z. B. zunächst zwei Eingänge verbinden, später mit einem Ausgang verknüpfen) und richtungsunabhängiges Ziehen (Eingang → Ausgang) fehlen.
   - Rückkopplungs-/Zyklusprüfung (Graph / Adjazenzliste mit BFS/DFS) ist konzipiert, aber noch nicht umgesetzt.
   - Einzelne Verbindungslinien direkt per Klick löschen (`Remove`-Modus) fehlt.
2. **Fehlende Gatter-Controls**:
   - Im Menü bereits auswählbar, aber noch ohne UI-Control (`NotImplementedException` bei Platzierung): `NAND`, `NOR`, `XOR`, `NOT`.
   - Weitere in `GateType` definierte Typen noch ohne View: `VIn`, `VOut`, `RSFlipFlop`, `TFlipFlop`, `Mds`, `DelayOn`, `DelayOff`, `DelayOnOff`, `DelayStoreOn`, `DelayPulse`, `DelayTriggerPulse`, `DelayStairLight`.
3. **Bekannte kleine Fehler im Bestand**:
   - `IdManager`: `DIn` und `DOut` greifen vertauscht auf `_DOut` bzw. `_DIn` zu.
   - `GateFactory`: `GateType.VOut` erzeugt derzeit `VirtualInputGateViewModel` statt `VirtualOutput...`.
   - `LogicGateBaseViewModel.GetSpecificAnchorFromIndex`: Off-by-one in der Bereichsprüfung.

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
