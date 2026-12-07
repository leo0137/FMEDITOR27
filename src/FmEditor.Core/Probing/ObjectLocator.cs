using FmEditor.Core.Memory;

namespace FmEditor.Core.Probing;

/// <summary>
/// Ein Objekt, das auf zwei bekannte Texte zeigt (z. B. Vor- und Nachname eines Spielers).
/// <see cref="FirstField"/> und <see cref="SecondField"/> sind die Adressen der beiden Pointer-Felder.
/// </summary>
public sealed record ObjectCandidate(ulong FirstField, ulong SecondField, TextHit FirstText, TextHit SecondText)
{
    /// <summary>Abstand des zweiten Felds zum ersten (kann negativ sein).</summary>
    public long Distance => (long)(SecondField - FirstField);
}

/// <summary>
/// Findet Objekte über bekannte Inhalte: Wo liegt ein Text, wer zeigt darauf, und welche Pointer liegen nah beieinander?
/// So lassen sich Struct-Adressen und Feld-Offsets aus einem Spielernamen ableiten, ohne die Offsets vorher zu kennen.
/// </summary>
public static class ObjectLocator
{
    /// <summary>Höchstens so viele Text-Fundstellen je Name werden weiterverfolgt.</summary>
    public const int MaxTextHits = 200;

    /// <summary>Alle Felder, die auf eine Fundstelle des Texts (oder deren IL2CPP-String-Objekt) zeigen.</summary>
    public static IReadOnlyList<(ulong Field, TextHit Text)> FindReferences(IMemoryProvider memory, string text,
        CancellationToken cancellationToken = default) =>
        FindReferences(memory, [text], cancellationToken)[text];

    /// <summary>Wie oben für mehrere Texte – mit nur einem Durchlauf für die Pointer-Suche.</summary>
    public static IReadOnlyDictionary<string, List<(ulong Field, TextHit Text)>> FindReferences(IMemoryProvider memory,
        IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var byReferent = new Dictionary<ulong, List<(string Text, TextHit Hit)>>();
        foreach (var text in texts.Distinct(StringComparer.Ordinal))
        {
            foreach (var hit in MemorySearch.FindText(memory, text, cancellationToken: cancellationToken).Take(MaxTextHits))
            {
                foreach (var referent in hit.Referents)
                {
                    if (!byReferent.TryGetValue(referent, out var list))
                    {
                        byReferent[referent] = list = [];
                    }

                    list.Add((text, hit));
                }
            }
        }

        var result = texts.Distinct(StringComparer.Ordinal).ToDictionary(t => t, _ => new List<(ulong, TextHit)>(), StringComparer.Ordinal);
        foreach (var (field, target) in MemorySearch.FindPointersToAny(memory, byReferent.Keys.ToHashSet(), cancellationToken))
        {
            foreach (var (text, hit) in byReferent[target])
            {
                result[text].Add((field, hit));
            }
        }

        return result;
    }

    /// <summary>
    /// Paare von Pointer-Feldern, die auf <paramref name="first"/> und <paramref name="second"/> zeigen und
    /// höchstens <paramref name="window"/> Bytes auseinanderliegen – Kandidaten für dasselbe Objekt.
    /// </summary>
    public static IReadOnlyList<ObjectCandidate> FindObjectsReferencing(IMemoryProvider memory, string first, string second,
        int window = 0x200, CancellationToken cancellationToken = default)
    {
        var references = FindReferences(memory, [first, second], cancellationToken);
        var secondRefs = references[second].OrderBy(r => r.Field).ToList();
        var secondFields = secondRefs.Select(r => r.Field).ToList();
        var candidates = new List<ObjectCandidate>();
        foreach (var (a, textA) in references[first])
        {
            // Nur Felder im Fenster [a - window, a + window] betrachten (sortierte Liste, binäre Suche).
            var from = secondFields.BinarySearch(a >= (ulong)window ? a - (ulong)window : 0);
            for (var i = from < 0 ? ~from : from; i < secondRefs.Count && secondRefs[i].Field <= a + (ulong)window; i++)
            {
                var (b, textB) = secondRefs[i];
                if (a != b)
                {
                    candidates.Add(new ObjectCandidate(a, b, textA, textB));
                }
            }
        }

        return candidates.OrderBy(c => Math.Abs(c.Distance)).ThenBy(c => c.FirstField).ToList();
    }
}
