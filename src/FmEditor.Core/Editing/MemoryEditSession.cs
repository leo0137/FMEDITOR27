using FmEditor.Core.Memory;
using FmEditor.Core.Offsets;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Editing;

/// <summary>Eine durchgeführte Änderung: Adresse, Originalbytes (für Undo) und neue Bytes.</summary>
public sealed record MemoryEdit(ulong Address, string FieldPath, byte[] OriginalBytes, byte[] NewBytes, DateTimeOffset Timestamp);

/// <param name="GameChangedValue">True, wenn das Spiel den Wert seit der Änderung selbst verändert hatte.</param>
public sealed record UndoResult(MemoryEdit Edit, bool GameChangedValue);

/// <summary>
/// Einziger Weg, um in den Spielspeicher zu schreiben. Startet im Nur-Lesen-Modus, prüft jeden Wert gegen
/// Datentyp und <c>min</c>/<c>max</c> der Offset-Datei, sichert vor jedem Schreiben die Originalbytes
/// und prüft danach per Rücklesen, ob der Wert angekommen ist.
/// </summary>
public sealed class MemoryEditSession(GameMemory game)
{
    public const int DisplayMin = 1;
    public const int DisplayMax = 20;

    private readonly List<MemoryEdit> _history = [];

    public GameMemory Game { get; } = game ?? throw new ArgumentNullException(nameof(game));

    /// <summary>Wird nach jeder Änderung, jedem Undo und jedem Moduswechsel ausgelöst.</summary>
    public event EventHandler? Changed;

    public bool IsReadOnly { get; private set; } = true;

    /// <summary>Änderungen in Reihenfolge; die letzte wird von <see cref="Undo"/> zuerst zurückgenommen.</summary>
    public IReadOnlyList<MemoryEdit> History => _history;

    public bool CanUndo => !IsReadOnly && _history.Count > 0;

    public void EnableWrites()
    {
        if (!Game.Memory.CanWrite)
        {
            throw new WriteProtectedException(
                $"'{Game.Memory.DisplayName}' wurde ohne Schreibrechte geöffnet. Bitte mit Schreibzugriff neu verbinden.");
        }

        IsReadOnly = false;
        OnChanged();
    }

    public void DisableWrites()
    {
        IsReadOnly = true;
        OnChanged();
    }

    public MemoryEdit? SetInteger(StructView view, string field, long value)
    {
        ArgumentNullException.ThrowIfNull(view);
        var definition = NumericField(view, field);
        ValidateRange(view, definition, value);
        return Write(view, definition, FieldCodec.EncodeInteger(definition.Type, value));
    }

    /// <summary>Setzt ein Attribut auf der 1–20-Skala; mit <c>displayDivisor</c> wird Rohwert = Anzeige × Divisor.</summary>
    public MemoryEdit? SetDisplayValue(StructView view, string field, int displayValue)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (displayValue is < DisplayMin or > DisplayMax)
        {
            throw new EditValidationException(
                $"{view.Layout.Name}.{field}: Anzeigewert {displayValue} liegt außerhalb von {DisplayMin}–{DisplayMax}.");
        }

