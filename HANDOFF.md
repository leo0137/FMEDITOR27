# Übergabe: Stand FMEDITOR27 (2026-12-07)

Dieses Dokument fasst den Stand zusammen, damit die Arbeit lokal (z. B. mit Claude Code auf deinem PC) nahtlos weitergehen kann.

## Kurzfassung

- Echtzeit-Editor für Football Manager 2027: liest (und auf Wunsch schreibt) den Arbeitsspeicher des laufenden Spiels. Kein Savefile-Editor.
- C# / .NET 10, Avalonia 12, CommunityToolkit.Mvvm, xUnit v3. 165 Tests grün.
- `main` enthält PR 1 (stabile Basis) und PR 2 (echtes FM27-Layout).
- Dieser Branch `claude/project-thread-y73mo4` enthält zusätzlich (noch **nicht** gemergt):
  - Verein, Vertrag (Gehalt, Vertragsende), 15 Positionen, Spielpraxis, Frische, Kondition, Moral im Layout
  - Pointer-Feld `path` (mehrstufige Dereferenzierung) im Offset-Schema
  - Eigenes Spielerfenster per Doppelklick/Enter mit Reitern (Attribute, Positionen, Fitness & Moral, Weitere Werte, Allgemein)
  - `fmprobe pruefen <Name>` zeigt Verein, Vertrag, Fitness und Moral

## Bauen und starten (lokal)

Voraussetzung: .NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`) und git.

```powershell
git clone https://github.com/leo0137/fmeditor27
cd fmeditor27
git checkout claude/project-thread-y73mo4
dotnet build FmEditor.slnx -c Release
dotnet test --solution FmEditor.slnx -c Release
.\build.ps1 -Publish   # erzeugt artifacts\win-x64\FMEDITOR27.exe und fmprobe.exe
```

Die App heißt `FMEDITOR27.exe`. „Mit FM27 verbinden“ öffnet den Prozess nur lesend; Schreiben erst nach „Schreiben aktivieren“.

## Gemessenes Speicherlayout (FM27, Steam, game_plugin.dll Größe 0x1849A000)

Alles live gemessen, nur lesend, gegen FMRTE geprüft. Vollständig in `offsets/offsets_fm27.json`.

- Strings: Pointer auf u32-Länge, danach UTF-8.
- Personen-Vektor: `G = [game_plugin.dll+0x587B820]`, `V = [G+0x80]`, begin `V+0`, end `V+8`.
- Person `P`: `+0x0C` ID (= FMRTE Unique ID), `+0x40` voller Name, `+0x50`/`+0x58` Vor-/Nachname (2-fach indirekt),
  `+0x68` Nation (Name bei `+0x18`), `+0x70` 8×u8 Persönlichkeit, `+0x88` Geburtsdatum (u16 Tag 1-basiert + u16 Jahr).
- Spielerdaten `D`: vtable bei P = `game_plugin+0x4E89908` → `D = P-0x140`; vtable `+0x50EB028` → `D = P-0x238`.
  - `D+0x08` 15×u8 Positionen 1–20: GK, SW, DL, DC, DR, DM, ML, MC, MR, AML, AMC, AMR, ST, WBL, WBR (FMRTE zeigt SW nicht)
  - `D+0x17` 54×u8 Attribute 1–100, Anzeige = round(raw/5)
  - `D+0xE6` Größe; `D+0x110` i16 Spielpraxis; `D+0x112` i16 Frische (kann negativ sein); `D+0x114` i16 Kondition
  - `D+0x116/118/11A` Reputation; `D+0x11C` CA; `D+0x11E` PA; `D+0x124` u8 Moral 1–20
  - `D+0x122/0x123` u8: zweites CA/PA-Paar (Bedeutung ungeprüft)
- Vertrag `C = [P+0xA8]`: `C+0x20` i32 Gehalt/Woche, `C+0x48` Vertragsende (u16 Tag + u16 Jahr).
  Team `= [C+0x10]`, Verein `= [Team+0x30]`, Vereinsname `[Verein+0xC0]`. (`P+0x108` ist **nicht** der Verein.)

## Offene Punkte

1. **Regens fehlen** – Ursache gefunden, Fix im Branch, Live-Test in der App steht aus.
   Speicher-Befund (nur lesend, 2026-12-07): Regens sind normale Spieler der zwei bekannten Klassen (IDs ab 2.000.000.000,
   z. B. Abdallah Abbas, Bugra Reiser beim 1. FC Köln) und werden beim Verbinden geladen. Heap-Scan: 127.176
   Spielerdaten-Objekte, alle in den zwei bekannten Klassen; die 1.550 außerhalb des Personen-Vektors sind Altobjekte
   (ID `0xFFFFFFFF` oder Kopie eines Vektor-Spielers, kein Verein). `P+0x40` (voller Name) ist bei den meisten Spielern leer,
   die Anzeige nutzt dann Vor- und Nachname. Ursache war „Neu lesen“: Es las nur die beim Verbinden bekannten Adressen neu,
   später erzeugte Regens kamen nie in die Liste. Jetzt liest „Neu lesen“ den Vektor komplett neu und gleicht über
   Adresse + ID ab (`PlayerListMerge`): neue Spieler kommen dazu, weggefallene fliegen raus, offene Fenster bleiben.
2. **Logos und Spielerbilder** – im Branch, Live-Test in der App steht aus.
   Vereins-ID = `Club+0x0C` (wie Personen; 1. FC Köln 916, Bayern 915, St. Pauli 946, Frauenteams ab 2.000.000.000),
   live gegen das TCM27-Logo-Megapack geprüft. Grafikordner: `Dokumente\Sports Interactive\Football Manager 27\graphics`
   (nicht „2027“). `GraphicsIndex` liest alle `config.xml` (`.../person/<ID>/portrait`, `.../club/<ID>/logo`) und sucht
   die Datei wie das Spiel im Ordner der config.xml und dessen Unterordnern. Live: Index in 2,4 s, 59.382 von 125.415
   Spielern mit Bild, 7.555 von 8.884 Vereinen mit Logo. Regens haben kein Bild → Initialen als Platzhalter.
   Spielerfenster zeigt Bild links im Kopf und Logo neben dem Verein. `fmprobe grafik <Name>` zeigt die Zuordnung.
3. ~~**Moral David Nemeth**~~ – erledigt (2026-12-07): Speicher `D+0x124` = 15, FMRTE zeigt zur selben Zeit 15.
   Die alte Abweichung (14 gegen 4) kam vermutlich daher, dass zwischen den Messungen weitergespielt wurde: Moral,
   Kondition und Frische ändern sich mit jedem Spieltag. Vergleiche mit FMRTE daher immer bei angehaltenem Spiel.
4. **App live testen** mit v4 (Doppelklick-Fenster, Positionen, Fitness, Moral) und Rückmeldung einarbeiten.
5. Danach Branch als PR nach `main` (nur mit Leos OK), dann Phase 3 (Vereine, Staff, Filter).
   Feature-Ideen aus FMRTE: Contract, Injury, Positions, Clone Center, Career Plans, Work Permit, Presets (Heal, Inspire).

## Arbeitsregeln

- Am FM-Prozess nur lesen; Werte ändert Leo selbst (FMRTE) für Vorher-Nachher-Tests.
- Spielstände nur lesend oder mit Backup.
- Vorschläge zeigen, bevor etwas geändert wird. Push, PR und Merge nur nach Leos OK.
