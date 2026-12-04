using System.Globalization;
using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.Core.Services.Git;

/// <summary>
/// Valuta, verifica e formatta le condizioni sullo stato di <see cref="RepoSimulato"/> (spec §5.4).
/// </summary>
public static class ValutatoreCondizioni
{
    public const string ZonaLavoro = "lavoro";
    public const string ZonaStaging = "staging";
    public const string ZonaHead = "HEAD";

    /// <summary>
    /// Valuta <paramref name="c"/> sullo stato corrente di <paramref name="r"/>.
    /// Non lancia mai eccezioni: tipi sconosciuti o argomenti errati restituiscono <c>false</c>.
    /// </summary>
    public static bool Vera(RepoSimulato? r, CondizioneGit? c)
    {
        if (r == null || c == null || string.IsNullOrWhiteSpace(c.Tipo) || c.Argomenti == null)
            return false;

        var args = c.Argomenti;

        switch (c.Tipo)
        {
            case "SuBranch":
                return args.Count == 1 &&
                       !string.IsNullOrWhiteSpace(args[0]) &&
                       !r.HeadStaccato &&
                       string.Equals(r.HeadBranch, args[0], StringComparison.Ordinal);

            case "HeadStaccato":
                return args.Count == 0 && r.HeadStaccato;

            case "BranchEsiste":
                return args.Count == 1 &&
                       !string.IsNullOrWhiteSpace(args[0]) &&
                       r.Branch.ContainsKey(args[0]);

            case "BranchNonEsiste":
                return args.Count == 1 &&
                       !string.IsNullOrWhiteSpace(args[0]) &&
                       !r.Branch.ContainsKey(args[0]);

            case "BranchPuntaA":
                return args.Count == 2 &&
                       !string.IsNullOrWhiteSpace(args[0]) &&
                       !string.IsNullOrWhiteSpace(args[1]) &&
                       r.Branch.TryGetValue(args[0], out var commitPuntato) &&
                       string.Equals(commitPuntato, args[1], StringComparison.Ordinal);

            case "StessoCommit":
            {
                if (args.Count != 2 || string.IsNullOrWhiteSpace(args[0]) || string.IsNullOrWhiteSpace(args[1]))
                    return false;
                string? c1 = r.Risolvi(args[0]);
                string? c2 = r.Risolvi(args[1]);
                return c1 != null && string.Equals(c1, c2, StringComparison.Ordinal);
            }

            case "BranchContieneModifiche":
            {
                if (args.Count < 2 || !ArgomentiTuttiNonVuoti(args))
                    return false;
                if (!RiferimentoValido(r, args[0], out var inizio) || inizio == null)
                    return false;

                var (attive, _) = CalcolaStatoModifiche(r, inizio);
                for (int i = 1; i < args.Count; i++)
                {
                    if (!attive.Contains(args[i]))
                        return false;
                }
                return true;
            }

            case "BranchNonContieneModifiche":
            {
                if (args.Count < 2 || !ArgomentiTuttiNonVuoti(args))
                    return false;
                if (!RiferimentoValido(r, args[0], out var inizio))
                    return false;
                if (inizio == null)
                    return true;

                var (attive, _) = CalcolaStatoModifiche(r, inizio);
                for (int i = 1; i < args.Count; i++)
                {
                    if (attive.Contains(args[i]))
                        return false;
                }
                return true;
            }

            case "CommitInStoria":
            {
                if (args.Count != 2 || string.IsNullOrWhiteSpace(args[0]) || string.IsNullOrWhiteSpace(args[1]))
                    return false;
                if (!RiferimentoValido(r, args[0], out var inizio) || inizio == null)
                    return false;

                return r.Raggiungibili(inizio).Contains(args[1], StringComparer.Ordinal);
            }

            case "ModificaAnnullata":
            {
                if (args.Count != 2 || string.IsNullOrWhiteSpace(args[0]) || string.IsNullOrWhiteSpace(args[1]))
                    return false;
                if (!RiferimentoValido(r, args[0], out var inizio) || inizio == null)
                    return false;

                var (_, annullate) = CalcolaStatoModifiche(r, inizio);
                if (r.Commit.TryGetValue(args[1], out var targetCommit) && targetCommit.Modifiche.Count > 0)
                {
                    foreach (var m in targetCommit.Modifiche)
                    {
                        if (!annullate.Contains(m))
                            return false;
                    }
                    return true;
                }
                return annullate.Contains(args[1]);
            }

            case "StoriaLineare":
            {
                if (args.Count != 1 || string.IsNullOrWhiteSpace(args[0]))
                    return false;
                if (!RiferimentoValido(r, args[0], out var inizio))
                    return false;
                if (inizio == null)
                    return true;

                foreach (string id in r.Raggiungibili(inizio))
                {
                    if (r.Commit.TryGetValue(id, out var commit) && commit.Genitori.Count > 1)
                        return false;
                }
                return true;
            }

            case "NumeroCommit":
            {
                if (args.Count != 2 ||
                    string.IsNullOrWhiteSpace(args[0]) ||
                    !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int atteso))
                {
                    return false;
                }
                if (!RiferimentoValido(r, args[0], out var inizio))
                    return false;

                int conteggio = inizio == null ? 0 : r.Raggiungibili(inizio).Count;
                return conteggio == atteso;
            }

            case "Pulito":
                return args.Count == 0 && EPulito(r);

            case "InStaging":
            {
                if (args.Count != 1 || string.IsNullOrWhiteSpace(args[0]))
                    return false;
                var stato = r.StatoFile(NormalizzaNomeFile(args[0]));
                return stato is StatoFileGit.InStaging or StatoFileGit.ModificatoEInStaging;
            }

            case "ModificatoNonInStaging":
            {
                if (args.Count != 1 || string.IsNullOrWhiteSpace(args[0]))
                    return false;
                var stato = r.StatoFile(NormalizzaNomeFile(args[0]));
                return stato is StatoFileGit.Modificato or StatoFileGit.ModificatoEInStaging;
            }

            case "NonTracciato":
                return args.Count == 1 &&
                       !string.IsNullOrWhiteSpace(args[0]) &&
                       r.StatoFile(NormalizzaNomeFile(args[0])) == StatoFileGit.NonTracciato;

            case "FileNonEsiste":
                return args.Count == 1 &&
                       !string.IsNullOrWhiteSpace(args[0]) &&
                       !r.Lavoro.ContainsKey(NormalizzaNomeFile(args[0]));

            case "FileContiene":
            {
                if (args.Count != 3 ||
                    string.IsNullOrWhiteSpace(args[0]) ||
                    string.IsNullOrEmpty(args[1]) ||
                    string.IsNullOrWhiteSpace(args[2]))
                {
                    return false;
                }

                string file = NormalizzaNomeFile(args[0]);
                string testo = args[1];
                IReadOnlyDictionary<string, IReadOnlyList<string>>? albero = args[2] switch
                {
                    ZonaLavoro => r.Lavoro,
                    ZonaStaging => r.Indice,
                    ZonaHead => r.HeadCommit != null && r.Commit.TryGetValue(r.HeadCommit, out var head)
                        ? head.File
                        : null,
                    _ => null
                };

                if (albero == null || !albero.TryGetValue(file, out var righe))
                    return false;

                return string.Join('\n', righe).Contains(testo, StringComparison.Ordinal);
            }

            case "NessunaOperazioneInCorso":
                return args.Count == 0 &&
                       r.Operazione == OperazioneGit.Nessuna &&
                       r.FileInConflitto.Count == 0;

            default:
                return false;
        }
    }

    /// <summary>
    /// Restituisce il testo leggibile e localizzato della condizione <paramref name="c"/>.
    /// Se <see cref="CondizioneGit.Testo"/> è valorizzato, ha la precedenza.
    /// Non lancia mai eccezioni.
    /// </summary>
    public static string Testo(CondizioneGit? c)
    {
        if (c == null || string.IsNullOrWhiteSpace(c.Tipo))
            return string.Empty;

        if (!string.IsNullOrWhiteSpace(c.Testo))
            return c.Testo;

        var args = c.Argomenti ?? [];

        return c.Tipo switch
        {
            "SuBranch" when args.Count == 1 =>
                string.Format(Strings.Git_Cond_SuBranch, args[0]),
            "HeadStaccato" when args.Count == 0 =>
                Strings.Git_Cond_HeadStaccato,
            "BranchEsiste" when args.Count == 1 =>
                string.Format(Strings.Git_Cond_BranchEsiste, args[0]),
            "BranchNonEsiste" when args.Count == 1 =>
                string.Format(Strings.Git_Cond_BranchNonEsiste, args[0]),
            "BranchPuntaA" when args.Count == 2 =>
                string.Format(Strings.Git_Cond_BranchPuntaA, args[0], args[1]),
            "StessoCommit" when args.Count == 2 =>
                string.Format(Strings.Git_Cond_StessoCommit, args[0], args[1]),
            "BranchContieneModifiche" when args.Count >= 2 =>
                string.Format(Strings.Git_Cond_BranchContieneModifiche, args[0], string.Join(", ", args.Skip(1))),
            "BranchNonContieneModifiche" when args.Count >= 2 =>
                string.Format(Strings.Git_Cond_BranchNonContieneModifiche, args[0], string.Join(", ", args.Skip(1))),
            "CommitInStoria" when args.Count == 2 =>
                string.Format(Strings.Git_Cond_CommitInStoria, args[0], args[1]),
            "ModificaAnnullata" when args.Count == 2 =>
                string.Format(Strings.Git_Cond_ModificaAnnullata, args[0], args[1]),
            "StoriaLineare" when args.Count == 1 =>
                string.Format(Strings.Git_Cond_StoriaLineare, args[0]),
            "NumeroCommit" when args.Count == 2 =>
                string.Format(Strings.Git_Cond_NumeroCommit, args[0], args[1]),
            "Pulito" when args.Count == 0 =>
                Strings.Git_Cond_Pulito,
            "InStaging" when args.Count == 1 =>
                string.Format(Strings.Git_Cond_InStaging, args[0]),
            "ModificatoNonInStaging" when args.Count == 1 =>
                string.Format(Strings.Git_Cond_ModificatoNonInStaging, args[0]),
            "NonTracciato" when args.Count == 1 =>
                string.Format(Strings.Git_Cond_NonTracciato, args[0]),
            "FileNonEsiste" when args.Count == 1 =>
                string.Format(Strings.Git_Cond_FileNonEsiste, args[0]),
            "FileContiene" when args.Count == 3 =>
                string.Format(Strings.Git_Cond_FileContiene, args[0], args[1], TraduciZona(args[2])),
            "NessunaOperazioneInCorso" when args.Count == 0 =>
                Strings.Git_Cond_NessunaOperazioneInCorso,
            _ => args.Count > 0 ? $"{c.Tipo}({string.Join(", ", args)})" : c.Tipo
        };
    }

    /// <summary>
    /// Verifica validità del tipo e degli argomenti di <paramref name="c"/>.
    /// Restituisce <c>null</c> se valida, oppure un messaggio di errore localizzato.
    /// </summary>
    public static string? Verifica(CondizioneGit? c)
    {
        if (c == null)
            return Strings.Git_Val_CondizioneNulla;

        if (string.IsNullOrWhiteSpace(c.Tipo))
            return Strings.Git_Val_CondizioneTipoMancante;

        int conteggio = c.Argomenti?.Count ?? 0;

        switch (c.Tipo)
        {
            case "HeadStaccato":
            case "Pulito":
            case "NessunaOperazioneInCorso":
                if (conteggio != 0)
                    return string.Format(Strings.Git_Val_CondizioneArgomentiNumero, c.Tipo, 0, conteggio);
                return null;

            case "SuBranch":
            case "BranchEsiste":
            case "BranchNonEsiste":
            case "StoriaLineare":
            case "InStaging":
            case "ModificatoNonInStaging":
            case "NonTracciato":
            case "FileNonEsiste":
                if (conteggio != 1)
                    return string.Format(Strings.Git_Val_CondizioneArgomentiNumero, c.Tipo, 1, conteggio);
                if (!ArgomentiTuttiNonVuoti(c.Argomenti!))
                    return string.Format(Strings.Git_Val_CondizioneArgomentoVuoto, c.Tipo);
                return null;

            case "BranchPuntaA":
            case "StessoCommit":
            case "CommitInStoria":
            case "ModificaAnnullata":
                if (conteggio != 2)
                    return string.Format(Strings.Git_Val_CondizioneArgomentiNumero, c.Tipo, 2, conteggio);
                if (!ArgomentiTuttiNonVuoti(c.Argomenti!))
                    return string.Format(Strings.Git_Val_CondizioneArgomentoVuoto, c.Tipo);
                return null;

            case "NumeroCommit":
                if (conteggio != 2)
                    return string.Format(Strings.Git_Val_CondizioneArgomentiNumero, c.Tipo, 2, conteggio);
                if (!ArgomentiTuttiNonVuoti(c.Argomenti!))
                    return string.Format(Strings.Git_Val_CondizioneArgomentoVuoto, c.Tipo);
                if (!int.TryParse(c.Argomenti![1], NumberStyles.None, CultureInfo.InvariantCulture, out _))
                    return string.Format(Strings.Git_Val_CondizioneNumeroNonValido, c.Tipo, c.Argomenti[1]);
                return null;

            case "BranchContieneModifiche":
            case "BranchNonContieneModifiche":
                if (conteggio < 2)
                    return string.Format(Strings.Git_Val_CondizioneArgomentiMinimo, c.Tipo, 2, conteggio);
                if (!ArgomentiTuttiNonVuoti(c.Argomenti!))
                    return string.Format(Strings.Git_Val_CondizioneArgomentoVuoto, c.Tipo);
                return null;

            case "FileContiene":
                if (conteggio != 3)
                    return string.Format(Strings.Git_Val_CondizioneArgomentiNumero, c.Tipo, 3, conteggio);
                if (string.IsNullOrWhiteSpace(c.Argomenti![0]) ||
                    string.IsNullOrEmpty(c.Argomenti[1]) ||
                    string.IsNullOrWhiteSpace(c.Argomenti[2]))
                {
                    return string.Format(Strings.Git_Val_CondizioneArgomentoVuoto, c.Tipo);
                }
                if (c.Argomenti[2] is not (ZonaLavoro or ZonaStaging or ZonaHead))
                    return string.Format(Strings.Git_Val_CondizioneZonaNonValida, c.Tipo, c.Argomenti[2]);
                return null;

            default:
                return string.Format(Strings.Git_Val_CondizioneTipoSconosciuto, c.Tipo);
        }
    }

    private static string TraduciZona(string zona) => zona switch
    {
        ZonaLavoro => Strings.Git_Zona_Lavoro,
        ZonaStaging => Strings.Git_Zona_Staging,
        ZonaHead => Strings.Git_Zona_Head,
        _ => zona
    };

    private static bool ArgomentiTuttiNonVuoti(IReadOnlyList<string> args)
    {
        for (int i = 0; i < args.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(args[i]))
                return false;
        }
        return true;
    }

    private static bool RiferimentoValido(RepoSimulato r, string rif, out string? commitId)
    {
        commitId = r.Risolvi(rif);
        if (commitId != null)
            return true;

        return string.Equals(rif, "HEAD", StringComparison.Ordinal) ||
               (!r.HeadStaccato && string.Equals(r.HeadBranch, rif, StringComparison.Ordinal));
    }

    private static (HashSet<string> Attive, HashSet<string> Annullate) CalcolaStatoModifiche(
        RepoSimulato r,
        string commitInizio)
    {
        var raggiungibili = r.Raggiungibili(commitInizio);
        var antenatiPerCommit = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (string id in raggiungibili)
            antenatiPerCommit[id] = new HashSet<string>(r.Raggiungibili(id), StringComparer.Ordinal);

        // raggiungibili è ordinato dal più recente al più vecchio: un revert che annulla un revert
        // precedente viene valutato prima e impedisce al revert annullato di restare attivo.
        var revertAttivi = new List<CommitSim>();
        foreach (string id in raggiungibili)
        {
            if (!r.Commit.TryGetValue(id, out var commit) || commit.Annullate.Count == 0)
                continue;

            bool revertAnnullato = revertAttivi.Any(d =>
                antenatiPerCommit[d.Etichetta].Contains(id) &&
                d.Annullate.Overlaps(commit.Modifiche));

            if (!revertAnnullato)
                revertAttivi.Add(commit);
        }

        var annullate = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rev in revertAttivi)
            annullate.UnionWith(rev.Annullate);

        var attive = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in raggiungibili)
        {
            if (!r.Commit.TryGetValue(id, out var commit))
                continue;

            foreach (string modId in commit.Modifiche)
            {
                bool annullata = revertAttivi.Any(rev =>
                    antenatiPerCommit[rev.Etichetta].Contains(id) &&
                    rev.Annullate.Contains(modId));

                if (!annullata)
                    attive.Add(modId);
            }
        }

        return (attive, annullate);
    }

    private static bool EPulito(RepoSimulato r)
    {
        if (r.FileInConflitto.Count > 0)
            return false;

        var headFiles = r.HeadCommit != null && r.Commit.TryGetValue(r.HeadCommit, out var head)
            ? head.File
            : null;

        var tuttiFile = new HashSet<string>(StringComparer.Ordinal);
        if (headFiles != null)
        {
            foreach (string k in headFiles.Keys)
                tuttiFile.Add(k);
        }
        foreach (string k in r.Indice.Keys)
            tuttiFile.Add(k);
        foreach (string k in r.Lavoro.Keys)
            tuttiFile.Add(k);

        foreach (string f in tuttiFile)
        {
            if (r.StatoFile(f) != StatoFileGit.Pulito)
                return false;
        }

        return true;
    }

    private static string NormalizzaNomeFile(string f)
    {
        string p = f.Trim().Replace('\\', '/');
        while (p.StartsWith("./", StringComparison.Ordinal))
            p = p[2..];
        return p;
    }
}
