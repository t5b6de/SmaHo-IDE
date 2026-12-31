# Symbole

Vorlagen für das Programmsymbol, die Symbole der Fenster und das der Projektdateien. Die fertigen Dateien (`.ico` und `App.png`) liegen in `SmaHo-C IDE/Resources/` und werden nie von Hand geändert.

1. SVG in diesem Ordner ändern (Texteditor oder z. B. Inkscape).
2. Alle Dateien neu erzeugen, braucht nur Windows PowerShell und Microsoft Edge:
   ```powershell
   powershell -ExecutionPolicy Bypass -File Tools\Symbole\SymboleErzeugen.ps1
   ```
3. IDE neu bauen. Zeigt der Explorer noch das alte Symbol, liegt das an seinem Zwischenspeicher.

| Vorlage | Verwendung |
|---|---|
| `App` | Programm, Hauptfenster; als `App.png` (512 px) das Logo im Info-Dialog |
| `Info` | Titelleiste des Info-Dialogs |
| `Settings` | Einstellungen |
| `ElementSettings` | Eigenschaften von Gattern, Texten und Rahmen |
| `IoNames` | Namen der Ein-/Ausgänge |
| `Print` | Drucken und PDF |
| `Help` | Bedienungshilfe |
| `Project` | Projektdateien (`.smaho`) im Explorer, vom Build in die exe eingebettet (`FileIcon.targets`); wirkt erst, wenn das Setup den Dateityp registriert |

- Jede `.ico` enthält 16, 20, 24, 32, 40, 48, 64 und 256 px.
- `Name.svg` gilt für alle Größen, für die es keine eigene Zeichnung `Name-<Größe>.svg` gibt. Die eigenen Zeichnungen sind vereinfacht und auf die Pixel ausgerichtet, damit sie in der Titelleiste scharf bleiben.
- Neues Symbol: `Name.svg` und `Name-16.svg` anlegen, erzeugen, im Fenster als `Icon` eintragen und in `AppIconTests` ergänzen.
