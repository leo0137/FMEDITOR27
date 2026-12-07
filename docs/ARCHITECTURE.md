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
              ├─ MockMemoryProvider          (Byte-Arrays; befüllt vom MockWorldBuilder)
              ├─ FileMemoryProvider          (Datei schreibgeschützt eingeblendet, z. B. entpackter Spielstand)
              └─ PageCachedMemoryProvider    (4-KB-Seiten-Cache über einer Quelle, für Massen-Lesen)
```

### Laden (`Loading/`)

- `PlayerLoader` liest alle Spieler über einen `PageCachedMemoryProvider`: statt einzelner `ReadProcessMemory`-Aufrufe je Feld
  werden ganze Seiten gelesen. Ein unlesbarer Eintrag wird übersprungen und gezählt, statt das Laden abzubrechen.
- `DataQualityCheck` bewertet das Ergebnis: Namen lesbar, Werte innerhalb `min`/`max` der Offset-Datei, Alter 10–80, IDs eindeutig.
  Sind weniger als 60 % der Spieler stimmig, meldet die App „Offsets passen vermutlich nicht zur Spielversion“.
- Die App lädt und liest im Hintergrund (Fortschrittsbalken, Bedienung währenddessen gesperrt); die Suche filtert 200 ms nach dem letzten Tastendruck.

### Mess-Werkzeug `fmprobe` (`Probing/`, `src/FmEditor.Probe`)

Kommandozeilenprogramm, das FM27 oder eine Datei **nur lesend** durchsucht (öffnet den Prozess ohne Schreibrechte):
`text`, `zeiger`, `dump`, `spieler <Vorname> <Nachname>` (findet Objekte, die auf beide Namen zeigen = Spieler-Struct mit Feldabstand)
und `pruefen` (wendet die Offset-Datei an und gibt die Datenqualität aus).

## Schreib-Pipeline (`MemoryEditSession`)

Jeder Schreibzugriff läuft über die Session; es gibt keinen anderen Weg in den Speicher.

1. **Nur-Lesen ist der Standard.** `EnableWrites()` schlägt fehl, wenn der Provider keine Schreibrechte hat.
2. **Validierung:** Der Feldtyp muss passen, und der Wert muss im Bereich des Datentyps **und** in `min`/`max` der Offset-Datei liegen.
   Attribute werden auf der Skala 1–20 gesetzt (Rohwert = Anzeige × `displayDivisor`).
3. **Sichern:** Die aktuellen Bytes werden gelesen. Ist der Wert unverändert, wird nichts geschrieben.
4. **Schreiben und Rücklesen:** Weicht der zurückgelesene Wert ab, gibt es einen Fehler.
5. **Journal:** Ein Eintrag enthält Adresse, Feld, Original- und neue Bytes. Folgen mehrere Änderungen desselben Felds direkt aufeinander,
   werden sie zusammengefasst, solange das Spiel den Wert dazwischen nicht selbst verändert hat. Landet der Wert wieder beim Original,
   verschwindet der Eintrag.
6. **Undo** schreibt die Originalbytes zurück und meldet, falls das Spiel den Wert inzwischen verändert hatte (`GameChangedValue`).

`PlayerEditRules` liefert fachliche Warnungen ohne zu blockieren (z. B. CA > PA).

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

### Erweiterungen für das echte FM27-Layout

FM27 hält seine Spieldaten nativ in `game_plugin.dll` (C++), nicht im Unity/IL2CPP-Teil. Dafür kennt die Offset-Datei:

- `strings.encoding: "utf8LengthPrefixed"`: Feld zeigt auf ein int32-Längenfeld, danach UTF-8.
- `indirection: 2` bei Strings: Feld zeigt auf einen Namensdatensatz, dessen Pointer auf den String zeigt (Vor-/Nachname).
- `dayBase: 1` bei Datumsfeldern: FM27 zählt den Tag im Jahr ab 1; Jahr 1900 gilt als leer.
- `endPointerOffset` bei Collections: Liste als Vektor (begin/end-Pointer) statt mit Zähler.
- `variants` bei Structs: Objektart am vtable-Pointer erkennen (`module` + `vtableOffset`). Objekte ohne passende Variante
  werden übersprungen (z. B. Personen ohne Spielerdaten). `bases` legt weitere Basisadressen fest, Felder mit `"base": "data"`
  zählen ab dort (Spielerdaten liegen bei FM27 vor dem Personen-Objekt: −0x140 bzw. −0x238 je nach Klasse).

## Mock-Welt

`testdata/mock_world.json` enthält lesbare Objekte (`objects.Nation`, `objects.Club`, `objects.Player`) mit Rohwerten.
Der `MockWorldBuilder` legt sie **nach dem Layout der Offset-Datei** in simulierten Speicher: Objekte, IL2CPP-Strings,
Listen und eine echte Pointer-Kette ab `fm.exe + baseOffset`. Der Lesepfad im Mock ist damit derselbe wie im Live-Betrieb.
Neu erzeugen: `python3 tools/generate_mock_world.py`.

## Offsets für ein echtes FM27 ermitteln (Arbeitsablauf)

FM26 ist auf die Unity-Engine umgestiegen; FM27 nutzt sie sehr wahrscheinlich ebenfalls. Vorgehen:

1. FM27 starten, Spielstand laden. `fmprobe spieler <Vorname> <Nachname>` für einen bekannten Spieler: liefert die Adressen der
   Namensfelder und einen gedeuteten Dump der Umgebung (Strings, Pointer auf Nation/Verein, Zahlen).
2. Mit `fmprobe dump` bei mehreren Spielern vergleichen und bekannte Werte suchen (Geburtsdatum, Attribute aus dem Spiel,
   CA/PA aus dem entpackten Spielstand). Felder in `structs` eintragen.
   Alternativ in Cheat Engine (oder ReClass.NET) nach einem eindeutigen Wert suchen, im Spiel ändern, eingrenzen.
3. Eine stabile Pointer-Kette (Pointer-Scan) oder besser eine AOB-Signatur auf den Code finden, der die Liste lädt → `roots`.
4. `fmprobe pruefen` muss „Daten plausibel“ melden. Erst dann `verified: true` und `gameVersion` setzen. Pro Patch eine eigene Datei, z. B. `offsets_fm27_27.1.0.json`.

## Roadmap

- **Phase 1 (erledigt):** Projekt-Setup, `IMemoryProvider` (Live + Mock), Offset-Loader mit Validierung, Pointer-Ketten, AOB-Scanner, Spieler-Parser, Spielerliste mit Suche.
- **Phase 2 (erledigt):** Schreib-Pipeline (`MemoryEditSession`) mit Nur-Lesen-Standard, Validierung, Rücklese-Prüfung und Undo-Journal. Spieler-Editor im UI (CA, PA, Fitness, Moral, Geburtsdatum, Attribute).
- **Phase 2.5 (dieser Stand):** Stabile Basis für echte Daten: Laden im Hintergrund mit Seiten-Cache, fehlertolerantes Laden,
  Datenqualitäts-Prüfung mit Warnung in der App, Mess-Werkzeug `fmprobe`. Danach: echte Offsets mit `fmprobe` messen.
- **Phase 3:** Vereine (Finanzen, Infrastruktur), Staff, Schiedsrichter; Such- und Filter-Engine (z. B. „U21, PA > 160, Vertrag < 1 Jahr“); Vertragsdaten; Namen bearbeiten (Strings brauchen eigene Speicherstrategie).
- **Phase 4:** Massenaktionen (Verletzungen heilen, Fitness 100 %, Moral maximieren), CA/PA-Warnungen, Auswahl der Offset-Datei nach erkannter Spielversion.
