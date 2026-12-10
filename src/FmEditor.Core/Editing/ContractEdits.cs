using FmEditor.Core.Structs;

namespace FmEditor.Core.Editing;

/// <summary>
/// Änderungen am Vertrag eines Spielers (Gehalt, Vertragsende). Der Vertrag ist ein eigenes Objekt, auf das der
/// Spieler über das Feld <c>contract</c> zeigt; geschrieben wird wie überall über die <see cref="MemoryEditSession"/>.
/// </summary>
public static class ContractEdits
{
    public const string ContractField = "contract";
    public const string WageField = "wage";
    public const string EndDateField = "endDate";

    /// <summary>Der Vertrag des Spielers oder null (vereinslos bzw. Feld nicht im Layout).</summary>
    public static StructView? ContractOf(StructView player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.HasField(ContractField) ? player.ReadReference(ContractField) : null;
    }

    public static MemoryEdit? SetWage(MemoryEditSession session, StructView player, int wage)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.SetInteger(Require(player, WageField), WageField, wage);
    }

    public static MemoryEdit? SetEndDate(MemoryEditSession session, StructView player, DateOnly endDate)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.SetDate(Require(player, EndDateField), EndDateField, endDate);
    }

    /// <summary>Verschiebt das Vertragsende um <paramref name="years"/> Jahre (negativ = verkürzen).</summary>
    public static MemoryEdit? ExtendBy(MemoryEditSession session, StructView player, int years)
    {
        ArgumentNullException.ThrowIfNull(session);
        var contract = Require(player, EndDateField);
        var current = contract.ReadDate(EndDateField)
                      ?? throw new EditValidationException("Der Vertrag hat kein Vertragsende, das verschoben werden kann.");
        return session.SetDate(contract, EndDateField, current.AddYears(years));
    }

    private static StructView Require(StructView player, string field)
    {
        var contract = ContractOf(player)
                       ?? throw new EditValidationException("Der Spieler hat keinen Vertrag (vereinslos).");
        return contract.HasField(field)
            ? contract
            : throw new EditValidationException($"Vertragsfeld '{field}' ist in der Offset-Datei nicht definiert.");
    }
}
