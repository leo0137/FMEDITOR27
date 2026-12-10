# FMEDITOR27

Echtzeit-Editor für **Football Manager 27**: liest Spieler, Vereine und Nationen direkt aus dem Arbeitsspeicher
des laufenden Spiels, macht sie durchsuchbar und soll sie (ab Phase 2) sicher bearbeiten können.
Inspiriert von Echtzeit-Editoren wie FMRTE – ein unabhängiges Projekt ohne Verbindung zu Sports Interactive oder FMRTE.

> **Status: Phase 2.5.** `offsets/offsets_fm27.json` enthält das **live gemessene und geprüfte** Layout von FM27 (Steam, 27.2.0; das alte 27.0.0-Layout liegt in `offsets_fm27_27.0.0.json`):
> Personenliste, Namen, Geburtsdatum, CA/PA, alle Attribute, Persönlichkeit. `fmprobe pruefen` liest 125.666 Spieler, alle plausibel.
> Noch nicht enthalten: Verein, Fitness, Moral. Die Mock-Welt nutzt das Platzhalter-Layout `offsets/offsets_mock.json`.

![Spieler-Editor im Schreibmodus (Mock-Daten)](docs/screenshot.png)

## Schnellstart

Voraussetzung: [.NET 10 SDK](https://dotnet.microsoft.com/download) (Windows, Linux oder macOS).

```powershell
.\build.ps1          # Windows: Restore, Build, Tests
.\build.ps1 -Run     # App starten
.\build.ps1 -Publish # Einzelne EXE nach artifacts\win-x64
```

```bash
./build.sh           # Linux/macOS: Restore, Build, Tests
./build.sh run       # App im Entwicklermodus mit Mock-Daten starten
```

## Bearbeiten (Schreibmodus)

- Die App startet immer im **Nur-Lesen-Modus**. Live wird FM dabei ohne Schreibrechte geöffnet.
- Der Schalter **„Schreiben aktivieren“** schaltet den Schreibmodus ein. Bei einer Live-Verbindung wird FM dafür mit Schreibrechten neu geöffnet.
- Änderungen werden zuerst nur **gesammelt** (Editor zeigt sie schon an, das Spiel noch nicht). **„Speichern“** schreibt alle auf einmal
  ins Spiel, **„Verwerfen“** nimmt alle ungespeicherten Änderungen zurück. „Rückgängig“ und „Alles zurücksetzen“ wirken ebenfalls erst nach „Speichern“ im Spiel.
- Bearbeitbar sind CA, PA, Fitness, Moral, Geburtsdatum, Reputation, Größe, Positionen, alle Attribute (1–20) und der Vertrag
  (Gehalt pro Woche, Vertragsende, „+1 Jahr“/„−1 Jahr“ im Reiter „Vertrag“ des Spielerfensters). Jeder Wert wird vor dem Schreiben gegen
  Datentyp und `min`/`max` der Offset-Datei geprüft und nach dem Schreiben zur Kontrolle zurückgelesen.
- Meldet die Datenprüfung beim Laden, dass die Offsets nicht passen, bleibt der Schreibmodus gesperrt.
- Vor jeder Änderung werden die Originalbytes gesichert: **„Rückgängig“** nimmt die letzte Änderung zurück, **„Alles zurücksetzen“** alle.
  Hat das Spiel einen Wert inzwischen selbst verändert (z. B. Fitness nach einem Spiel), weist die Statuszeile darauf hin.

## Vereine

Der Reiter **„Vereine“** im Hauptfenster listet alle Vereine mit Spielern unter Vertrag (sortierbar nach Name, Spielerzahl,
Ø-CA, bester CA, Gehaltssumme; mit Suche). Doppelklick oder Enter öffnet das Vereinsfenster mit Kader und Massenaktionen
(Inspire, Fit machen, Verträge ±1 Jahr – für alle oder die markierten Spieler).

Im Alltag startet die App leer und wartet auf „Mit FM27 verbinden“. Der **Entwicklermodus** (Strg+Umschalt+D oder Startparameter `--dev`) blendet „Mock-Daten laden“ ein; mit `--dev` lädt die App beim Start gleich die Mock-Welt (`testdata/mock_world.json`: 264 fiktive Spieler, 12 Vereine).
**„Mit FM27 verbinden“** (nur unter Windows) sucht den laufenden FM-Prozess (Steam, Epic, Game Pass) und liest ihn mit den
Offsets aus `offsets/offsets_fm27.json`; „Mock-Daten laden“ nutzt `offsets/offsets_mock.json`.

## Offsets messen (`fmprobe`)

`fmprobe` durchsucht FM27 oder eine Datei **nur lesend** und hilft, die echten Offsets zu finden:

```powershell
dotnet run --project src/FmEditor.Probe -- spieler Florian Wirtz   # Spieler-Struct über Vor- und Nachname finden
dotnet run --project src/FmEditor.Probe -- dump 0x1F2A3B4C000 0x200  # Speicher anzeigen und deuten
dotnet run --project src/FmEditor.Probe -- pruefen                   # Offset-Datei anwenden, Datenqualität bewerten
dotnet run --project src/FmEditor.Probe -- --datei save.dec text "Wirtz"  # in einem entpackten Spielstand suchen
```

Die App prüft beim Laden ebenfalls die Datenqualität und warnt, wenn die Offsets offensichtlich nicht passen.

## Projektstruktur

```
FmEditor.slnx
├─ src/
│  ├─ FmEditor.Core/              plattformunabhängiger Kern
│  │  ├─ Loading/                 PlayerLoader (Hintergrund, Seiten-Cache, fehlertolerant), Datenqualitäts-Prüfung
│  │  ├─ Probing/                 Speichersuche, Objekt-Finder, Dump-Deutung (für fmprobe)
│  │  ├─ Editing/                 MemoryEditSession (Schreiben, Validierung, Undo), Plausibilitätsregeln
│  │  ├─ Memory/                  IMemoryProvider, Lese-Helfer, Pointer-Ketten, AOB-Scanner
│  │  ├─ Offsets/                 Offset-Datei: Modell, Loader, Validierung
│  │  ├─ Structs/                 GameMemory (Roots, Listen), StructView (typisierte Felder), FieldCodec
│  │  ├─ Players/                 Player-Modell und PlayerParser
│  │  ├─ Processes/               Erkennung Steam / Epic / Game Pass
│  │  └─ Mock/                    MockMemoryProvider und MockWorldBuilder
│  ├─ FmEditor.Memory.Windows/    LiveWindowsMemoryProvider (Win32), Prozesssuche
│  ├─ FmEditor.Probe/             fmprobe: Mess-Werkzeug für Offsets (nur lesend)
│  └─ FmEditor.App/               Avalonia-Oberfläche (Dark Mode, MVVM)
├─ tests/FmEditor.Core.Tests/     xUnit-Tests (laufen auf jedem Betriebssystem)
├─ offsets/offsets_fm27.json      gemessenes FM27-Layout (ohne Neukompilieren änderbar)
├─ offsets/offsets_mock.json      Platzhalter-Layout der Mock-Welt
├─ testdata/mock_world.json       simulierte Spielwelt
└─ tools/generate_mock_world.py   erzeugt die Mock-Welt neu
```

Details zu Architektur, Offset-Format und Roadmap: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Hinweise

- Nur für Einzelspieler-Spielstände gedacht. Verwendung auf eigenes Risiko; vor dem Bearbeiten immer ein Backup des Spielstands anlegen.
- Nach jedem FM-Patch können sich Offsets ändern. Dann reicht es, die JSON-Datei anzupassen.
