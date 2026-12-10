using System.Text;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.Core.Services.Git;

/// <summary>
/// Rappresentazione normalizzata di un comando git o di un comando finto sui file.
/// </summary>
public sealed class ComandoGit
{
    public ComandoGit(
        string verbo,
        IReadOnlyList<string> opzioni,
        IReadOnlyList<string> argomenti,
        string forma,
        bool eComandoFinto = false)
    {
        Verbo = verbo;
        Opzioni = opzioni;
        Argomenti = argomenti;
        Forma = forma;
        EComandoFinto = eComandoFinto;
    }

    /// <summary>Verbo normalizzato in minuscolo (es. "commit", "status", "crea").</summary>
    public string Verbo { get; }

    /// <summary>Opzioni passate al comando con il loro prefisso (es. "-m", "--oneline").</summary>
    public IReadOnlyList<string> Opzioni { get; }

    /// <summary>Argomenti posizionali o valori di opzione (es. messaggio, file, branch).</summary>
    public IReadOnlyList<string> Argomenti { get; }

    /// <summary>Forma canonica usata da <c>comandiAmmessi</c> (es. "commit -m", "switch -c", "modifica").</summary>
    public string Forma { get; }

    /// <summary>True per i comandi finti sui file (<c>crea</c>, <c>modifica</c>, <c>elimina</c>).</summary>
    public bool EComandoFinto { get; }
}

/// <summary>
/// Analizza una riga di comando testuale in un <see cref="ComandoGit"/> senza lanciare eccezioni.
/// </summary>
public static class ParserComandiGit
{
    private static readonly HashSet<string> ComandiFinti = new(StringComparer.Ordinal)
    {
        "crea",
        "modifica",
        "elimina",
        "risolvi"
    };

    /// <summary>
    /// Analizza <paramref name="riga"/> restituendo <c>null</c> se la sintassi non è valida.
    /// </summary>
    public static ComandoGit? Analizza(string? riga) => Analizza(riga, out _);

    /// <summary>
    /// Analizza <paramref name="riga"/> restituendo <c>null</c> e un messaggio localizzato in <paramref name="errore"/> se non valida.
    /// </summary>
    public static ComandoGit? Analizza(string? riga, out string? errore)
    {
        errore = null;

        if (string.IsNullOrWhiteSpace(riga))
        {
            errore = Strings.Git_Msg_ComandoVuoto;
            return null;
        }

        if (!Tokenizza(riga, out var token, out errore))
            return null;

        if (token.Count == 0)
        {
            errore = Strings.Git_Msg_ComandoVuoto;
            return null;
        }

        string primo = token[0].ToLowerInvariant();
        if (ComandiFinti.Contains(primo))
        {
            SeparaOpzioniEArgomenti(token, indiceInizio: 1, primo, out var opzioniFinte, out var argomentiFinti);
            return new ComandoGit(
                verbo: primo,
                opzioni: opzioniFinte,
                argomenti: argomentiFinti,
                forma: primo,
                eComandoFinto: true);
        }

        if (!string.Equals(primo, "git", StringComparison.Ordinal))
        {
            errore = string.Format(Strings.Git_Msg_PrefissoGitMancante, primo);
            return null;
        }

        if (token.Count < 2 || token[1].StartsWith('-'))
        {
            errore = Strings.Git_Msg_ComandoIncompleto;
            return null;
        }

        string verbo = token[1].ToLowerInvariant();
        if (ComandiFinti.Contains(verbo))
        {
            errore = string.Format(Strings.Git_Msg_ComandoFintoConGit, verbo);
            return null;
        }

        SeparaOpzioniEArgomenti(token, indiceInizio: 2, verbo, out var opzioni, out var argomenti);
        string forma = CalcolaForma(verbo, opzioni);

        return new ComandoGit(
            verbo: verbo,
            opzioni: opzioni,
            argomenti: argomenti,
            forma: forma,
            eComandoFinto: false);
    }

