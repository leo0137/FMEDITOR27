using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FmEditor.Core.Editing;
using FmEditor.Core.Memory;

namespace FmEditor.App.ViewModels;

/// <summary>Eine Zeile im Änderungsverlauf.</summary>
public sealed partial class HistoryEntryViewModel(EditJournalEntry entry, bool canUndo, Action<EditJournalEntry> undo) : ObservableObject
{
    public EditJournalEntry Entry { get; } = entry;
    public string Time => Entry.Time.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
    public string Label => Entry.Label;
    public string OldText => Entry.OldText;
    public string NewText => Entry.NewText;
    public bool CanUndo { get; } = canUndo;
    public bool IsInactive => !Entry.IsActive;

    public string StatusText => Entry.Status switch
    {
        EditStatus.Pending => "vorgemerkt",
        EditStatus.Saved => "gespeichert",
        EditStatus.Undone => "zurückgenommen",
        _ => "verworfen",
    };

    [RelayCommand]
    private void Undo() => undo(Entry);
}

/// <summary>Alle Änderungen an einem Spieler oder Verein.</summary>
public sealed partial class HistoryGroupViewModel(string owner, IReadOnlyList<HistoryEntryViewModel> entries, Action<HistoryGroupViewModel> undoAll)
    : ObservableObject
{
    public string Owner { get; } = owner;
    public IReadOnlyList<HistoryEntryViewModel> Entries { get; } = entries;
    public string Summary => $"{Entries[0].Time} · {Entries.Count} Änderung(en)";
    public bool CanUndoAll => Entries.Any(e => e.CanUndo);

    [RelayCommand]
    private void UndoAll() => undoAll(this);
}

/// <summary>Fenster "Änderungsverlauf": Änderungen nach Spieler/Verein, alt → neu, Rückgängig je Eintrag oder Gruppe.</summary>
public sealed partial class HistoryViewModel : ObservableObject
{
    private readonly Action<IReadOnlyList<UndoResult>> _afterUndo;
    private MemoryEditSession? _session;

    /// <param name="afterUndo">Nach einem Rückgängig: betroffene Spieler und Fenster neu lesen.</param>
    public HistoryViewModel(Action<IReadOnlyList<UndoResult>> afterUndo) => _afterUndo = afterUndo;

    [ObservableProperty]
    public partial IReadOnlyList<HistoryGroupViewModel> Groups { get; set; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial string Status { get; set; } = "";

    public void SetSession(MemoryEditSession? session)
    {
        if (_session is not null)
        {
            _session.Changed -= OnSessionChanged;
        }

        _session = session;
        if (_session is not null)
        {
            _session.Changed += OnSessionChanged;
        }

        Rebuild();
    }

    partial void OnSearchTextChanged(string value) => Rebuild();

    [RelayCommand]
    private void ClearHistory()
    {
        _session?.ClearJournal();
        Status = "Verlauf geleert (vorgemerkte Änderungen bleiben).";
    }

    private void OnSessionChanged(object? sender, EventArgs e) => Rebuild();

    private void Rebuild()
    {
        if (_session is null)
        {
            Groups = [];
            return;
        }

        var session = _session;
        var search = SearchText.Trim();
        Groups = [.. session.Journal
            .Where(e => search.Length == 0
                        || e.Owner.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                        || e.Label.Contains(search, StringComparison.CurrentCultureIgnoreCase))
            .GroupBy(e => e.Owner)
            .Select(g => new HistoryGroupViewModel(g.Key,
                [.. g.OrderByDescending(e => e.Id).Select(e => new HistoryEntryViewModel(e, session.CanUndoEntry(e), UndoEntry))],
                UndoGroup))
            .OrderByDescending(g => g.Entries[0].Entry.Id)];
    }

    private void UndoEntry(EditJournalEntry entry) => Run(session => [session.UndoEntry(entry)], $"{entry.Owner}: {entry.Label} zurückgenommen.");

    private void UndoGroup(HistoryGroupViewModel group) => Run(session =>
    {
        var results = new List<UndoResult>();
        // Neueste zuerst; danach werden ältere Einträge desselben Felds frei.
        while (group.Entries.Select(e => e.Entry).Where(session.CanUndoEntry).OrderByDescending(e => e.Id).FirstOrDefault() is { } next)
        {
            results.Add(session.UndoEntry(next));
        }

        return results;
    }, $"{group.Owner}: alle Änderungen zurückgenommen.");

    private void Run(Func<MemoryEditSession, IReadOnlyList<UndoResult>> undo, string done)
    {
        if (_session is null)
        {
            return;
        }

        try
        {
            var results = undo(_session);
            _afterUndo(results);
            Status = done + " „Speichern“ schreibt das ins Spiel.";
        }
        catch (Exception ex) when (ex is EditValidationException or WriteProtectedException or MemoryAccessException)
        {
            Status = "Nicht möglich: " + ex.Message;
        }
    }
}
