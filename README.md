# SmaHo-C IDE

Schaltplaneditor und Entwicklungsumgebung für eine selbst entwickelte Smart-Home-Steuerung auf Mikrocontroller-Basis (Logikgatter-Programmierung ähnlich Siemens LOGO!).

> **Projektstatus**: **Work in Progress (unvollständig)** – Schaltpläne lassen sich mit allen Gattertypen der Firmware zeichnen, verdrahten, speichern und laden, auch über mehrere Zeichnungen und mit Undo/Redo. Der Schaltplan lässt sich auf Fehler und auf die Auslastung des Controllers prüfen; das EEPROM-Abbild lässt sich als Binärdatei exportieren und wieder als Schaltplan importieren. Über das Netzwerk lässt sich der Inhalt des Controllers auslesen und der Schaltplan übertragen; beides ist an der echten Steuerung erprobt.

---

## Enthaltene Projekte (`SmaHo-C IDE.sln`)

| Projekt | Technologie | Beschreibung | Stand |
|---|---|---|---|
| **SmaHo-C IDE** | .NET 10 / WPF (C#) | Grafischer Schaltplaneditor für Logikgatter-Schaltungen | Teilimplementiert (`dev`) |
| **SmaHo-C.Core** | .NET 10 (C#, ohne WPF) | Modelle, Projektdatei, Pin-Tabelle der Gattertypen sowie der Compiler vom Schaltplan zum EEPROM-Abbild; für den Rückweg der Dekoder und die automatische Anordnung | Aktiv |
| **SmaHo-C.Protocol** | .NET 10 (C#, ohne WPF) | Verbindung zum Controller über TCP: Pakete, Lesen und Schreiben des EEPROM, Prüfsummen, Wiederholungen | Lesen und Übertragen am Gerät erprobt, auch mit CRC-16 |
| **SmaHo-C Debugger** | .NET 10 / WPF (C#) | TCP-Protokoll-Debugger zur Rohpaket-Kommunikation mit dem Controller (`0x5A`-Framing, EEPROM-Blöcke, CRC-8) | Wird nicht weiterentwickelt; funktioniert mit der aktuellen Firmware 2.3 nicht mehr, weil er die CRC-16 nicht kennt |
| **SmaHo-C.Core.Tests**, **SmaHo-C.Protocol.Tests**, **SmaHo-C IDE.Tests** | MSTest | Automatische Tests ohne bzw. mit WPF | Aktiv |

---

## Aktueller Funktionsstand (`SmaHo-C IDE`)

### Bereits implementiert
- **Hauptfenster & Navigation** (`MainWindow.xaml`)
  - Menüleiste mit Projektdateien, zuletzt geöffneten Projekten, Drucken, PDF-Export sowie Import und Export des EEPROM-Abbilds (`Datei`), Undo/Redo, Ausschneiden/Kopieren/Einfügen, Namen der Ein-/Ausgänge und neuen Zeichnungen (`Bearbeiten`), Zoom, Raster und Gatter-Leiste (`Ansicht`), Schaltplanprüfung, Übertragen, Lesen und Zurückspielen von Sicherungen des Controllers und Einstellungen (`Werkzeuge`) sowie Bedienungshilfe und Versionsangaben (`Hilfe`). Der Eintrag für die Debugfunktion ist bis zu ihrer Umsetzung ausgegraut.
  - Linke Werkzeugleiste mit Modus-Umschaltung (`Select`, `AddGate`, `Connect`, `Remove`) inkl. Tooltips, `Esc`-Abbruch und Statusleiste mit Live-Diagnose & Zählern der aktuellen Zeichnung.
  - Gatter-Leiste neben der Werkzeugleiste: alle Gattertypen mit Symbol und Namen in aufklappbaren Gruppen. Klick oder `Enter` startet das Platzieren, Ziehen auf die Zeichenfläche setzt genau ein Gatter. Die Gruppe `Beschriftung` enthält Texte und Rahmen. Der Button `Gatter hinzufügen` nimmt den zuletzt benutzten Typ; `Esc` oder Rechtsklick beendet das Platzieren. Breite, Sichtbarkeit (`Ansicht` > `Gatter-Leiste`) und aufgeklappte Gruppen bleiben gespeichert.
  - Mehrere Zeichnungen über Tabs (`+`-Tab für neue Zeichnungen), jede mit praktisch unbegrenzter Zeichenfläche.
  - Zoom mit dem Mausrad (10–800 %), Verschieben mit gedrückter mittlerer Maustaste, `Alles anzeigen` (`Pos1`) und `Zoom 100 %` (`Strg+0`).
  - Einstellbares Fangraster von 0,025 bis 10 mm (`Ansicht` > `Raster`, Standard 2,5 mm), als Punkte oder Linien im Hintergrund sichtbar. Beim Herauszoomen wird nur noch jede n-te Linie gezeigt.
  - Einstellungsdialog (`Werkzeuge` > `Einstellungen...`) mit getrennten Bereichen für das Programm (Design hell, dunkel oder wie Windows, Darstellung des Rasters, Gatterfarben, automatische Sicherung, Adresse der Steuerung, Vorgaben für neue Projekte; gespeichert pro Benutzer unter `%APPDATA%\SmaHo-C IDE\settings.json`) und das aktuelle Projekt.
- **Projektdateien & Undo/Redo**
  - Neu, Öffnen, Speichern und Speichern unter (`.smaho`, JSON) mit Rückfrage bei ungespeicherten Änderungen.
  - Ein Sternchen am Projektnamen in der Titelleiste und an den Reitern geänderter Zeichnungen zeigt ungespeicherte Änderungen. Rückgängig bis zum gespeicherten Stand entfernt es wieder; ohne Änderungen ist `Projekt speichern` im Menü ausgegraut.
  - Die letzten 10 Projekte unter `Datei` > `Zuletzt geöffnet`, das neueste oben, mit dem vollständigen Pfad als Tooltip. Fehlt eine Datei oder ist ihr Laufwerk nicht erreichbar, bietet die IDE an, den Eintrag zu entfernen; `Liste leeren` entfernt alle. Gespeichert pro Benutzer unter `%APPDATA%\SmaHo-C IDE\recent.json`.
  - Automatische Sicherung alle 5 Minuten (Abstand einstellbar, abschaltbar), sofern sich etwas geändert hat: `Hauptsteuerung.shc0` (neueste) bis `Hauptsteuerung.shc9` (älteste) neben der Projektdatei, jeweils vollständige Projektdateien. Öffnen über `Projekt öffnen...` mit dem Dateityp `Automatische Sicherungen`; Speichern fragt danach nach dem Ziel.
  - Noch nie gespeicherte Projekte werden bis zum ersten Speichern unter `%LOCALAPPDATA%\SmaHo-C IDE\Backups` gesichert. Nach einem Absturz bietet die IDE beim nächsten Start die neueste Sicherung an.
  - `Strg+Z` / `Strg+Y` für alle Änderungen am Schaltplan einschließlich Zeichnungen, bis zu 100 Schritte.
- **Drucken und PDF-Export** (`Datei` > `Drucken...` oder `Strg+P`, `Datei` > `Exportieren (PDF)...`)
  - Gemeinsamer Dialog mit Vorschau: aktuelle, alle oder ausgewählte Zeichnungen, A4 bis A1 im Quer- oder Hochformat. Leere Zeichnungen werden übersprungen.
  - Maßstab auf ein Blatt eingepasst (höchstens 1:1) oder fest von 1:1 bis 1:10; große Zeichnungen verteilen sich dann auf mehrere Blätter.
  - Abschaltbares Schriftfeld mit Projekt, Zeichnung, Blatt, Maßstab und Datum. Die zuletzt benutzten Optionen bleiben gespeichert.
  - PDF-Dateien enthalten Vektorgrafik und durchsuchbaren Text. Dafür muss der Windows-Drucker `Microsoft Print to PDF` vorhanden sein, der zu Windows 10 und 11 gehört.
- **Schaltplanprüfung** (`Werkzeuge` > `Schaltplan prüfen` oder `F7`, ohne Controller)
  - Ein- und ausklappbare Liste mit Fehlern und Warnungen. Doppelklick oder Enter springt zum Gatter, bei mehreren Fundstellen reihum; jede lässt sich auch einzeln anklicken.
  - Auslastung des Controllers: belegte und verfügbare Gatter, Listen sowie Ein- und Ausgänge. Mit Firmware 2.2 stehen 1000 Standardgatter, 45 Zeitfunktionen, 30 Modus-Schalter, 45 Listen sowie je 256 physische und 128 virtuelle Ein- und Ausgänge bereit, dazu mit dem neuesten Stand von 2.3 die 16 Benutzer-LEDs.
  - Nach einer Änderung am Schaltplan bleibt die Liste stehen und wird als veraltet gekennzeichnet.
- **EEPROM-Abbild exportieren** (`Datei` > `Exportieren (EEPROM-Abbild)...`, ohne Controller)
  - Speichert das vollständige Abbild (65536 Byte, `.bin`) des aktuellen, auch ungespeicherten Stands, um es von Hand zu übertragen. Bei Fehlern im Schaltplan entsteht keine Datei, bei Warnungen fragt die IDE nach.
  - Das Abbild enthält nur Logik und Namen der Ein-/Ausgänge, nicht die Zeichnung, und passt zum aktuellen Stand der Firmware 2.3 (Format 2.3). Das Projekt muss daher zusätzlich gespeichert werden.
- **EEPROM-Abbild importieren** (`Datei` > `Importieren (EEPROM-Abbild)...`, ohne Controller)
  - Öffnet ein Abbild (`.bin`) als neues, noch nicht gespeichertes Projekt. Speichern fragt nach einem Projektnamen, die Abbild-Datei bleibt unverändert.
  - Die Zeichnungen werden automatisch angeordnet: Signalfluss von links nach rechts, Zusammenhängendes auf einer Zeichnung, kleine Schaltungen gemeinsam auf einem Blatt A3 quer, Rückkopplungen laufen unter den Gattern zurück.
  - Nicht im Abbild enthalten sind die ursprüngliche Anordnung, Texte, Rahmen, Signal-Flaggen sowie unbenutzte Ein-/Ausgänge, LEDs und Modus-Schalter. Abbilder im früheren Format 2.2 öffnet die IDE nach einer Rückfrage; fehlerhafte und solche in einem unbekannten Format lehnt sie mit einer Erklärung ab.
- **Controller auslesen** (`Werkzeuge` > `Schaltplan von Controller lesen`)
  - Liest über das Netzwerkmodul das vollständige EEPROM (512 Seiten mit Prüfsumme). Adresse und Port (Vorgabe 8234) stehen in den Programmeinstellungen. Gesendet werden nur Lesebefehle; verbunden wird nur auf diesen Menüpunkt hin.
  - Während des Lesens bleibt der Schaltplan bedienbar. Eine Leiste am unteren Rand zeigt den Fortschritt und bietet danach an, das Abbild als Sicherung (`.bin`) zu speichern oder wie beim Import als neues Projekt zu öffnen.
  - Nötig ist der aktuelle Stand der Firmware 2.3, auch zum Übertragen. Frühe Stände von 2.3 melden dieselbe Nummer, benutzen aber noch Pakete ohne CRC-16; die IDE erkennt das und meldet, dass die Firmware zu alt ist. Andere Programme wie ioBroker müssen vorher getrennt werden.
- **An den Controller übertragen** (`Werkzeuge` > `Schaltplan an Controller übertragen`)
  - Prüft und übersetzt den aktuellen, auch ungespeicherten Stand, liest das EEPROM, sichert es und fragt nach, bevor etwas geschrieben wird. Geschrieben werden nur geänderte Seiten, jede wird verglichen; nach dem Neustart der Logik folgt eine Nachprüfung.
  - Jedes Abbild trägt eine Formatseite, ohne die die aktuelle Firmware die Logik leer laufen lässt. Sie wird vor Änderungen an der Logik ungültig gemacht und zuletzt geschrieben, damit nach einem Abbruch keine halbe Logik startet. Nach dem Aktualisieren einer Firmware ohne Formatseite muss der Schaltplan daher einmal übertragen werden.
  - Die laufende Logik wird dabei ersetzt: Flipflops, laufende Zeiten und Modus-Schalter beginnen von vorn. Während des Schreibens reagiert die Steuerung nicht auf Eingänge.
  - Sicherungen liegen unter `Dokumente\SmaHo-C IDE\Sicherungen der Steuerung` und werden nie automatisch gelöscht. `Werkzeuge` > `Sicherung an Controller zurückspielen...` schreibt eine solche Datei (`.bin`) zurück. Das frühere Format 2.2 wird dafür nach einer Rückfrage umgestellt, die Datei bleibt unverändert; bei Inhalt einer noch älteren Firmware folgt erst eine Warnung.
  - Scheitert das Schreiben, bleibt die Steuerung im Programmiermodus; `Erneut versuchen` setzt dort fort.
- **Gatter-Verwaltung & Platzierung**
  - ID-Pool-Verwaltung je Gatterkategorie (`IdManager`) inkl. ID-Freigabe beim Löschen.
  - Alle Gattertypen der Firmware sind platzierbar, mit Ein-/Ausgangs-Ankern und ID-Anzeige:

    | Gruppe | Gatter | ID-Anzeige |
    |---|---|---|
    | Ein-/Ausgänge | `DIn`, `DOut`, `VIn`, `VOut` | `I`, `Q`, `VI`, `VQ` (wie bei LOGO!) |
    | Benutzer-LEDs | USR1–USR4 auf Master und Slaves, mit Enable und Modus (Dauerlicht oder Blinken) | `P` |
    | Grundgatter | `AND`, `OR`, `NAND`, `NOR` (je 4 Eingänge), `XOR` (2), `NOT` (1) | `B` |
    | Flipflops | RS-Flipflop (Selbsthaltung), T-Flipflop (Stromstoßrelais) | `B` |
    | Zeitfunktionen | Einschalt-, Ausschalt-, Ein-/Ausschalt- und speichernde Einschaltverzögerung, Wischrelais, flankengetriggertes Wischrelais, Treppenlicht | `D` |
    | Modus-Schalter | MDS (Hand/Auto) mit 3 Eingängen und 3 Ausgängen | `M` |
    | Signal-Flaggen | Signal-Ausgang (Quelle) und Signal-Eingang (beliebig viele Ziele) | Zeichnung der Gegenstelle |
  - Zeichnungen per Doppelklick auf den Reiter umbenennen und über dessen Kontextmenü löschen (nicht möglich, solange Signale sie mit anderen Zeichnungen verbinden).
  - Zeichnungen umsortieren: Reiter mit der Maus ziehen, eine Markierung zeigt die Einfügestelle; oder `Nach links` / `Nach rechts` im Kontextmenü.
  - Zeichnungsübergreifende Signale über benannte Signal-Flaggen: Doppelklick benennt die Quelle bzw. wählt das Signal, Klick auf den Namen der Zeichnung springt zur Gegenstelle. Ziele ohne Quelle und Rückkopplungen über mehrere Zeichnungen werden als Warnung angezeigt.
  - Einstellungsdialog für Zeitfunktionen per Doppelklick in jedem Modus außer Löschen (0–5400 s, Auflösung 0,1 s); die eingestellte Zeit steht im Gatter.
  - Portnummer und Name (höchstens 32 Byte in UTF-8) aller physischen und virtuellen Ein-/Ausgänge per Doppelklick. Der Name gehört zum Port; belegte Ports lassen sich tauschen, auch über Zeichnungen hinweg. Im Gatter steht der Name gekürzt, vollständig im Tooltip.
  - Benutzer-LEDs: Platine und LED per Doppelklick wählen. Im Gatter steht die Beschriftung der Platine, z. B. „Slave 1 USR2“. Nötig ist der neueste Stand der Firmware 2.3, mit älteren bleibt die LED dunkel.
  - Übersichtstabelle aller Ein-/Ausgänge (`Bearbeiten` > `Namen der Ein-/Ausgänge...`), auch der nicht platzierten: Namen zügig über die Tastatur eingeben, mit Suche und Filter.
  - Fehlermeldung, wenn die Kapazität des Controllers für eine Gatterart erschöpft ist.
  - Mehrfachauswahl per Klick, Umschalt-/Strg-Klick, Auswahlrahmen oder `Strg+A`: gemeinsam verschieben oder mit `Entf` löschen. Leitungen zwischen den ausgewählten Gattern wandern unverändert mit.
  - Texte und Rahmen zum Beschriften und Gruppieren, ohne Einfluss auf die Logik: mehrzeilige Texte in vier Schriftgrößen und sechs Schriftfarben, auf Wunsch mit Rahmen und Hintergrund, Rahmen in fünf Farben mit ein- oder mehrzeiligem Titel, oben, in der Mitte oder unten und jeweils links, mittig oder rechts. Ein Rahmen wird mit der Maus aufgezogen, an Griffen in der Größe geändert und nimmt beim Verschieben alles mit, was vollständig in ihm liegt (mit `Alt` nur den Rahmen). Doppelklick öffnet die Eigenschaften, Änderungen sind sofort als Vorschau in der Zeichnung zu sehen; Auswählen, Löschen und Kopieren funktionieren gemeinsam mit Gattern.
  - Kopieren, Ausschneiden und Einfügen (`Strg+C`, `Strg+X`, `Strg+V`) an der Mausposition, auch zwischen Zeichnungen und mehreren geöffneten Fenstern der IDE. Belegte Ports und Signalnamen werden angepasst und gemeldet; reichen die Plätze des Controllers nicht, wird nichts eingefügt.
  - Verschieben von Gattern, Verzweigungspunkten (Lötpunkten mit Fang-Ring) und einzelnen orthogonalen Leitungsteilstücken auf der Zeichenfläche (`Select`-Modus) sowie Löschen von Gattern oder einzelnen Leitungen (`Remove`-Modus mit hervorgehobener Oberlayer-Linie).
- **Netz- & Graph-Verdrahtung (`NetGraphManager`, `MultiPolylineConnector`)**
  - Netze über die ganze Zeichnung: 1 Ausgang kann beliebig viele Eingänge treiben (die Prüfung meldet, wenn die Steuerung das nicht fasst); richtungsunabhängiges Verbinden von Pins, Knotenpunkten und bestehenden Leitungen (inkl. T-Abzweigungen mit Lötpunkt).
  - Automatische rechtwinklige Leitungsführung, die Überlappungen mit bestehenden Leitungen und senkrechte Stücke dicht an fremden Pins möglichst vermeidet.
  - Kreuzen sich Leitungen ohne Verbindung, läuft die zuletzt gezeichnete mit einem kleinen Bogen über die andere hinweg. Nach dem Öffnen einer Datei entscheidet die Reihenfolge darin.
  - Leitungen teilen (Werkzeug in der linken Leiste): Ein Klick teilt ein gerades Leitungsstück in zwei parallele, die sich danach getrennt verschieben lassen. Eine Vorschau zeigt die Stelle vorher; auf eine Linie zusammengeschoben, werden die Stücke wieder eins.
  - Verbinden per Ziehen oder Zeichnen per Klick (KiCad-/Eagle-Stil): Klick setzt eine Ecke, ohne eigene Ecken knickt die Leitung zwischen zwei Pins in der Mitte, Doppelklick auf das Ziel beendet, Rücktaste entfernt die letzte Ecke, `Esc`/Rechtsklick bricht ab.
  - Offene Teilnetze (mehrere verbundene Eingänge ohne Ausgang) werden gestrichelt in Orange dargestellt und lassen sich nachträglich mit einem Ausgang oder weiteren Teilnetzen zusammenführen.
  - Kurzschluss-Schutz (maximal 1 Ausgang pro Netz) mit Live-Vorschau (Blau = gültig, Gold = Rückkopplungshinweis, Rot = ungültig).
  - Trennen einzelner Leitungssegmente (`Remove`-Modus) inkl. Bereinigung überflüssiger Verzweigungspunkte und automatischer Aufspaltung in unabhängige Teilnetze per BFS.
  - Rückkopplungs-/Zyklus-Erkennung im gerichteten Gatter-Graphen per BFS mit Warnhinweis. Schleifen über Flipflops, Zeitfunktionen und Modus-Schalter sind unkritisch und werden nicht gemeldet.

### Noch unvollständig / offene Baustellen
1. **Controller-Anbindung**: Die Debugfunktion fehlt.
2. **Leitungsführung**: Leitungen weichen Gattern nicht aus.

---

## Bauen & Testen

Voraussetzung ist Windows mit dem .NET SDK ab Version 10.

```powershell
dotnet build "SmaHo-C IDE.sln"
dotnet test "SmaHo-C IDE.sln"
```

---

## Geplante Funktionen (Roadmap)

- **Controller-Kompilierung & Upload**:
  - Übersetzen des Schaltplans in das EEPROM-Abbild des Mikrocontrollers, anschließend Übertragung in 128-Byte-Seiten mit CRC-8, jedes Paket zusätzlich mit CRC-16. Format und Protokoll sind im Firmware-Repository `SmahoC-Firmware` unter `docs/` beschrieben (Abbild im Format 2.3; Übertragung ab dem aktuellen Stand der Firmware 2.3).
  - Der Compiler entsteht in `SmaHo-C.Core` in mehreren Schritten. Erledigt sind die Auslagerung der Modelle samt Pin-Tabelle, Prüfung des Schaltplans, Netzliste, EEPROM-Abbild samt Namen aller Ein-/Ausgänge, die Einbindung in die Oberfläche und die Anpassung an das Format 2.3. Auch die Übertragung zum Controller ist fertig und am Gerät erprobt.
  - **Hinweis zu Rückkopplungen**: Der Mikrocontroller arbeitet ereignisgesteuert und reicht nur Signaländerungen weiter. Eine schwingende Rückkopplung ohne Speicherglied (z. B. ein `NOT`-Gatter auf den eigenen Eingang) erzeugt endlos Ereignisse und blockiert die Logik dauerhaft. Der Editor warnt davor; der Compiler lehnt solche Schleifen ab.

---

## Projektstruktur & Dokumentation für KI-Assistenten

Für eine kompakte Einarbeitung von Sprachmodellen liegen strukturierte Projektzusammenfassungen im Repository:

- [AGENTS.md](AGENTS.md) – Einstiegspunkt: Wegweiser von der Aufgabe zu Code, Doku und Tests, feste Regeln und Stolperstellen.
- [docs/how-to.md](docs/how-to.md) – Schrittlisten für typische Erweiterungen, z. B. ein neuer Gattertyp.
- [docs/editor.md](docs/editor.md), [docs/editing.md](docs/editing.md) – Hauptfenster, Zeichenfläche, Auswahl, Kopieren, Texte und Rahmen.
- [docs/gates.md](docs/gates.md) – Gatter, Symbole, Einstellungen, Signale und Ein-/Ausgänge.
- [docs/routing-and-nets.md](docs/routing-and-nets.md) – Netze, Leitungsführung und Rückkopplungserkennung.
- [docs/project-and-settings.md](docs/project-and-settings.md) – Projektdatei, Undo/Redo, Einstellungen und Sicherungen.
- [docs/compiler.md](docs/compiler.md), [docs/printing.md](docs/printing.md), [docs/debugger-protocol.md](docs/debugger-protocol.md) – Compiler, Drucken und Controller-Protokoll.
- [docs/roadmap-and-specs.md](docs/roadmap-and-specs.md) – Offene Punkte, Entscheidungen, EEPROM-Format und spätere Ideen.
