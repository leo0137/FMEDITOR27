# FMEDITOR27

Echtzeit-Editor für **Football Manager 27**: liest Spieler, Vereine und Nationen direkt aus dem Arbeitsspeicher
des laufenden Spiels, macht sie durchsuchbar und soll sie (ab Phase 2) sicher bearbeiten können.
Inspiriert von Echtzeit-Editoren wie FMRTE – ein unabhängiges Projekt ohne Verbindung zu Sports Interactive oder FMRTE.

> **Status: Phase 2.** Lesen und Bearbeiten funktionieren gegen eine simulierte Spielwelt (Mock).
> Die Offsets in `offsets/offsets_fm27.json` sind **Platzhalter** und noch nicht gegen ein echtes FM27 gemessen.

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
./build.sh run       # App mit Mock-Daten starten
```

## Bearbeiten (Schreibmodus)

- Die App startet immer im **Nur-Lesen-Modus**. Live wird FM dabei ohne Schreibrechte geöffnet.
- Der Schalter **„Schreiben aktivieren“** schaltet den Schreibmodus ein. Bei einer Live-Verbindung wird FM dafür mit Schreibrechten neu geöffnet.
- Bearbeitbar sind CA, PA, Fitness, Moral, Geburtsdatum und alle Attribute (1–20). Jeder Wert wird vor dem Schreiben gegen
  Datentyp und `min`/`max` der Offset-Datei geprüft und nach dem Schreiben zur Kontrolle zurückgelesen.
- Vor jeder Änderung werden die Originalbytes gesichert: **„Rückgängig“** nimmt die letzte Änderung zurück, **„Alles zurücksetzen“** alle.
  Hat das Spiel einen Wert inzwischen selbst verändert (z. B. Fitness nach einem Spiel), weist die Statuszeile darauf hin.

Beim Start lädt die App automatisch die Mock-Welt (`testdata/mock_world.json`: 264 fiktive Spieler, 12 Vereine).
**„Mit FM27 verbinden“** (nur unter Windows) sucht den laufenden FM-Prozess (Steam, Epic, Game Pass) und liest ihn mit den
Offsets aus `offsets/offsets_fm27.json`.

## Projektstruktur

```
FmEditor.slnx
├─ src/
│  ├─ FmEditor.Core/              plattformunabhängiger Kern
│  │  ├─ Editing/                 MemoryEditSession (Schreiben, Validierung, Undo), Plausibilitätsregeln
│  │  ├─ Memory/                  IMemoryProvider, Lese-Helfer, Pointer-Ketten, AOB-Scanner
│  │  ├─ Offsets/                 Offset-Datei: Modell, Loader, Validierung
│  │  ├─ Structs/                 GameMemory (Roots, Listen), StructView (typisierte Felder), FieldCodec
│  │  ├─ Players/                 Player-Modell und PlayerParser
│  │  ├─ Processes/               Erkennung Steam / Epic / Game Pass
│  │  └─ Mock/                    MockMemoryProvider und MockWorldBuilder
│  ├─ FmEditor.Memory.Windows/    LiveWindowsMemoryProvider (Win32), Prozesssuche
│  └─ FmEditor.App/               Avalonia-Oberfläche (Dark Mode, MVVM)
├─ tests/FmEditor.Core.Tests/     xUnit-Tests (laufen auf jedem Betriebssystem)
├─ offsets/offsets_fm27.json      Speicher-Layout je Spielversion (ohne Neukompilieren änderbar)
├─ testdata/mock_world.json       simulierte Spielwelt
└─ tools/generate_mock_world.py   erzeugt die Mock-Welt neu
```

Details zu Architektur, Offset-Format und Roadmap: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Hinweise

- Nur für Einzelspieler-Spielstände gedacht. Verwendung auf eigenes Risiko; vor dem Bearbeiten immer ein Backup des Spielstands anlegen.
- Nach jedem FM-Patch können sich Offsets ändern. Dann reicht es, die JSON-Datei anzupassen.