    private static bool Tokenizza(string riga, out List<string> token, out string? errore)
    {
        token = new List<string>();
        errore = null;

        var corrente = new StringBuilder();
        bool inToken = false;
        char? apiceAperto = null;

        for (int i = 0; i < riga.Length; i++)
        {
            char c = riga[i];

            if (apiceAperto.HasValue)
            {
                if (c == '\\' && i + 1 < riga.Length && (riga[i + 1] == apiceAperto.Value || riga[i + 1] == '\\'))
                {
                    corrente.Append(riga[++i]);
                    continue;
                }

                if (c == apiceAperto.Value)
                {
                    apiceAperto = null;
                    continue;
                }

                corrente.Append(c);
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                if (inToken)
                {
                    token.Add(corrente.ToString());
                    corrente.Clear();
                    inToken = false;
                }
                continue;
            }

            if (c == '"' || c == '\'')
            {
                apiceAperto = c;
                inToken = true;
                continue;
            }

            inToken = true;
            corrente.Append(c);
        }

        if (apiceAperto.HasValue)
        {
            errore = Strings.Git_Msg_VirgoletteNonChiuse;
            return false;
        }

        if (inToken)
            token.Add(corrente.ToString());

        return true;
    }

    private static void SeparaOpzioniEArgomenti(
        List<string> token,
        int indiceInizio,
        string verbo,
        out IReadOnlyList<string> opzioni,
        out IReadOnlyList<string> argomenti)
    {
        var listaOpzioni = new List<string>();
        var listaArgomenti = new List<string>();
        bool soloArgomenti = false;
        bool prossimoEMessaggio = false;

        for (int i = indiceInizio; i < token.Count; i++)
        {
            string t = token[i];

            if (prossimoEMessaggio)
            {
                listaArgomenti.Add(t);
                prossimoEMessaggio = false;
                continue;
            }

            if (!soloArgomenti && string.Equals(t, "--", StringComparison.Ordinal))
            {
                soloArgomenti = true;
                continue;
            }

            if (!soloArgomenti && t.Length > 1 && t[0] == '-')
            {
                listaOpzioni.Add(t);
                if (string.Equals(verbo, "commit", StringComparison.Ordinal) &&
                    string.Equals(t, "-m", StringComparison.Ordinal))
                {
                    prossimoEMessaggio = true;
                }
            }
            else
            {
                listaArgomenti.Add(t);
            }
        }

        opzioni = Array.AsReadOnly(listaOpzioni.ToArray());
        argomenti = Array.AsReadOnly(listaArgomenti.ToArray());
    }

    private static string CalcolaForma(string verbo, IReadOnlyList<string> opzioni)
    {
        return verbo switch
        {
            "commit" => HaOpzione(opzioni, "--amend")
                ? "commit --amend"
                : HaOpzione(opzioni, "-m") ? "commit -m" : "commit",
            "switch" => HaOpzione(opzioni, "-c")
                ? "switch -c"
                : HaOpzione(opzioni, "--detach") ? "switch --detach" : "switch",
            "checkout" => HaOpzione(opzioni, "-b") ? "checkout -b" : "checkout",
            "branch" => HaOpzione(opzioni, "-d")
                ? "branch -d"
                : HaOpzione(opzioni, "-D") ? "branch -D" : "branch",
            "merge" => HaOpzione(opzioni, "--abort") ? "merge --abort" : "merge",
            "restore" => HaOpzione(opzioni, "--staged") ? "restore --staged" : "restore",
            "reset" => HaOpzione(opzioni, "--soft")
                ? "reset --soft"
                : HaOpzione(opzioni, "--hard")
                    ? "reset --hard"
                    : HaOpzione(opzioni, "--mixed") ? "reset --mixed" : "reset",
            "rebase" => HaOpzione(opzioni, "--continue")
                ? "rebase --continue"
                : HaOpzione(opzioni, "--skip")
                    ? "rebase --skip"
                    : HaOpzione(opzioni, "--abort") ? "rebase --abort" : "rebase",
            "cherry-pick" => HaOpzione(opzioni, "--continue")
                ? "cherry-pick --continue"
                : HaOpzione(opzioni, "--abort") ? "cherry-pick --abort" : "cherry-pick",
            _ => verbo
        };
    }

    private static bool HaOpzione(IReadOnlyList<string> opzioni, string cercata)
    {
        for (int i = 0; i < opzioni.Count; i++)
        {
            if (string.Equals(opzioni[i], cercata, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
