using System.Collections.ObjectModel;

namespace Wsa.Quiz.Core.Models.Laboratorio.Git;

/// <summary>
/// Istantanea immutabile di un commit nel repository git simulato.
/// </summary>
public sealed class CommitSim
{
    public CommitSim(
        string etichetta,
        string messaggio,
        IEnumerable<string> genitori,
        IDictionary<string, IReadOnlyList<string>> file,
        IEnumerable<string> modifiche,
        IEnumerable<string>? annullate = null)
    {
        Etichetta = etichetta;
        Messaggio = messaggio;
        Genitori = Array.AsReadOnly(genitori.ToArray());

        var copiaFile = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (nome, righe) in file)
            copiaFile[nome] = Array.AsReadOnly(righe.ToArray());
        File = new ReadOnlyDictionary<string, IReadOnlyList<string>>(copiaFile);

        Modifiche = new HashSet<string>(modifiche, StringComparer.Ordinal);
        Annullate = annullate == null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(annullate, StringComparer.Ordinal);
    }

    /// <summary>Etichetta leggibile del commit (es. C1, C2, C3′).</summary>
    public string Etichetta { get; }

    /// <summary>Messaggio breve del commit.</summary>
    public string Messaggio { get; }

    /// <summary>Etichette ordinate dei commit genitori.</summary>
    public IReadOnlyList<string> Genitori { get; }

    /// <summary>Istantanea dei file tracciati al momento del commit (nome → righe).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> File { get; }

    /// <summary>Identificatori delle modifiche introdotte o ereditate da questo commit.</summary>
    public IReadOnlySet<string> Modifiche { get; }

    /// <summary>Identificatori delle modifiche annullate da questo commit (usato da revert).</summary>
    public IReadOnlySet<string> Annullate { get; }
}
