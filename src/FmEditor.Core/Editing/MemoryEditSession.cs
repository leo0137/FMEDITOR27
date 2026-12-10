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
    private readonly List<EditJournalEntry> _journal = [];
    private string? _owner;
    private int _nextJournalId = 1;

    public GameMemory Game { get; } = game ?? throw new ArgumentNullException(nameof(game));

    /// <summary>Wird nach jeder Änderung, jedem Undo und jedem Moduswechsel ausgelöst.</summary>
    public event EventHandler? Changed;

    public bool IsReadOnly { get; private set; } = true;

    /// <summary>Änderungen in Reihenfolge; die letzte wird von <see cref="Undo"/> zuerst zurückgenommen.</summary>
    public IReadOnlyList<MemoryEdit> History => _history;

    public bool CanUndo => !IsReadOnly && _history.Count > 0;

    /// <summary>Änderungsverlauf (alle Änderungen dieser Sitzung inkl. zurückgenommener), älteste zuerst.</summary>
    public IReadOnlyList<EditJournalEntry> Journal => _journal;

    /// <summary>
    /// Benennt, wem die folgenden Änderungen gehören (Spieler- oder Vereinsname), bis das Ergebnis freigegeben wird.
    /// Für den Änderungsverlauf.
    /// </summary>
    public IDisposable Context(string owner)
    {
        var previous = _owner;
        _owner = owner;
        return new ContextScope(() => _owner = previous);
    }

    /// <summary>Alle vorgemerkten Einträge gelten jetzt als gespeichert ("Speichern").</summary>
    public void MarkSaved()
    {
        foreach (var entry in _journal.Where(e => e.Status == EditStatus.Pending))
        {
            entry.Status = EditStatus.Saved;
        }

        OnChanged();
    }

    /// <summary>
    /// Kann dieser Eintrag einzeln zurückgenommen werden? Nur der jeweils neueste aktive Eintrag eines Felds,
    /// damit eine spätere Änderung nicht überschrieben wird.
    /// </summary>
    public bool CanUndoEntry(EditJournalEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return !IsReadOnly && entry.IsActive && entry.Edit is not null
               && !_journal.Any(e => e.Id > entry.Id && e.IsActive && e.Address == entry.Address);
    }

    /// <summary>Nimmt genau diesen Eintrag zurück (schreibt die Originalbytes) und entfernt ihn aus der Undo-Liste.</summary>
    public UndoResult UndoEntry(EditJournalEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        EnsureWritable();
        if (!CanUndoEntry(entry))
        {
            throw new EditValidationException($"{entry.Label} ({entry.Owner}) kann nicht einzeln zurückgenommen werden – erst die neuere Änderung desselben Felds.");
        }

        var edit = entry.Edit!;
        var current = Game.Memory.ReadBytes(edit.Address, edit.NewBytes.Length);
        WriteVerified(edit.Address, edit.OriginalBytes, edit.FieldPath);
        _history.Remove(edit);
        entry.Status = EditStatus.Undone;
        entry.Edit = null;
        OnChanged();
        return new UndoResult(edit, GameChangedValue: !current.AsSpan().SequenceEqual(edit.NewBytes));
    }

    /// <summary>
    /// Vergisst alle noch nicht gespeicherten Änderungen (Status "vorgemerkt"), ohne Speicher anzufassen – nachdem
    /// die gesammelten Bytes verworfen wurden. Sie verschwinden aus der Undo-Liste und gelten im Verlauf als verworfen.
    /// </summary>
    public void DiscardPending()
    {
        foreach (var entry in _journal.Where(e => e.Status == EditStatus.Pending))
        {
            if (entry.Edit is { } edit)
            {
                _history.Remove(edit);
            }

            entry.Status = EditStatus.Discarded;
            entry.Edit = null;
        }

        OnChanged();
    }

    /// <summary>Entfernt zurückgenommene, verworfene und gespeicherte Einträge aus dem Verlauf (vorgemerkte bleiben).</summary>
    public void ClearJournal()
    {
        _journal.RemoveAll(e => e.Status != EditStatus.Pending);
        OnChanged();
    }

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
            foreach (var removed in _history.Skip(count))
            {
                MarkJournal(removed, EditStatus.Discarded);
            }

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
        MarkJournal(edit, EditStatus.Undone);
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
        // Schon gespeicherte Änderungen nicht mehr zusammenfassen: die neue ist ein eigener Verlaufseintrag.
        EditJournalEntry? merged = null;
        if (_history.Count > 0 && _history[^1] is var last
            && last.Address == address && last.NewBytes.AsSpan().SequenceEqual(current)
            && _journal.LastOrDefault(e => ReferenceEquals(e.Edit, last)) is not { Status: EditStatus.Saved })
        {
            _history.RemoveAt(_history.Count - 1);
            merged = _journal.LastOrDefault(e => ReferenceEquals(e.Edit, last));
            if (last.OriginalBytes.AsSpan().SequenceEqual(newBytes))
            {
                MarkJournal(last, EditStatus.Undone);
                OnChanged();
                return null; // wieder beim Original angekommen
            }

            current = last.OriginalBytes;
        }

        var edit = new MemoryEdit(address, fieldPath, current, newBytes, DateTimeOffset.Now);
        _history.Add(edit);
        var entry = merged is { Status: EditStatus.Pending } pending
            ? pending
            : AddJournal(view, definition, address, current);
        entry.Edit = edit;
        entry.NewBytes = newBytes;
        entry.NewText = EditJournalEntry.Describe(definition, newBytes);
        entry.Time = edit.Timestamp;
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

    private EditJournalEntry AddJournal(StructView view, FieldDefinition definition, ulong address, byte[] original)
    {
        var entry = new EditJournalEntry(_nextJournalId++, _owner ?? view.Layout.Name, definition.Name, definition.Label ?? definition.Name,
            address, original, EditJournalEntry.Describe(definition, original), DateTimeOffset.Now);
        _journal.Add(entry);
        return entry;
    }

    private void MarkJournal(MemoryEdit edit, EditStatus status)
    {
        if (_journal.LastOrDefault(e => ReferenceEquals(e.Edit, edit)) is { } entry)
        {
            entry.Status = status;
            entry.Edit = null;
        }
    }

    private sealed class ContextScope(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;

        public void Dispose()
        {
            _dispose?.Invoke();
            _dispose = null;
        }
    }
}

/// <summary>Schreiben ist nicht erlaubt (Nur-Lesen-Modus oder Prozess ohne Schreibrechte geöffnet).</summary>
public sealed class WriteProtectedException(string message) : InvalidOperationException(message);

/// <summary>Der Wert ist für das Feld nicht zulässig; es wurde nichts geschrieben.</summary>
public sealed class EditValidationException(string message) : Exception(message);
