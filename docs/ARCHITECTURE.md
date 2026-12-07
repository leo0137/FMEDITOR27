# Architektur

## Ziele

1. **Lesen ist sicher, Schreiben ist bewusst.** Standard ist Nur-Lesen, auch auf Betriebssystem-Ebene:
   Der Prozess wird ohne `PROCESS_VM_WRITE` geöffnet, solange Schreiben nicht ausdrücklich aktiviert ist.
2. **Offsets sind Daten, kein Code.** Alles, was sich mit einem FM-Patch ändert, steht in `offsets/offsets_*.json`.
3. **Alles außer dem Win32-Zugriff ist ohne Windows und ohne FM testbar.** Dafür gibt es den `MockMemoryProvider`.

## Schichten

```
FmEditor.App (Avalonia, MVVM)
        │
        ▼
PlayerParser ── Player            ← Domänenmodelle (Phase 2: Club, Staff, …)
        │
        ▼
GameMemory ── StructView          ← Roots auflösen, Listen lesen, Felder per Name aus dem Layout lesen
        │            │
        ▼            ▼
OffsetConfig    MemoryReader / PointerChain / PatternScanner
                     │
                     ▼
              IMemoryProvider
              ├─ LiveWindowsMemoryProvider   (ReadProcessMemory, WriteProcessMemory, VirtualQueryEx)
              └─ MockMemoryProvider          (Byte-Arrays; befüllt vom MockWorldBuilder)
```

## Offset-Datei (`schemaVersion: 1`)

Zahlen dürfen als JSON-Zahl oder als String (`"0x1A"`, `"-0x8"`) angegeben werden.

| Abschnitt | Bedeutung |
|---|---|
| `process` | Prozessnamen (ohne `.exe`) und Hauptmodul. |
| `strings` | Standard-Kodierung für String-Felder: `il2cppString` (Pointer auf System.String, Länge @0x10, UTF-16 @0x14), `utf8Pointer`, `utf16Pointer`, `utf8Inline` (dann `maxLength` Pflicht). |
| `roots` | Einstiegspunkte: entweder `module` + `baseOffset` oder `pattern` (AOB-Signatur, `resolve: match \| ripRelative`), danach optional `offsets` als Pointer-Kette mit Cheat-Engine-Semantik: `addr = *(addr) + offset` je Ebene. |
| `collections` | Listen von Objekten: Root → Listenobjekt; `itemsPointerOffset` (Pointer aufs Array, `null` = Elemente direkt in der Liste), `countOffset` (int32), `firstElementOffset`, `elements: pointer \| inline`, `maxCount` als Schutz gegen Müll-Zähler. Standardwerte passen zu IL2CPP `List<T>`. |
| `structs` | Layouts: `size` und `fields`. Feldtypen: `int8 … uint64`, `float`, `double`, `bool`, `pointer` (optional mit `struct` als Ziel), `string`, `date` (uint16 Tag im Jahr, 0-basiert + uint16 Jahr). Metadaten: `min`, `max` (Validierung beim Schreiben), `displayDivisor` (z. B. 5: Rohwert 1–100 → Anzeige 1–20), `group` (macht das Feld zum Spieler-Attribut), `label`. |

Der Loader sammelt **alle** Fehler (unbekannte Typen, Felder außerhalb der Struct-Größe, fehlende Referenzen,
unbekannte Roots usw.) und meldet sie gemeinsam per `OffsetConfigException`.

## Mock-Welt

`testdata/mock_world.json` enthält lesbare Objekte (`objects.Nation`, `objects.Club`, `objects.Player`) mit Rohwerten.
Der `MockWorldBuilder` legt sie **nach dem Layout der Offset-Datei** in simulierten Speicher: Objekte, IL2CPP-Strings,
Listen und eine echte Pointer-Kette ab `fm.exe + baseOffset`. Der Lesepfad im Mock ist damit derselbe wie im Live-Betrieb.
Neu erzeugen: `python3 tools/generate_mock_world.py`.

## Offsets für ein echtes FM27 ermitteln (Arbeitsablauf)

FM26 ist auf die Unity-Engine umgestiegen; FM27 nutzt sie sehr wahrscheinlich ebenfalls. Vorgehen:

1. In Cheat Engine (oder ReClass.NET) nach einem eindeutigen Wert suchen (z. B. Kontostand des eigenen Vereins), im Spiel ändern, eingrenzen.
2. Struct um die Fundstelle herum analysieren (Strings, Pointer auf Nation/Verein, CA/PA) und in `structs` eintragen.
3. Eine stabile Pointer-Kette (Pointer-Scan) oder besser eine AOB-Signatur auf den Code finden, der die Liste lädt → `roots`.
4. `verified: true` und `gameVersion` setzen. Pro Patch eine eigene Datei, z. B. `offsets_fm27_27.1.0.json`.

## Roadmap

- **Phase 1 (dieser Stand):** Projekt-Setup, `IMemoryProvider` (Live + Mock), Offset-Loader mit Validierung, Pointer-Ketten, AOB-Scanner, Spieler-Parser, Spielerliste mit Suche.
- **Phase 2:** Schreib-Pipeline: `MemoryEditSession` mit Read-Only-Schalter, Validierung gegen `min`/`max` und Datentyp, Undo-Journal (Original-Bytes vor jedem Schreiben sichern, Rückgängig/Alles zurücksetzen). Spieler-Editor im UI.
- **Phase 3:** Vereine (Finanzen, Infrastruktur), Staff, Schiedsrichter; Such- und Filter-Engine (z. B. „U21, PA > 160, Vertrag < 1 Jahr“).
- **Phase 4:** Massenaktionen (Verletzungen heilen, Fitness 100 %, Moral maximieren), CA/PA-Warnungen, Auswahl der Offset-Datei nach erkannter Spielversion.
