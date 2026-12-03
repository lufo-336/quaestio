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
    private readonly Dictionary<string, object> _fileInConflitto = new(StringComparer.Ordinal);
    private readonly List<(string Etichetta, string Azione)> _vociReflog = new();
    private readonly List<string> _reflogFormattato = new();

    private string? _headStaccatoCommit;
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

    /// <summary>Eventuale operazione multi-passo in corso (merge, rebase, cherry-pick).</summary>
    public OperazioneGit Operazione { get; private set; }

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

    /// <summary>
    /// Helper interno per i test: registra un commit sintetico su un branch senza anticipare i comandi dello stage 2.
    /// </summary>
    internal string AggiungiCommitSuBranchPerTest(
        string branch,
        string messaggio,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? file = null,
        params string[] genitori)
    {
        string etichetta = $"C{_prossimoNumeroCommit++}";
        var istantanea = file ?? AlberoVuoto;
        var commit = new CommitSim(
            etichetta,
            messaggio,
            genitori,
            new Dictionary<string, IReadOnlyList<string>>(istantanea, StringComparer.Ordinal),
            new[] { etichetta });

        _commit[etichetta] = commit;
        _ordineCommit[etichetta] = _prossimoOrdine++;
        _branch[branch] = etichetta;
        return etichetta;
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

        if (!HeadStaccato && HeadBranch != null)
            _branch[HeadBranch] = etichetta;
        else
            _headStaccatoCommit = etichetta;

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
