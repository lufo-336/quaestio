using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Wsa.Quiz.Core.Risorse;
using Wsa.Quiz.Core.Services.Git;

namespace Wsa.Quiz.Core.Models.Laboratorio.Git;

/// <summary>
/// Stato di un singolo file rispetto a HEAD, staging area e working directory.
/// </summary>
public enum StatoFileGit
{
    NonTracciato,
    Modificato,
    InStaging,
    ModificatoEInStaging,
    InConflitto,
    Pulito
}

/// <summary>
/// Operazione git multi-passo attualmente in corso nel repository.
/// </summary>
public enum OperazioneGit
{
    Nessuna,
    Merge,
    Rebase,
    CherryPick
}

/// <summary>
/// Scelta di risoluzione per un blocco in conflitto.
/// </summary>
public enum SceltaBlocco
{
    Nostro,
    Loro,
    Entrambi
}

/// <summary>
/// Simulatore puro del repository git locale.
/// Parte già inizializzato sul branch <c>main</c> senza commit.
/// </summary>
public sealed class RepoSimulato
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> AlberoVuoto =
        new ReadOnlyDictionary<string, IReadOnlyList<string>>(
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal));

    private readonly Dictionary<string, CommitSim> _commit = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _ordineCommit = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _branch = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<string>> _lavoro = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<string>> _indice = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<BloccoFusione>> _fileInConflitto = new(StringComparer.Ordinal);
    private readonly HashSet<string> _fileConflittoMerge = new(StringComparer.Ordinal);
    private readonly List<(string Etichetta, string Azione)> _vociReflog = new();
    private readonly List<string> _reflogFormattato = new();

    private string? _headStaccatoCommit;
    private string? _mergeTargetBranch;
    private string? _mergeTargetCommit;
    private Dictionary<string, IReadOnlyList<string>>? _preMergeIndice;
    private Dictionary<string, IReadOnlyList<string>>? _preMergeLavoro;
    private int _prossimoNumeroCommit = 1;
    private int _prossimoOrdine = 1;
    private int _contatoreModifiche;

    public RepoSimulato()
    {
        HeadBranch = "main";
        HeadStaccato = false;
        Operazione = OperazioneGit.Nessuna;

        Commit = new ReadOnlyDictionary<string, CommitSim>(_commit);
        Branch = new ReadOnlyDictionary<string, string>(_branch);
        Lavoro = new ReadOnlyDictionary<string, IReadOnlyList<string>>(_lavoro);
        Indice = new ReadOnlyDictionary<string, IReadOnlyList<string>>(_indice);
        FileInConflitto = new ReadOnlyDictionary<string, IReadOnlyList<BloccoFusione>>(_fileInConflitto);
        Reflog = _reflogFormattato.AsReadOnly();
    }

    /// <summary>Tutti i commit creati nel repository (etichetta → istantanea).</summary>
    public IReadOnlyDictionary<string, CommitSim> Commit { get; }

    /// <summary>Branch esistenti (nome → etichetta del commit puntato).</summary>
    public IReadOnlyDictionary<string, string> Branch { get; }

    /// <summary>Nome del branch puntato da HEAD, oppure <c>null</c> se HEAD è staccato.</summary>
    public string? HeadBranch { get; private set; }

    /// <summary>Etichetta del commit puntato da HEAD, oppure <c>null</c> prima del primo commit.</summary>
    public string? HeadCommit =>
        HeadStaccato
            ? _headStaccatoCommit
            : (HeadBranch != null && _branch.TryGetValue(HeadBranch, out var c) ? c : null);

    /// <summary>True quando HEAD punta direttamente a un commit anziché a un branch.</summary>
    public bool HeadStaccato { get; private set; }

    /// <summary>File attualmente presenti nella working directory (nome → righe).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Lavoro { get; }

    /// <summary>File attualmente presenti nella staging area (nome → righe).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Indice { get; }

    /// <summary>Voci del reflog di HEAD dalla più recente (<c>HEAD@{0}</c>) alla più vecchia.</summary>
    public IReadOnlyList<string> Reflog { get; }

    /// <summary>File attualmente in conflitto con i rispettivi blocchi di fusione.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<BloccoFusione>> FileInConflitto { get; }

    /// <summary>Etichetta del lato nostro/base per i conflitti dell'operazione corrente.</summary>
    public string EtichettaLatoNostro => Operazione switch
    {
        OperazioneGit.Merge => HeadStaccato
            ? Strings.Git_Conflitto_LatoNostro_MergeStaccato
            : string.Format(Strings.Git_Conflitto_LatoNostro_MergeBranch, HeadBranch ?? "main"),
        OperazioneGit.Rebase => string.Format(
            Strings.Git_Conflitto_LatoNostro_Rebase,
            HeadBranch ?? HeadCommit ?? "HEAD"),
        OperazioneGit.CherryPick => Strings.Git_Conflitto_LatoNostro_CherryPick,
        _ => string.Empty
    };

    /// <summary>Etichetta del lato loro/commit applicato per i conflitti dell'operazione corrente.</summary>
    public string EtichettaLatoLoro => Operazione switch
    {
        OperazioneGit.Merge => string.Format(
            Strings.Git_Conflitto_LatoLoro_Merge,
            _mergeTargetBranch ?? _mergeTargetCommit ?? string.Empty),
        OperazioneGit.Rebase => string.Format(
            Strings.Git_Conflitto_LatoLoro_Rebase,
            string.Empty),
        OperazioneGit.CherryPick => string.Format(
            Strings.Git_Conflitto_LatoLoro_CherryPick,
            string.Empty),
        _ => string.Empty
    };

    /// <summary>Eventuale operazione multi-passo in corso (merge, rebase, cherry-pick).</summary>
    public OperazioneGit Operazione { get; private set; }

    /// <summary>
    /// Risolve un singolo blocco in conflitto di <paramref name="file"/>.
    /// Quando tutti i blocchi del file sono risolti, scrive il risultato nella working directory.
    /// </summary>
    public bool RisolviBlocco(string file, int indiceBlocco, SceltaBlocco scelta)
    {
        if (string.IsNullOrWhiteSpace(file) || !NormalizzaPercorso(file, out var norm))
            return false;

        if (!_fileInConflitto.TryGetValue(norm, out var blocchi))
            return false;

        if (indiceBlocco < 0 || indiceBlocco >= blocchi.Count)
            return false;

        var blocco = blocchi[indiceBlocco];
        if (!blocco.EConflitto)
            return false;

        IReadOnlyList<string> righeScelte;
        switch (scelta)
        {
            case SceltaBlocco.Nostro:
                righeScelte = blocco.Nostro ?? Array.Empty<string>();
                break;
            case SceltaBlocco.Loro:
                righeScelte = blocco.Loro ?? Array.Empty<string>();
                break;
            case SceltaBlocco.Entrambi:
                var unite = new List<string>();
                if (blocco.Nostro != null) unite.AddRange(blocco.Nostro);
                if (blocco.Loro != null) unite.AddRange(blocco.Loro);
                righeScelte = Array.AsReadOnly(unite.ToArray());
                break;
            default:
                return false;
        }

        var nuoviBlocchi = blocchi.ToArray();
        nuoviBlocchi[indiceBlocco] = new BloccoFusione(CopiaLinee(righeScelte), null, null);
        _fileInConflitto[norm] = Array.AsReadOnly(nuoviBlocchi);

        if (!nuoviBlocchi.Any(b => b.EConflitto))
        {
            var righeFinali = new List<string>();
            foreach (var b in nuoviBlocchi)
            {
                if (b.Comune != null)
                    righeFinali.AddRange(b.Comune);
            }
            _lavoro[norm] = Array.AsReadOnly(righeFinali.ToArray());
        }

        return true;
    }

    /// <summary>
    /// Esegue una riga di comando (git o finto comando sui file) senza lanciare eccezioni.
    /// In caso di errore lo stato del repository resta invariato.
    /// </summary>
    public EsitoComando Esegui(string? riga)
    {
        var cmd = ParserComandiGit.Analizza(riga, out var errore);
        if (cmd == null)
            return new EsitoComando(false, errore ?? Strings.Git_Msg_ComandoVuoto, false);

        return cmd.Verbo switch
        {
            "crea" => EseguiCrea(cmd),
            "modifica" => EseguiModifica(cmd),
            "elimina" => EseguiElimina(cmd),
            "status" => EseguiStatus(cmd),
            "add" => EseguiAdd(cmd),
            "commit" => EseguiCommit(cmd),
            "log" => EseguiLog(cmd),
            "diff" => EseguiDiff(cmd),
            "branch" => EseguiBranch(cmd),
            "switch" => EseguiSwitch(cmd),
            "checkout" => EseguiCheckout(cmd),
            "merge" => EseguiMerge(cmd),
            _ => new EsitoComando(false, string.Format(Strings.Git_Msg_ComandoSconosciuto, cmd.Verbo), false)
        };
    }

    /// <summary>
    /// Restituisce lo stato corrente del file <paramref name="f"/> rispetto a HEAD, staging e working directory.
    /// </summary>
    public StatoFileGit StatoFile(string f)
    {
        if (string.IsNullOrWhiteSpace(f))
            return StatoFileGit.Pulito;

        if (_fileInConflitto.ContainsKey(f))
            return StatoFileGit.InConflitto;

        var headFiles = HeadCommit != null && _commit.TryGetValue(HeadCommit, out var head)
            ? head.File
            : AlberoVuoto;

        bool inHead = headFiles.TryGetValue(f, out var headLinee);
        bool inIndice = _indice.TryGetValue(f, out var indiceLinee);
        bool inLavoro = _lavoro.TryGetValue(f, out var lavoroLinee);

        if (!inHead && !inIndice && inLavoro)
            return StatoFileGit.NonTracciato;

        if (!inHead && !inIndice && !inLavoro)
            return StatoFileGit.Pulito;

        bool stagedChange = inHead != inIndice ||
                            (inHead && inIndice && !LineeUguali(headLinee!, indiceLinee!));
        bool worktreeChange = inIndice != inLavoro ||
                              (inIndice && inLavoro && !LineeUguali(indiceLinee!, lavoroLinee!));

        if (stagedChange && worktreeChange)
            return StatoFileGit.ModificatoEInStaging;
        if (stagedChange)
            return StatoFileGit.InStaging;
        if (worktreeChange)
            return StatoFileGit.Modificato;
        return StatoFileGit.Pulito;
    }

    /// <summary>
    /// Risolve un riferimento (es. <c>HEAD</c>, nome branch, etichetta commit) all'etichetta del commit, oppure <c>null</c>.
    /// </summary>
    public string? Risolvi(string? rif)
    {
        if (string.IsNullOrWhiteSpace(rif))
            return null;

        string chiave = rif.Trim();
        if (string.Equals(chiave, "HEAD", StringComparison.Ordinal))
            return HeadCommit;

        if (_branch.TryGetValue(chiave, out var daBranch))
            return daBranch;

        if (_commit.ContainsKey(chiave))
            return chiave;

        return null;
    }

    /// <summary>
    /// Restituisce le etichette dei commit raggiungibili da <paramref name="rif"/> seguendo tutti i genitori,
    /// ordinate dal più recente al più vecchio.
    /// </summary>
    public IReadOnlyList<string> Raggiungibili(string? rif)
    {
        string? inizio = Risolvi(rif);
        if (inizio == null)
            return Array.Empty<string>();

        var visitati = new HashSet<string>(StringComparer.Ordinal);
        var coda = new Queue<string>();
        visitati.Add(inizio);
        coda.Enqueue(inizio);

        while (coda.Count > 0)
        {
            string corrente = coda.Dequeue();
            if (!_commit.TryGetValue(corrente, out var c))
                continue;

            foreach (string genitore in c.Genitori)
            {
                if (visitati.Add(genitore))
                    coda.Enqueue(genitore);
            }
        }

        return visitati
            .OrderByDescending(id => _ordineCommit.GetValueOrDefault(id, 0))
            .ToArray();
    }

    private EsitoComando EseguiCrea(ComandoGit cmd)
    {
        if (cmd.Opzioni.Count > 0)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, cmd.Opzioni[0]), false);

        if (cmd.Argomenti.Count is < 1 or > 2)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

        if (!NormalizzaPercorso(cmd.Argomenti[0], out var file))
            return new EsitoComando(false, string.Format(Strings.Git_Msg_NomeFileNonValido, cmd.Argomenti[0]), false);

        if (_lavoro.ContainsKey(file))
            return new EsitoComando(false, string.Format(Strings.Git_Msg_FileGiaEsistente, file), false);

        IReadOnlyList<string> righe = cmd.Argomenti.Count == 2
            ? (cmd.Argomenti[1].Length == 0
                ? Array.Empty<string>()
                : Array.AsReadOnly(cmd.Argomenti[1].Split('|')))
            : Array.AsReadOnly(new[] { $"contenuto iniziale di {file}" });

        _lavoro[file] = righe;
        return new EsitoComando(true, string.Format(Strings.Git_Msg_FileCreato, file), true);
    }

    private EsitoComando EseguiModifica(ComandoGit cmd)
    {
        if (cmd.Opzioni.Count > 0)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, cmd.Opzioni[0]), false);

        if (cmd.Argomenti.Count is not (1 or 3))
            return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

        if (!NormalizzaPercorso(cmd.Argomenti[0], out var file))
            return new EsitoComando(false, string.Format(Strings.Git_Msg_NomeFileNonValido, cmd.Argomenti[0]), false);

        if (!_lavoro.TryGetValue(file, out var attuali))
            return new EsitoComando(false, string.Format(Strings.Git_Msg_FileNonTrovato, file), false);

        var nuove = new List<string>(attuali);

        if (cmd.Argomenti.Count == 1)
        {
            int numero = ++_contatoreModifiche;
            string contesto = HeadStaccato ? (HeadCommit ?? "HEAD") : (HeadBranch ?? "main");
            nuove.Add($"modifica n. {numero} su {contesto}");
        }
        else
        {
            if (!int.TryParse(cmd.Argomenti[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int numeroRiga) ||
                numeroRiga < 1 || numeroRiga > nuove.Count)
            {
                return new EsitoComando(
                    false,
                    string.Format(Strings.Git_Msg_NumeroRigaNonValido, file, cmd.Argomenti[1], nuove.Count),
                    false);
            }

            nuove[numeroRiga - 1] = cmd.Argomenti[2];
        }

        _lavoro[file] = Array.AsReadOnly(nuove.ToArray());
        return new EsitoComando(true, string.Format(Strings.Git_Msg_FileModificato, file), true);
    }

    private EsitoComando EseguiElimina(ComandoGit cmd)
    {
        if (cmd.Opzioni.Count > 0)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, cmd.Opzioni[0]), false);

        if (cmd.Argomenti.Count != 1)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

        if (!NormalizzaPercorso(cmd.Argomenti[0], out var file))
            return new EsitoComando(false, string.Format(Strings.Git_Msg_NomeFileNonValido, cmd.Argomenti[0]), false);

        if (!_lavoro.Remove(file))
            return new EsitoComando(false, string.Format(Strings.Git_Msg_FileNonTrovato, file), false);

        return new EsitoComando(true, string.Format(Strings.Git_Msg_FileEliminato, file), true);
    }

    private EsitoComando EseguiStatus(ComandoGit cmd)
    {
        if (cmd.Opzioni.Count > 0)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, cmd.Opzioni[0]), false);

        if (cmd.Argomenti.Count > 0)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

        var headFiles = HeadCommit != null && _commit.TryGetValue(HeadCommit, out var head)
            ? head.File
            : AlberoVuoto;

        var tuttiFile = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var k in headFiles.Keys) tuttiFile.Add(k);
        foreach (var k in _indice.Keys) tuttiFile.Add(k);
        foreach (var k in _lavoro.Keys) tuttiFile.Add(k);
        foreach (var k in _fileInConflitto.Keys) tuttiFile.Add(k);

        var inConflitto = new List<string>();
        var inStaging = new List<string>();
        var modificati = new List<string>();
        var nonTracciati = new List<string>();

        foreach (string f in tuttiFile)
        {
            if (_fileInConflitto.ContainsKey(f))
            {
                inConflitto.Add($"  {Strings.Git_Msg_StatusInConflittoEtichetta}: {f}");
                continue;
            }

            bool inHead = headFiles.TryGetValue(f, out var headLinee);
            bool inIndice = _indice.TryGetValue(f, out var indiceLinee);
            bool inLavoro = _lavoro.TryGetValue(f, out var lavoroLinee);

            if (!inHead && !inIndice && inLavoro)
            {
                nonTracciati.Add($"  {f}");
                continue;
            }

            if (inHead != inIndice || (inHead && inIndice && !LineeUguali(headLinee!, indiceLinee!)))
            {
                string stato = !inHead
                    ? Strings.Git_Msg_StatusNuovo
                    : !inIndice ? Strings.Git_Msg_StatusEliminato : Strings.Git_Msg_StatusModificato;
                inStaging.Add($"  {stato}: {f}");
            }

            if (inIndice && !inLavoro)
            {
                modificati.Add($"  {Strings.Git_Msg_StatusEliminato}: {f}");
            }
            else if (inIndice && inLavoro && !LineeUguali(indiceLinee!, lavoroLinee!))
            {
                modificati.Add($"  {Strings.Git_Msg_StatusModificato}: {f}");
            }
            else if (!inIndice && inHead && inLavoro)
            {
                // Eliminato nello staging ma ricreato nella working directory: come git vero appare fra i non tracciati.
                nonTracciati.Add($"  {f}");
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine(HeadStaccato
            ? string.Format(Strings.Git_Msg_StatusHeadStaccato, HeadCommit ?? "HEAD")
            : string.Format(Strings.Git_Msg_StatusSulBranch, HeadBranch ?? "main"));

        if (HeadCommit == null)
            sb.AppendLine(Strings.Git_Msg_StatusNessunCommit);

        if (inConflitto.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(Strings.Git_Msg_StatusInConflitto);
            foreach (var r in inConflitto) sb.AppendLine(r);
        }

        if (inStaging.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(Strings.Git_Msg_StatusInStaging);
            foreach (var r in inStaging) sb.AppendLine(r);
        }

        if (modificati.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(Strings.Git_Msg_StatusModificati);
            foreach (var r in modificati) sb.AppendLine(r);
        }

        if (nonTracciati.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(Strings.Git_Msg_StatusNonTracciati);
            foreach (var r in nonTracciati) sb.AppendLine(r);
        }

        if (inConflitto.Count == 0 && inStaging.Count == 0 && modificati.Count == 0 && nonTracciati.Count == 0)
            sb.AppendLine(Strings.Git_Msg_StatusPulito);

        return new EsitoComando(true, sb.ToString().TrimEnd(), false);
    }

    private EsitoComando EseguiAdd(ComandoGit cmd)
    {
        if (cmd.Opzioni.Count > 0)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, cmd.Opzioni[0]), false);

        if (cmd.Argomenti.Count == 0)
            return new EsitoComando(false, Strings.Git_Msg_AddNessunFile, false);

        bool aggiungiTutto = false;
        var fileNormalizzati = new List<string>();

        foreach (string arg in cmd.Argomenti)
        {
            if (string.Equals(arg, ".", StringComparison.Ordinal))
            {
                aggiungiTutto = true;
                continue;
            }

            if (!NormalizzaPercorso(arg, out var norm))
                return new EsitoComando(false, string.Format(Strings.Git_Msg_NomeFileNonValido, arg), false);

            if (!_lavoro.ContainsKey(norm) && !_indice.ContainsKey(norm) && !_fileInConflitto.ContainsKey(norm))
                return new EsitoComando(false, string.Format(Strings.Git_Msg_AddFileInesistente, arg), false);

            fileNormalizzati.Add(norm);
        }

        bool cambiato = false;

        if (aggiungiTutto)
        {
            foreach (var (nome, righe) in _lavoro)
            {
                if (!_indice.TryGetValue(nome, out var esistenti) || !LineeUguali(esistenti, righe))
                {
                    _indice[nome] = CopiaLinee(righe);
                    cambiato = true;
                }
                if (_fileInConflitto.Remove(nome))
                    cambiato = true;
            }

            var daRimuovere = _indice.Keys.Where(k => !_lavoro.ContainsKey(k)).ToArray();
            foreach (string k in daRimuovere)
            {
                _indice.Remove(k);
                _fileInConflitto.Remove(k);
                cambiato = true;
            }
        }
        else
        {
            foreach (string f in fileNormalizzati)
            {
                if (_lavoro.TryGetValue(f, out var righeLavoro))
                {
                    if (!_indice.TryGetValue(f, out var esistenti) || !LineeUguali(esistenti, righeLavoro))
                    {
                        _indice[f] = CopiaLinee(righeLavoro);
                        cambiato = true;
                    }
                }
                else if (_indice.Remove(f))
                {
                    cambiato = true;
                }

                if (_fileInConflitto.Remove(f))
                    cambiato = true;
            }
        }

        return new EsitoComando(
            true,
            cambiato ? Strings.Git_Msg_AddEseguito : Strings.Git_Msg_AddNessunaModifica,
            cambiato);
    }

    private EsitoComando EseguiCommit(ComandoGit cmd)
    {
        if (Operazione == OperazioneGit.Rebase)
            return new EsitoComando(false, Strings.Git_Msg_CommitDuranteRebase, false);

        if (_fileInConflitto.Count > 0)
            return new EsitoComando(false, Strings.Git_Msg_CommitFileInConflitto, false);

        bool haM = false;
        foreach (string opz in cmd.Opzioni)
        {
            if (string.Equals(opz, "-m", StringComparison.Ordinal))
            {
                haM = true;
                continue;
            }

            return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, opz), false);
        }

        if (Operazione == OperazioneGit.Merge)
        {
            string messaggioMerge;
            if (haM)
            {
                if (cmd.Argomenti.Count == 0)
                    return new EsitoComando(false, Strings.Git_Msg_CommitMessaggioMancante, false);
                if (cmd.Argomenti.Count > 1)
                    return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);
                messaggioMerge = cmd.Argomenti[0];
                if (string.IsNullOrWhiteSpace(messaggioMerge))
                    return new EsitoComando(false, Strings.Git_Msg_CommitMessaggioVuoto, false);
            }
            else
            {
                if (cmd.Argomenti.Count > 0)
                    return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

                messaggioMerge = _mergeTargetBranch != null
                    ? $"Merge branch '{_mergeTargetBranch}'"
                    : $"Merge commit '{_mergeTargetCommit}'";
            }

            string etichettaMerge = $"C{_prossimoNumeroCommit++}";
            var genitoriMerge = new[] { HeadCommit!, _mergeTargetCommit! };
            var modificheMerge = CalcolaModificheCommitMerge(etichettaMerge, HeadCommit!, _mergeTargetCommit!);
            var commitMerge = new CommitSim(
                etichettaMerge,
                messaggioMerge,
                genitoriMerge,
                _indice,
                modificheMerge);

            _commit[etichettaMerge] = commitMerge;
            _ordineCommit[etichettaMerge] = _prossimoOrdine++;
            AggiornaHead(etichettaMerge);
            RegistraReflog(etichettaMerge, $"commit (merge): {messaggioMerge}");

            Operazione = OperazioneGit.Nessuna;
            _mergeTargetBranch = null;
            _mergeTargetCommit = null;
            _preMergeIndice = null;
            _preMergeLavoro = null;
            _fileConflittoMerge.Clear();

            string prefissoMerge = HeadStaccato ? "detached HEAD" : (HeadBranch ?? "main");
            return new EsitoComando(true, $"[{prefissoMerge} {etichettaMerge}] {messaggioMerge}", true);
        }

        if (!haM)
            return new EsitoComando(false, Strings.Git_Msg_CommitSenzaM, false);

        if (cmd.Argomenti.Count == 0)
            return new EsitoComando(false, Strings.Git_Msg_CommitMessaggioMancante, false);

        if (cmd.Argomenti.Count > 1)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

        string messaggio = cmd.Argomenti[0];
        if (string.IsNullOrWhiteSpace(messaggio))
            return new EsitoComando(false, Strings.Git_Msg_CommitMessaggioVuoto, false);

        var headFiles = HeadCommit != null && _commit.TryGetValue(HeadCommit, out var head)
            ? head.File
            : null;

        if (headFiles == null ? _indice.Count == 0 : AlberiUguali(headFiles, _indice))
            return new EsitoComando(false, Strings.Git_Msg_CommitNienteInStaging, false);

        string etichetta = $"C{_prossimoNumeroCommit++}";
        var genitori = HeadCommit == null ? Array.Empty<string>() : new[] { HeadCommit };
        var commit = new CommitSim(
            etichetta,
            messaggio,
            genitori,
            _indice,
            new[] { etichetta });

        _commit[etichetta] = commit;
        _ordineCommit[etichetta] = _prossimoOrdine++;
        AggiornaHead(etichetta);

        string azioneReflog = genitori.Length == 0
            ? $"commit (initial): {messaggio}"
            : $"commit: {messaggio}";
        RegistraReflog(etichetta, azioneReflog);

        string prefissoHead = HeadStaccato ? "detached HEAD" : (HeadBranch ?? "main");
        return new EsitoComando(true, $"[{prefissoHead} {etichetta}] {messaggio}", true);
    }

    private EsitoComando EseguiLog(ComandoGit cmd)
    {
        bool oneline = false;
        bool all = false;

        foreach (string opz in cmd.Opzioni)
        {
            if (string.Equals(opz, "--oneline", StringComparison.Ordinal))
                oneline = true;
            else if (string.Equals(opz, "--all", StringComparison.Ordinal))
                all = true;
            else
                return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, opz), false);
        }

        if (cmd.Argomenti.Count > 0)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

        IReadOnlyList<string> elenco;
        if (all)
        {
            var raggiunti = new HashSet<string>(StringComparer.Ordinal);
            foreach (string branchHead in _branch.Values)
            {
                foreach (string c in Raggiungibili(branchHead))
                    raggiunti.Add(c);
            }

            if (HeadCommit != null)
            {
                foreach (string c in Raggiungibili("HEAD"))
                    raggiunti.Add(c);
            }

            if (raggiunti.Count == 0)
                return new EsitoComando(false, Strings.Git_Msg_LogVuoto, false);

            elenco = raggiunti
                .OrderByDescending(id => _ordineCommit.GetValueOrDefault(id, 0))
                .ToArray();
        }
        else
        {
            if (HeadCommit == null)
                return new EsitoComando(false, string.Format(Strings.Git_Msg_LogNessunCommit, HeadBranch ?? "HEAD"), false);

            elenco = Raggiungibili("HEAD");
        }

        var sb = new StringBuilder();
        for (int i = 0; i < elenco.Count; i++)
        {
            var commit = _commit[elenco[i]];
            string decorazione = FormattaDecorazione(commit.Etichetta);
            if (oneline)
            {
                sb.Append(commit.Etichetta);
                if (!string.IsNullOrEmpty(decorazione))
                    sb.Append(' ').Append(decorazione);
                sb.Append(' ').AppendLine(commit.Messaggio);
            }
            else
            {
                if (i > 0)
                    sb.AppendLine();
                sb.Append("commit ").Append(commit.Etichetta);
                if (!string.IsNullOrEmpty(decorazione))
                    sb.Append(' ').Append(decorazione);
                sb.AppendLine();
                sb.Append("    ").AppendLine(commit.Messaggio);
            }
        }

        return new EsitoComando(true, sb.ToString().TrimEnd(), false);
    }

    private EsitoComando EseguiDiff(ComandoGit cmd)
    {
        bool staged = false;
        foreach (string opz in cmd.Opzioni)
        {
            if (string.Equals(opz, "--staged", StringComparison.Ordinal) ||
                string.Equals(opz, "--cached", StringComparison.Ordinal))
            {
                staged = true;
            }
            else
            {
                return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, opz), false);
            }
        }

        string? filtroFile = null;
        if (cmd.Argomenti.Count > 1)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

        if (cmd.Argomenti.Count == 1)
        {
            if (!NormalizzaPercorso(cmd.Argomenti[0], out filtroFile))
                return new EsitoComando(false, string.Format(Strings.Git_Msg_NomeFileNonValido, cmd.Argomenti[0]), false);
        }

        IReadOnlyDictionary<string, IReadOnlyList<string>> prima;
        IReadOnlyDictionary<string, IReadOnlyList<string>> dopo;
        IEnumerable<string> chiaviCandidate;

        if (staged)
        {
            prima = HeadCommit != null && _commit.TryGetValue(HeadCommit, out var head)
                ? head.File
                : AlberoVuoto;
            dopo = _indice;
            chiaviCandidate = prima.Keys.Union(dopo.Keys, StringComparer.Ordinal);
        }
        else
        {
            prima = _indice;
            dopo = _lavoro;
            // Come git diff senza --staged: confronta solo i file tracciati nello staging (ignora i non tracciati).
            chiaviCandidate = _indice.Keys;
        }

        var fileOrdinati = chiaviCandidate
            .Where(f => filtroFile == null || string.Equals(f, filtroFile, StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();

        var sb = new StringBuilder();
        foreach (string f in fileOrdinati)
        {
            prima.TryGetValue(f, out var righePrima);
            dopo.TryGetValue(f, out var righeDopo);

            if (righePrima != null && righeDopo != null && LineeUguali(righePrima, righeDopo))
                continue;

            if (righePrima == null && righeDopo == null)
                continue;

            if (sb.Length > 0)
                sb.AppendLine();

            AppendDiffFile(sb, f, righePrima, righeDopo);
        }

        if (sb.Length == 0)
            return new EsitoComando(true, Strings.Git_Msg_DiffNessunaDifferenza, false);

        return new EsitoComando(true, sb.ToString().TrimEnd(), false);
    }

    private EsitoComando EseguiBranch(ComandoGit cmd)
    {
        bool eliminaDolce = false;
        bool eliminaForzata = false;

        foreach (string opz in cmd.Opzioni)
        {
            if (string.Equals(opz, "-d", StringComparison.Ordinal))
                eliminaDolce = true;
            else if (string.Equals(opz, "-D", StringComparison.Ordinal))
                eliminaForzata = true;
            else
                return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, opz), false);
        }

        if (eliminaDolce && eliminaForzata)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, "-D"), false);

        if (!eliminaDolce && !eliminaForzata)
        {
            if (cmd.Argomenti.Count == 0)
            {
                if (_branch.Count == 0)
                    return new EsitoComando(true, Strings.Git_Msg_BranchNessunCommit, false);

                var sb = new StringBuilder();
                if (HeadStaccato && HeadCommit != null)
                    sb.Append("* (HEAD detached at ").Append(HeadCommit).AppendLine(")");

                foreach (string b in _branch.Keys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    string prefisso = !HeadStaccato && string.Equals(HeadBranch, b, StringComparison.Ordinal) ? "* " : "  ";
                    sb.Append(prefisso).AppendLine(b);
                }

                return new EsitoComando(true, sb.ToString().TrimEnd(), false);
            }

            if (cmd.Argomenti.Count > 1)
                return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

            if (HeadCommit == null)
                return new EsitoComando(false, Strings.Git_Msg_BranchNessunCommit, false);

            string nuovoNome = cmd.Argomenti[0];
            if (!NomeBranchValido(nuovoNome))
                return new EsitoComando(false, string.Format(Strings.Git_Msg_BranchNomeNonValido, nuovoNome), false);

            if (_branch.ContainsKey(nuovoNome))
                return new EsitoComando(false, string.Format(Strings.Git_Msg_BranchGiaEsistente, nuovoNome), false);

            _branch[nuovoNome] = HeadCommit;
            return new EsitoComando(true, string.Format(Strings.Git_Msg_BranchCreato, nuovoNome, HeadCommit), true);
        }

        if (cmd.Argomenti.Count != 1)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

        string daEliminare = cmd.Argomenti[0];
        if (!HeadStaccato && string.Equals(HeadBranch, daEliminare, StringComparison.Ordinal))
            return new EsitoComando(false, string.Format(Strings.Git_Msg_BranchCorrenteNonEliminabile, daEliminare), false);

        if (!_branch.TryGetValue(daEliminare, out var targetCommit))
            return new EsitoComando(false, string.Format(Strings.Git_Msg_BranchNonTrovato, daEliminare), false);

        if (!eliminaForzata)
        {
            bool unito = HeadCommit != null &&
                         Raggiungibili("HEAD").Contains(targetCommit, StringComparer.Ordinal);
            if (!unito)
                return new EsitoComando(false, string.Format(Strings.Git_Msg_BranchNonUnito, daEliminare), false);
        }

        _branch.Remove(daEliminare);
        return new EsitoComando(true, string.Format(Strings.Git_Msg_BranchEliminato, daEliminare, targetCommit), true);
    }

    private EsitoComando EseguiSwitch(ComandoGit cmd)
    {
        bool crea = false;
        foreach (string opz in cmd.Opzioni)
        {
            if (string.Equals(opz, "-c", StringComparison.Ordinal))
                crea = true;
            else
                return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, opz), false);
        }

        return EseguiCambioBranch(cmd, crea);
    }

    private EsitoComando EseguiCheckout(ComandoGit cmd)
    {
        bool crea = false;
        foreach (string opz in cmd.Opzioni)
        {
            if (string.Equals(opz, "-b", StringComparison.Ordinal))
                crea = true;
            else
                return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, opz), false);
        }

        return EseguiCambioBranch(cmd, crea);
    }

    private EsitoComando EseguiCambioBranch(ComandoGit cmd, bool crea)
    {
        if (Operazione != OperazioneGit.Nessuna)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_OperazioneInCorso, cmd.Verbo), false);

        if (cmd.Argomenti.Count != 1)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

        string target = cmd.Argomenti[0];

        if (crea)
        {
            if (!NomeBranchValido(target))
                return new EsitoComando(false, string.Format(Strings.Git_Msg_BranchNomeNonValido, target), false);

            if (HeadCommit == null)
            {
                if (string.Equals(HeadBranch, target, StringComparison.Ordinal))
                    return new EsitoComando(false, string.Format(Strings.Git_Msg_BranchGiaEsistente, target), false);

                HeadBranch = target;
                HeadStaccato = false;
                return new EsitoComando(true, string.Format(Strings.Git_Msg_SwitchNuovoBranch, target), true);
            }

            if (_branch.ContainsKey(target))
                return new EsitoComando(false, string.Format(Strings.Git_Msg_BranchGiaEsistente, target), false);

            string commitHead = HeadCommit;
            string da = HeadStaccato ? commitHead : (HeadBranch ?? "main");
            _branch[target] = commitHead;
            HeadBranch = target;
            HeadStaccato = false;
            _headStaccatoCommit = null;
            RegistraReflog(commitHead, $"checkout: moving from {da} to {target}");

            return new EsitoComando(true, string.Format(Strings.Git_Msg_SwitchNuovoBranch, target), true);
        }

        if (!HeadStaccato && string.Equals(HeadBranch, target, StringComparison.Ordinal))
            return new EsitoComando(true, string.Format(Strings.Git_Msg_SwitchGiaSulBranch, target), false);

        if (!_branch.TryGetValue(target, out var targetCommit))
            return new EsitoComando(false, string.Format(Strings.Git_Msg_BranchNonTrovato, target), false);

        if (!VerificaEPermutaAlberi(
                HeadCommit,
                targetCommit,
                perMerge: false,
                out var erroreSwitch,
                out var nuovoIndice,
                out var nuovoLavoro))
        {
            return new EsitoComando(false, erroreSwitch!, false);
        }

        string origine = HeadStaccato ? (HeadCommit ?? "HEAD") : (HeadBranch ?? "main");
        ApplicaIndiceELavoro(nuovoIndice!, nuovoLavoro!);
        HeadBranch = target;
        HeadStaccato = false;
        _headStaccatoCommit = null;
        RegistraReflog(targetCommit, $"checkout: moving from {origine} to {target}");

        return new EsitoComando(true, string.Format(Strings.Git_Msg_SwitchEseguito, target), true);
    }

    private EsitoComando EseguiMerge(ComandoGit cmd)
    {
        bool abort = false;
        foreach (string opz in cmd.Opzioni)
        {
            if (string.Equals(opz, "--abort", StringComparison.Ordinal))
                abort = true;
            else
                return new EsitoComando(false, string.Format(Strings.Git_Msg_OpzioneSconosciuta, cmd.Verbo, opz), false);
        }

        if (abort)
        {
            if (cmd.Argomenti.Count > 0)
                return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

            if (Operazione != OperazioneGit.Merge)
                return new EsitoComando(false, Strings.Git_Msg_MergeNessunMergeDaAnnullare, false);

            var headAlbero = HeadCommit != null && _commit.TryGetValue(HeadCommit, out var h)
                ? h.File
                : AlberoVuoto;

            ApplicaIndiceELavoro(
                _preMergeIndice ?? CopiaDizionario(headAlbero),
                _preMergeLavoro ?? CopiaDizionario(headAlbero));

            _fileInConflitto.Clear();
            _fileConflittoMerge.Clear();
            Operazione = OperazioneGit.Nessuna;
            _mergeTargetBranch = null;
            _mergeTargetCommit = null;
            _preMergeIndice = null;
            _preMergeLavoro = null;

            return new EsitoComando(true, Strings.Git_Msg_MergeAnnullato, true);
        }

        if (Operazione != OperazioneGit.Nessuna)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_OperazioneInCorso, cmd.Verbo), false);

        if (cmd.Argomenti.Count != 1)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_ArgomentiNonValidi, cmd.Verbo), false);

        if (HeadCommit == null)
            return new EsitoComando(false, Strings.Git_Msg_MergeNessunCommit, false);

        string targetNome = cmd.Argomenti[0];
        string? targetCommit = Risolvi(targetNome);
        if (targetCommit == null)
            return new EsitoComando(false, string.Format(Strings.Git_Msg_MergeRiferimentoNonValido, targetNome), false);

        if (string.Equals(HeadCommit, targetCommit, StringComparison.Ordinal) ||
            Raggiungibili(HeadCommit).Contains(targetCommit, StringComparer.Ordinal))
        {
            return new EsitoComando(true, Strings.Git_Msg_MergeGiaAggiornato, false);
        }

        if (Raggiungibili(targetCommit).Contains(HeadCommit, StringComparer.Ordinal))
        {
            if (!VerificaEPermutaAlberi(
                    HeadCommit,
                    targetCommit,
                    perMerge: true,
                    out var erroreFf,
                    out var ffIndice,
                    out var ffLavoro))
            {
                return new EsitoComando(false, erroreFf!, false);
            }

            string vecchioHead = HeadCommit;
            ApplicaIndiceELavoro(ffIndice!, ffLavoro!);
            AggiornaHead(targetCommit);
            RegistraReflog(targetCommit, $"merge {targetNome}: Fast-forward");

            return new EsitoComando(true, string.Format(Strings.Git_Msg_MergeFastForward, vecchioHead, targetCommit), true);
        }

        string? baseCommit = TrovaAntenatoComune(HeadCommit, targetCommit);
        if (baseCommit == null)
            return new EsitoComando(false, Strings.Git_Msg_MergeStorieNonCorrelate, false);

        var baseFiles = _commit[baseCommit].File;
        var oursFiles = _commit[HeadCommit].File;
        var theirsFiles = _commit[targetCommit].File;

        if (!VerificaModificheLocaliPerMerge(baseFiles, oursFiles, theirsFiles, out var erroreMerge))
            return new EsitoComando(false, erroreMerge!, false);

        var tuttiFile = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var k in baseFiles.Keys) tuttiFile.Add(k);
        foreach (var k in oursFiles.Keys) tuttiFile.Add(k);
        foreach (var k in theirsFiles.Keys) tuttiFile.Add(k);

        var puliti = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var eliminati = new HashSet<string>(StringComparer.Ordinal);
        var conflitti = new Dictionary<string, IReadOnlyList<BloccoFusione>>(StringComparer.Ordinal);

        foreach (string f in tuttiFile)
        {
            bool inB = baseFiles.TryGetValue(f, out var bLinee);
            bool inH = oursFiles.TryGetValue(f, out var hLinee);
            bool inT = theirsFiles.TryGetValue(f, out var tLinee);

            if (inH && inT && LineeUguali(hLinee!, tLinee!))
            {
                puliti[f] = CopiaLinee(hLinee!);
                continue;
            }

            if (!inH && !inT)
            {
                eliminati.Add(f);
                continue;
            }

            if (inB)
            {
                if (inH && LineeUguali(bLinee!, hLinee!))
                {
                    if (inT)
                        puliti[f] = CopiaLinee(tLinee!);
                    else
                        eliminati.Add(f);
                    continue;
                }

                if (inT && LineeUguali(bLinee!, tLinee!))
                {
                    if (inH)
                        puliti[f] = CopiaLinee(hLinee!);
                    else
                        eliminati.Add(f);
                    continue;
                }

                if (!inH && inT)
                {
                    conflitti[f] = Array.AsReadOnly(new[]
                    {
                        new BloccoFusione(null, Array.Empty<string>(), CopiaLinee(tLinee!))
                    });
                    continue;
                }

                if (inH && !inT)
                {
                    conflitti[f] = Array.AsReadOnly(new[]
                    {
                        new BloccoFusione(null, CopiaLinee(hLinee!), Array.Empty<string>())
                    });
                    continue;
                }

                var res = FusioneRighe.Fondi(bLinee!, hLinee!, tLinee!);
                if (!res.Conflitto)
                {
                    puliti[f] = EstraiLineeComuni(res.Blocchi);
                }
                else
                {
                    conflitti[f] = res.Blocchi;
                }
            }
            else
            {
                if (inH && !inT)
                {
                    puliti[f] = CopiaLinee(hLinee!);
                }
                else if (!inH && inT)
                {
                    puliti[f] = CopiaLinee(tLinee!);
                }
                else
                {
                    var res = FusioneRighe.Fondi(Array.Empty<string>(), hLinee!, tLinee!);
                    conflitti[f] = res.Blocchi;
                }
            }
        }

        if (conflitti.Count == 0)
        {
            var nuovoIndice = new Dictionary<string, IReadOnlyList<string>>(_indice, StringComparer.Ordinal);
            var nuovoLavoro = new Dictionary<string, IReadOnlyList<string>>(_lavoro, StringComparer.Ordinal);

            foreach (var (f, righe) in puliti)
            {
                bool lavoroModificato = _indice.TryGetValue(f, out var idxR) != _lavoro.TryGetValue(f, out var lavR) ||
                                        (idxR != null && lavR != null && !LineeUguali(idxR, lavR));

                nuovoIndice[f] = CopiaLinee(righe);
                if (!lavoroModificato)
                    nuovoLavoro[f] = CopiaLinee(righe);
            }

            foreach (string f in eliminati)
            {
                nuovoIndice.Remove(f);
                nuovoLavoro.Remove(f);
            }

            ApplicaIndiceELavoro(nuovoIndice, nuovoLavoro);

            string etichetta = $"C{_prossimoNumeroCommit++}";
            string messaggio = _branch.ContainsKey(targetNome)
                ? $"Merge branch '{targetNome}'"
                : $"Merge commit '{targetNome}'";
            var commit = new CommitSim(
                etichetta,
                messaggio,
                new[] { HeadCommit, targetCommit },
                _indice,
                Array.Empty<string>());

            _commit[etichetta] = commit;
            _ordineCommit[etichetta] = _prossimoOrdine++;
            AggiornaHead(etichetta);
            RegistraReflog(etichetta, $"merge {targetNome}: Merge made by the 'ort' strategy.");

            return new EsitoComando(true, string.Format(Strings.Git_Msg_MergeRiuscito, etichetta), true);
        }

        _preMergeIndice = CopiaDizionario(_indice);
        _preMergeLavoro = CopiaDizionario(_lavoro);
        Operazione = OperazioneGit.Merge;
        _mergeTargetBranch = _branch.ContainsKey(targetNome) ? targetNome : null;
        _mergeTargetCommit = targetCommit;

        foreach (var (f, righe) in puliti)
        {
            bool lavoroModificato = _indice.TryGetValue(f, out var idxR) != _lavoro.TryGetValue(f, out var lavR) ||
                                    (idxR != null && lavR != null && !LineeUguali(idxR, lavR));

            _indice[f] = CopiaLinee(righe);
            if (!lavoroModificato)
                _lavoro[f] = CopiaLinee(righe);
        }

        foreach (string f in eliminati)
        {
            _indice.Remove(f);
            _lavoro.Remove(f);
        }

        _fileInConflitto.Clear();
        _fileConflittoMerge.Clear();
        string etichettaNostro = EtichettaLatoNostro;
        string etichettaLoro = EtichettaLatoLoro;

        foreach (var (f, blocchi) in conflitti)
        {
            _fileInConflitto[f] = blocchi;
            _fileConflittoMerge.Add(f);
            _lavoro[f] = FormattaConflittoInLavoro(blocchi, etichettaNostro, etichettaLoro);
        }

        return new EsitoComando(true, string.Format(Strings.Git_Msg_MergeConflitto, conflitti.Count), true);
    }

    private string FormattaDecorazione(string etichetta)
    {
        var voci = new List<string>();
        bool headSuQuesto = string.Equals(HeadCommit, etichetta, StringComparison.Ordinal);

        if (headSuQuesto && HeadStaccato)
            voci.Add("HEAD");

        foreach (string nomeBranch in _branch
                     .Where(kv => string.Equals(kv.Value, etichetta, StringComparison.Ordinal))
                     .Select(kv => kv.Key)
                     .OrderBy(n => n, StringComparer.Ordinal))
        {
            if (headSuQuesto && !HeadStaccato && string.Equals(nomeBranch, HeadBranch, StringComparison.Ordinal))
                voci.Insert(0, $"HEAD -> {nomeBranch}");
            else
                voci.Add(nomeBranch);
        }

        return voci.Count == 0 ? string.Empty : $"({string.Join(", ", voci)})";
    }

    private void RegistraReflog(string etichetta, string azione)
    {
        _vociReflog.Insert(0, (etichetta, azione));
        _reflogFormattato.Clear();
        for (int i = 0; i < _vociReflog.Count; i++)
        {
            var (et, az) = _vociReflog[i];
            _reflogFormattato.Add($"HEAD@{{{i}}}: {et} {az}");
        }
    }

    private static void AppendDiffFile(
        StringBuilder sb,
        string file,
        IReadOnlyList<string>? prima,
        IReadOnlyList<string>? dopo)
    {
        sb.AppendLine(prima == null ? "--- /dev/null" : $"--- a/{file}");
        sb.AppendLine(dopo == null ? "+++ /dev/null" : $"+++ b/{file}");

        if (prima == null)
        {
            foreach (string r in dopo!)
                sb.Append('+').AppendLine(r);
            return;
        }

        if (dopo == null)
        {
            foreach (string r in prima)
                sb.Append('-').AppendLine(r);
            return;
        }

        int n = prima.Count;
        int m = dopo.Count;
        var lcs = new int[n + 1, m + 1];

        for (int i = n - 1; i >= 0; i--)
        {
            for (int j = m - 1; j >= 0; j--)
            {
                lcs[i, j] = string.Equals(prima[i], dopo[j], StringComparison.Ordinal)
                    ? lcs[i + 1, j + 1] + 1
                    : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        int x = 0;
        int y = 0;
        while (x < n && y < m)
        {
            if (string.Equals(prima[x], dopo[y], StringComparison.Ordinal))
            {
                sb.Append(' ').AppendLine(prima[x]);
                x++;
                y++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                sb.Append('-').AppendLine(prima[x]);
                x++;
            }
            else
            {
                sb.Append('+').AppendLine(dopo[y]);
                y++;
            }
        }

        while (x < n)
        {
            sb.Append('-').AppendLine(prima[x]);
            x++;
        }

        while (y < m)
        {
            sb.Append('+').AppendLine(dopo[y]);
            y++;
        }
    }

    private static bool NormalizzaPercorso(string raw, out string normalizzato)
    {
        normalizzato = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        string p = raw.Trim().Replace('\\', '/');
        while (p.StartsWith("./", StringComparison.Ordinal))
            p = p[2..];

        if (p.Length == 0 || p.StartsWith("/", StringComparison.Ordinal) || p.EndsWith("/", StringComparison.Ordinal))
            return false;

        var segmenti = p.Split('/');
        foreach (string s in segmenti)
        {
            if (s.Length == 0 || s == "." || s == ".." || string.Equals(s, ".git", StringComparison.OrdinalIgnoreCase))
                return false;

            if (s.Any(char.IsControl))
                return false;
        }

        normalizzato = string.Join('/', segmenti);
        return true;
    }

    private static bool NomeBranchValido(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || !string.Equals(nome, nome.Trim(), StringComparison.Ordinal))
            return false;

        if (string.Equals(nome, "HEAD", StringComparison.OrdinalIgnoreCase))
            return false;

        if (nome.StartsWith('-') ||
            nome.StartsWith('/') ||
            nome.EndsWith('/') ||
            nome.StartsWith('.') ||
            nome.EndsWith('.') ||
            nome.EndsWith(".lock", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (nome.Contains("..", StringComparison.Ordinal) ||
            nome.Contains("//", StringComparison.Ordinal) ||
            nome.Contains("@{", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (char c in nome)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c) ||
                c is '~' or '^' or ':' or '?' or '*' or '[' or '\\')
            {
                return false;
            }
        }

        return true;
    }

    private void AggiornaHead(string etichetta)
    {
        if (!HeadStaccato && HeadBranch != null)
            _branch[HeadBranch] = etichetta;
        else
            _headStaccatoCommit = etichetta;
    }

    private void ApplicaIndiceELavoro(
        Dictionary<string, IReadOnlyList<string>> nuovoIndice,
        Dictionary<string, IReadOnlyList<string>> nuovoLavoro)
    {
        _indice.Clear();
        foreach (var (k, v) in nuovoIndice)
            _indice[k] = CopiaLinee(v);

        _lavoro.Clear();
        foreach (var (k, v) in nuovoLavoro)
            _lavoro[k] = CopiaLinee(v);
    }

    private bool VerificaEPermutaAlberi(
        string? daCommit,
        string aCommit,
        bool perMerge,
        out string? errore,
        out Dictionary<string, IReadOnlyList<string>>? nuovoIndice,
        out Dictionary<string, IReadOnlyList<string>>? nuovoLavoro)
    {
        errore = null;
        var headFiles = daCommit != null && _commit.TryGetValue(daCommit, out var h)
            ? h.File
            : AlberoVuoto;
        var targetFiles = _commit[aCommit].File;

        nuovoIndice = new Dictionary<string, IReadOnlyList<string>>(_indice, StringComparer.Ordinal);
        nuovoLavoro = new Dictionary<string, IReadOnlyList<string>>(_lavoro, StringComparer.Ordinal);

        var tuttiFile = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var k in headFiles.Keys) tuttiFile.Add(k);
        foreach (var k in _indice.Keys) tuttiFile.Add(k);
        foreach (var k in _lavoro.Keys) tuttiFile.Add(k);
        foreach (var k in targetFiles.Keys) tuttiFile.Add(k);

        foreach (string f in tuttiFile)
        {
            bool inH = headFiles.TryGetValue(f, out var hLinee);
            bool inI = _indice.TryGetValue(f, out var iLinee);
            bool inL = _lavoro.TryGetValue(f, out var lLinee);
            bool inT = targetFiles.TryGetValue(f, out var tLinee);

            if (!inH && !inI && inL)
            {
                if (inT)
                {
                    errore = string.Format(
                        perMerge ? Strings.Git_Msg_MergeNonTracciati : Strings.Git_Msg_NonTracciatiSovrascrittiSwitch,
                        f);
                    return false;
                }
                continue;
            }

            bool htUguali = inH == inT && (!inH || LineeUguali(hLinee!, tLinee!));
            if (htUguali)
                continue;

            bool hiUguali = inH == inI && (!inH || LineeUguali(hLinee!, iLinee!));
            bool ilUguali = inI == inL && (!inI || LineeUguali(iLinee!, lLinee!));
            bool itUguali = inI == inT && (!inI || LineeUguali(iLinee!, tLinee!));

            if (hiUguali && ilUguali)
            {
                if (inT)
                {
                    nuovoIndice[f] = CopiaLinee(tLinee!);
                    nuovoLavoro[f] = CopiaLinee(tLinee!);
                }
                else
                {
                    nuovoIndice.Remove(f);
                    nuovoLavoro.Remove(f);
                }
                continue;
            }

            if (itUguali && ilUguali)
                continue;

            errore = string.Format(
                perMerge ? Strings.Git_Msg_MergeModificheLocali : Strings.Git_Msg_ModificheSovrascritteSwitch,
                f);
            return false;
        }

        return true;
    }

    private bool VerificaModificheLocaliPerMerge(
        IReadOnlyDictionary<string, IReadOnlyList<string>> baseFiles,
        IReadOnlyDictionary<string, IReadOnlyList<string>> oursFiles,
        IReadOnlyDictionary<string, IReadOnlyList<string>> theirsFiles,
        out string? errore)
    {
        errore = null;
        var tuttiFile = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var k in baseFiles.Keys) tuttiFile.Add(k);
        foreach (var k in oursFiles.Keys) tuttiFile.Add(k);
        foreach (var k in theirsFiles.Keys) tuttiFile.Add(k);
        foreach (var k in _indice.Keys) tuttiFile.Add(k);
        foreach (var k in _lavoro.Keys) tuttiFile.Add(k);

        foreach (string f in tuttiFile)
        {
            bool inB = baseFiles.TryGetValue(f, out var bLinee);
            bool inH = oursFiles.TryGetValue(f, out var hLinee);
            bool inT = theirsFiles.TryGetValue(f, out var tLinee);
            bool inI = _indice.TryGetValue(f, out var iLinee);
            bool inL = _lavoro.TryGetValue(f, out var lLinee);

            if (!inH && !inI && inL)
            {
                if (inT)
                {
                    errore = string.Format(Strings.Git_Msg_MergeNonTracciati, f);
                    return false;
                }
                continue;
            }

            bool hiUguali = inH == inI && (!inH || LineeUguali(hLinee!, iLinee!));
            if (!hiUguali)
            {
                errore = string.Format(Strings.Git_Msg_MergeModificheLocali, f);
                return false;
            }

            bool ilUguali = inI == inL && (!inI || LineeUguali(iLinee!, lLinee!));
            if (!ilUguali)
            {
                bool btUguali = inB == inT && (!inB || LineeUguali(bLinee!, tLinee!));
                if (!btUguali)
                {
                    errore = string.Format(Strings.Git_Msg_MergeModificheLocali, f);
                    return false;
                }
            }
        }

        return true;
    }

    private string? TrovaAntenatoComune(string commitA, string commitB)
    {
        var antenatiA = new HashSet<string>(Raggiungibili(commitA), StringComparer.Ordinal);
        var comuni = new HashSet<string>(
            Raggiungibili(commitB).Where(antenatiA.Contains),
            StringComparer.Ordinal);

        if (comuni.Count == 0)
            return null;

        var antenatiDiAltriComuni = new HashSet<string>(StringComparer.Ordinal);
        foreach (string c in comuni)
        {
            if (!_commit.TryGetValue(c, out var commit))
                continue;

            foreach (string g in commit.Genitori)
            {
                foreach (string ant in Raggiungibili(g))
                    antenatiDiAltriComuni.Add(ant);
            }
        }

        string? migliore = null;
        int ordineMigliore = -1;
        foreach (string c in comuni)
        {
            if (antenatiDiAltriComuni.Contains(c))
                continue;

            int ordine = _ordineCommit.GetValueOrDefault(c, 0);
            if (ordine > ordineMigliore)
            {
                ordineMigliore = ordine;
                migliore = c;
            }
        }

        return migliore;
    }

    private IEnumerable<string> CalcolaModificheCommitMerge(
        string etichettaMerge,
        string commitNostro,
        string commitLoro)
    {
        var fileNostro = _commit[commitNostro].File;
        var fileLoro = _commit[commitLoro].File;

        foreach (string f in _fileConflittoMerge)
        {
            bool inIdx = _indice.TryGetValue(f, out var idxLinee);
            bool inH = fileNostro.TryGetValue(f, out var hLinee);
            bool inT = fileLoro.TryGetValue(f, out var tLinee);

            bool ugualeANostro = inIdx == inH && (!inIdx || LineeUguali(idxLinee!, hLinee!));
            bool ugualeALoro = inIdx == inT && (!inIdx || LineeUguali(idxLinee!, tLinee!));

            if (!ugualeANostro && !ugualeALoro)
                return new[] { etichettaMerge };
        }

        return Array.Empty<string>();
    }

    private static IReadOnlyList<string> EstraiLineeComuni(IReadOnlyList<BloccoFusione> blocchi)
    {
        var righe = new List<string>();
        foreach (var b in blocchi)
        {
            if (b.Comune != null)
                righe.AddRange(b.Comune);
        }
        return Array.AsReadOnly(righe.ToArray());
    }

    private static IReadOnlyList<string> FormattaConflittoInLavoro(
        IReadOnlyList<BloccoFusione> blocchi,
        string etichettaNostro,
        string etichettaLoro)
    {
        var righe = new List<string>();
        foreach (var b in blocchi)
        {
            if (!b.EConflitto)
            {
                righe.AddRange(b.Comune!);
            }
            else
            {
                righe.Add($"<<<<<<< {etichettaNostro}");
                if (b.Nostro != null)
                    righe.AddRange(b.Nostro);
                righe.Add("=======");
                if (b.Loro != null)
                    righe.AddRange(b.Loro);
                righe.Add($">>>>>>> {etichettaLoro}");
            }
        }
        return Array.AsReadOnly(righe.ToArray());
    }

    private static Dictionary<string, IReadOnlyList<string>> CopiaDizionario(
        IReadOnlyDictionary<string, IReadOnlyList<string>> sorgente)
    {
        var copia = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var (k, v) in sorgente)
            copia[k] = CopiaLinee(v);
        return copia;
    }

    private static IReadOnlyList<string> CopiaLinee(IReadOnlyList<string> righe) =>
        Array.AsReadOnly(righe.ToArray());

    private static bool LineeUguali(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (ReferenceEquals(a, b))
            return true;
        if (a.Count != b.Count)
            return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (!string.Equals(a[i], b[i], StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    private static bool AlberiUguali(
        IReadOnlyDictionary<string, IReadOnlyList<string>> a,
        IReadOnlyDictionary<string, IReadOnlyList<string>> b)
    {
        if (a.Count != b.Count)
            return false;

        foreach (var (k, righeA) in a)
        {
            if (!b.TryGetValue(k, out var righeB) || !LineeUguali(righeA, righeB))
                return false;
        }
        return true;
    }
}