        var divisor = NumericField(view, field).DisplayDivisor ?? 1;
        return SetInteger(view, field, (long)displayValue * divisor);
    }

    public MemoryEdit? SetDate(StructView view, string field, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(view);
        var definition = view.Field(field);
        if (definition.Type != FieldType.Date)
        {
            throw new EditValidationException($"{view.Layout.Name}.{field} ist kein Datumsfeld ({definition.Type}).");
        }

        return Write(view, definition, FieldCodec.EncodeDate(date, definition.DayBase));
    }

    /// <summary>
    /// Vergisst alle Änderungen nach den ersten <paramref name="count"/> Einträgen, ohne Speicher anzufassen
    /// (z. B. nachdem gesammelte, noch nicht gespeicherte Änderungen verworfen wurden).
    /// </summary>
    public void TruncateHistory(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count < _history.Count)
        {
            _history.RemoveRange(count, _history.Count - count);
            OnChanged();
        }
    }

    /// <summary>Nimmt die letzte Änderung zurück. Liefert null, wenn es nichts zurückzunehmen gibt.</summary>
    public UndoResult? Undo()
    {
        EnsureWritable();
        if (_history.Count == 0)
        {
            return null;
        }

        var edit = _history[^1];
        var current = Game.Memory.ReadBytes(edit.Address, edit.NewBytes.Length);
        WriteVerified(edit.Address, edit.OriginalBytes, edit.FieldPath);
        _history.RemoveAt(_history.Count - 1);
        OnChanged();
        return new UndoResult(edit, GameChangedValue: !current.AsSpan().SequenceEqual(edit.NewBytes));
    }

    /// <summary>Nimmt alle Änderungen zurück (neueste zuerst).</summary>
    public IReadOnlyList<UndoResult> UndoAll()
    {
        EnsureWritable();
        var results = new List<UndoResult>(_history.Count);
        while (Undo() is { } result)
        {
            results.Add(result);
        }

        return results;
    }

    private MemoryEdit? Write(StructView view, FieldDefinition definition, byte[] newBytes)
    {
        EnsureWritable();
        var address = view.FieldAddress(definition);
        var fieldPath = $"{view.Layout.Name}.{definition.Name}";
        var current = Game.Memory.ReadBytes(address, newBytes.Length);
        if (current.AsSpan().SequenceEqual(newBytes))
        {
            return null;
        }

        WriteVerified(address, newBytes, fieldPath);

        // Mehrere Änderungen desselben Felds hintereinander zu einem Eintrag zusammenfassen –
        // aber nur, wenn das Spiel den Wert zwischendurch nicht selbst verändert hat.
        if (_history.Count > 0 && _history[^1] is var last
            && last.Address == address && last.NewBytes.AsSpan().SequenceEqual(current))
        {
            _history.RemoveAt(_history.Count - 1);
            if (last.OriginalBytes.AsSpan().SequenceEqual(newBytes))
            {
                OnChanged();
                return null; // wieder beim Original angekommen
            }

            current = last.OriginalBytes;
        }

        var edit = new MemoryEdit(address, fieldPath, current, newBytes, DateTimeOffset.Now);
        _history.Add(edit);
        OnChanged();
        return edit;
    }

    private void WriteVerified(ulong address, byte[] bytes, string fieldPath)
    {
        if (!Game.Memory.TryWrite(address, bytes))
        {
            throw new MemoryAccessException(address, bytes.Length, $"Schreiben von {fieldPath}");
        }

        if (!Game.Memory.ReadBytes(address, bytes.Length).AsSpan().SequenceEqual(bytes))
        {
            throw new MemoryAccessException(address, bytes.Length, $"Prüfen (Rücklesen) von {fieldPath}");
        }
    }

    private void EnsureWritable()
    {
        if (IsReadOnly)
        {
            throw new WriteProtectedException("Nur-Lesen-Modus ist aktiv. Schreiben zuerst ausdrücklich aktivieren.");
        }
    }

    private static FieldDefinition NumericField(StructView view, string field)
    {
        var definition = view.Field(field);
        return FieldCodec.IsInteger(definition.Type)
            ? definition
            : throw new EditValidationException($"{view.Layout.Name}.{field} ist kein Ganzzahlfeld ({definition.Type}).");
    }

    private static void ValidateRange(StructView view, FieldDefinition definition, long value)
    {
        var (typeMin, typeMax) = FieldCodec.RangeOf(definition.Type);
        var min = Math.Max(typeMin, definition.Min ?? typeMin);
        var max = Math.Min(typeMax, definition.Max ?? typeMax);
        if (value < min || value > max)
        {
            throw new EditValidationException($"{view.Layout.Name}.{definition.Name}: {value} liegt außerhalb des erlaubten Bereichs {min}–{max}.");
        }
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>Schreiben ist nicht erlaubt (Nur-Lesen-Modus oder Prozess ohne Schreibrechte geöffnet).</summary>
public sealed class WriteProtectedException(string message) : InvalidOperationException(message);

/// <summary>Der Wert ist für das Feld nicht zulässig; es wurde nichts geschrieben.</summary>
public sealed class EditValidationException(string message) : Exception(message);
