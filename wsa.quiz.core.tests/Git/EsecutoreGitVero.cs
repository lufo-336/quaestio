using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Services.Git;

namespace Wsa.Quiz.Core.Tests.Git;

/// <summary>
/// Helper di test che esegue comandi in parallelo su <see cref="RepoSimulato"/> e su <c>git</c> vero
/// in un repository temporaneo isolato, verificando che esiti e stati coincidano.
/// </summary>
public sealed class EsecutoreGitVero : IDisposable
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly HashSet<string> ComandiSolaLettura = new(StringComparer.Ordinal)
    {
        "log",
        "status",
        "reflog",
        "diff"
    };

    private static readonly Regex RegexEtichettaMessaggio = new(@"^(C\d+)(?=\s|$)", RegexOptions.Compiled);
    private static readonly Regex RegexPrefissoEtichetta = new(@"^(C\d+)", RegexOptions.Compiled);

    private readonly RepoSimulato _sim = new();
    private readonly DirectoryInfo _dir;
    private readonly DirectoryInfo _dirConfig;
    private readonly string _globalConfig;
    private readonly Dictionary<string, string> _etichettaToSha = new(StringComparer.Ordinal);
    private bool _disposed;

    public EsecutoreGitVero()
    {
        _dir = Directory.CreateTempSubdirectory("quaestio-gitvero-");
        _dirConfig = Directory.CreateTempSubdirectory("quaestio-gitconfig-");
        _globalConfig = Path.Combine(_dirConfig.FullName, "empty.gitconfig");
        File.WriteAllText(_globalConfig, string.Empty, Utf8NoBom);

        EseguiGitObbligatorio(["init", "-q", "-b", "main"], "init");
        EseguiGitObbligatorio(["config", "user.name", "Test"], "config user.name");
        EseguiGitObbligatorio(["config", "user.email", "test@example.invalid"], "config user.email");
        EseguiGitObbligatorio(["config", "commit.gpgsign", "false"], "config commit.gpgsign");
    }

    public RepoSimulato Simulatore => _sim;

    public void EseguiSequenza(IEnumerable<string> righe, bool verificaOgniRiga)
    {
        int indice = 0;
        string ultimaRiga = string.Empty;

        foreach (string riga in righe)
        {
            indice++;
            ultimaRiga = riga;
            EseguiRiga(riga, indice);
            if (verificaOgniRiga)
                VerificaStato(indice, riga);
        }

        if (!verificaOgniRiga && indice > 0)
            VerificaStato(indice, ultimaRiga);
    }

    public void EseguiRiga(string riga, int numeroRiga = 1)
    {
        var cmd = ParserComandiGit.Analizza(riga, out _);
        if (cmd == null)
        {
            var esitoInvalido = _sim.Esegui(riga);
            Assert.False(esitoInvalido.Ok, $"Riga {numeroRiga} ('{riga}'): il parser ha rifiutato ma il simulatore ha accettato.");
            return;
        }

        if (cmd.EComandoFinto)
        {
            var esitoFinto = _sim.Esegui(riga);
            Assert.True(esitoFinto.Ok, $"Riga {numeroRiga} ('{riga}'): comando finto rifiutato dal simulatore ({esitoFinto.Messaggio}).");
            SincronizzaLavoroConDisco();
            return;
        }

        if (ComandiSolaLettura.Contains(cmd.Verbo))
        {
            _sim.Esegui(riga);
            return;
        }

        // Traduce eventuali riferimenti espliciti C<n> negli argomenti prima che il simulatore cambi stato.
        var argomentiTradotti = TraduciArgomentiPerGit(cmd);

        var esitoSim = _sim.Esegui(riga);
        var gitArgs = CostruisciArgomentiGit(cmd, argomentiTradotti, esitoSim);
        var resGit = EseguiProcessoGit(gitArgs);

        var conflittiGit = LeggiFileInConflittoGit();
        bool gitInConflitto = conflittiGit.Count > 0;
        bool simInConflitto = _sim.Operazione != OperazioneGit.Nessuna || _sim.FileInConflitto.Count > 0;
        bool accordoConflitto = esitoSim.Ok &&
                                resGit.ExitCode != 0 &&
                                gitInConflitto &&
                                simInConflitto &&
                                cmd.Verbo is "merge" or "rebase" or "cherry-pick" or "revert";

        if (esitoSim.Ok && resGit.ExitCode != 0 && !accordoConflitto)
        {
            Assert.Fail(
                $"Riga {numeroRiga} ('{riga}'): il simulatore ha accettato ({esitoSim.Messaggio}) " +
                $"ma git ha fallito (exit {resGit.ExitCode}):\nSTDOUT: {resGit.Stdout.Trim()}\nSTDERR: {resGit.Stderr.Trim()}");
        }

        if (!esitoSim.Ok && resGit.ExitCode == 0)
        {
            Assert.Fail(
                $"Riga {numeroRiga} ('{riga}'): il simulatore ha rifiutato ({esitoSim.Messaggio}) " +
                $"ma git ha avuto successo:\nSTDOUT: {resGit.Stdout.Trim()}");
        }

        if (resGit.ExitCode == 0 && esitoSim.Ok)
            AggiornaMappaCommit();
    }

    public void VerificaStato(int numeroRiga, string riga)
    {
        string contesto = $"Riga {numeroRiga} ('{riga}')";

        // 1. Insieme dei branch
        var gitBranches = LeggiBranchGit();
        var simBranches = _sim.Branch.Keys.ToHashSet(StringComparer.Ordinal);
        if (!simBranches.SetEquals(gitBranches))
        {
            Assert.Fail(
                $"{contesto}: insieme dei branch diverso.\n" +
                $"Sim: [{string.Join(", ", simBranches.OrderBy(x => x, StringComparer.Ordinal))}]\n" +
                $"Git: [{string.Join(", ", gitBranches.OrderBy(x => x, StringComparer.Ordinal))}]");
        }

        // 2. HEAD (branch corrente o HEAD staccato)
        var (gitStaccato, gitHeadBranch) = LeggiHeadGit();
        if (_sim.HeadStaccato != gitStaccato)
        {
            Assert.Fail(
                $"{contesto}: stato HEAD staccato diverso (Sim={_sim.HeadStaccato}, Git={gitStaccato}).");
        }

        if (!_sim.HeadStaccato && !string.Equals(_sim.HeadBranch, gitHeadBranch, StringComparison.Ordinal))
        {
            Assert.Fail(
                $"{contesto}: branch corrente diverso (Sim='{_sim.HeadBranch}', Git='{gitHeadBranch}').");
        }

        // 3. Stato dei file (esclusi puliti)
        var gitStati = LeggiStatoFileGit();
        var simStati = CalcolaStatoFileSimulatore();
        var tuttiFileStato = simStati.Keys.Union(gitStati.Keys, StringComparer.Ordinal)
            .OrderBy(f => f, StringComparer.Ordinal);

        foreach (string f in tuttiFileStato)
        {
            bool inSim = simStati.TryGetValue(f, out var stSim);
            bool inGit = gitStati.TryGetValue(f, out var stGit);
            if (inSim != inGit || stSim != stGit)
            {
                Assert.Fail(
                    $"{contesto}: stato diverso per '{f}' " +
                    $"(Sim={(inSim ? stSim.ToString() : "Pulito")}, Git={(inGit ? stGit.ToString() : "Pulito")}).");
            }
        }

        // 4. File in conflitto (letto prima dei contenuti per normalizzare i marcatori)
        var gitConflitti = LeggiFileInConflittoGit();
        var simConflitti = _sim.FileInConflitto.Keys.ToHashSet(StringComparer.Ordinal);
        if (!simConflitti.SetEquals(gitConflitti))
        {
            Assert.Fail(
                $"{contesto}: file in conflitto diversi.\n" +
                $"Sim: [{string.Join(", ", simConflitti.OrderBy(x => x, StringComparer.Ordinal))}]\n" +
                $"Git: [{string.Join(", ", gitConflitti.OrderBy(x => x, StringComparer.Ordinal))}]");
        }

        // 5. Contenuto di ogni file nella cartella di lavoro
        var fileDisco = LeggiFileSuDisco();
        if (fileDisco.Count != _sim.Lavoro.Count || !fileDisco.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(_sim.Lavoro.Keys))
        {
            Assert.Fail(
                $"{contesto}: insieme dei file nella cartella di lavoro diverso.\n" +
                $"Sim: [{string.Join(", ", _sim.Lavoro.Keys.OrderBy(x => x, StringComparer.Ordinal))}]\n" +
                $"Git: [{string.Join(", ", fileDisco.Keys.OrderBy(x => x, StringComparer.Ordinal))}]");
        }

        foreach (var (nomeFile, righeSim) in _sim.Lavoro.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            string testoSim = FormattaRighe(righeSim);
            string testoGit = fileDisco[nomeFile].Replace("\r\n", "\n");

            if (simConflitti.Contains(nomeFile) || gitConflitti.Contains(nomeFile))
            {
                testoSim = NormalizzaMarcatoriConflitto(testoSim);
                testoGit = NormalizzaMarcatoriConflitto(testoGit);
            }

            if (!string.Equals(testoSim, testoGit, StringComparison.Ordinal))
            {
                Assert.Fail(
                    $"{contesto}: contenuto diverso in '{nomeFile}'.\n" +
                    $"--- Sim ---\n{testoSim}--- Git ---\n{testoGit}");
            }
        }

        // 6. Storia strutturale e punta di ogni branch
        foreach (string branch in _sim.Branch.Keys.OrderBy(b => b, StringComparer.Ordinal))
        {
            string refSpec = $"refs/heads/{branch}";
            string simTip = _sim.Branch[branch];

            int simCount = _sim.Raggiungibili(branch).Count;
            int gitCount = int.Parse(
                EseguiGitObbligatorio(["rev-list", "--count", refSpec], $"rev-list --count {branch}").Stdout.Trim(),
                CultureInfo.InvariantCulture);
            if (simCount != gitCount)
            {
                Assert.Fail(
                    $"{contesto}: numero commit raggiungibili diverso su '{branch}' (Sim={simCount}, Git={gitCount}).");
            }

            int simMergeCount = _sim.Raggiungibili(branch).Count(id => _sim.Commit[id].Genitori.Count > 1);
            int gitMergeCount = int.Parse(
                EseguiGitObbligatorio(["rev-list", "--min-parents=2", "--count", refSpec], $"rev-list --min-parents=2 {branch}").Stdout.Trim(),
                CultureInfo.InvariantCulture);
            if (simMergeCount != gitMergeCount)
            {
                Assert.Fail(
                    $"{contesto}: linearità / numero di merge diverso su '{branch}' (Sim={simMergeCount}, Git={gitMergeCount}).");
            }

            var simAlbero = _sim.Commit[simTip].File;
            var gitFileAlbero = LeggiFileAlberoBranchGit(refSpec);
            if (!gitFileAlbero.SetEquals(simAlbero.Keys))
            {
                Assert.Fail(
                    $"{contesto}: file nel commit di punta di '{branch}' diversi.\n" +
                    $"Sim: [{string.Join(", ", simAlbero.Keys.OrderBy(x => x, StringComparer.Ordinal))}]\n" +
                    $"Git: [{string.Join(", ", gitFileAlbero.OrderBy(x => x, StringComparer.Ordinal))}]");
            }

            foreach (var (nomeFile, righeCommit) in simAlbero.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                string testoCommitSim = FormattaRighe(righeCommit);
                string testoCommitGit = EseguiGitObbligatorio(["show", $"{refSpec}:{nomeFile}"], $"show {branch}:{nomeFile}")
                    .Stdout.Replace("\r\n", "\n");
                if (!string.Equals(testoCommitSim, testoCommitGit, StringComparison.Ordinal))
                {
                    Assert.Fail(
                        $"{contesto}: contenuto di '{nomeFile}' nel commit di punta di '{branch}' diverso.\n" +
                        $"--- Sim ---\n{testoCommitSim}--- Git ---\n{testoCommitGit}");
                }
            }

            string msgTipGit = EseguiGitObbligatorio(["log", "-1", "--format=%s", refSpec], $"log -1 {branch}")
                .Stdout.TrimEnd('\r', '\n');
            var matchMsg = RegexEtichettaMessaggio.Match(msgTipGit);
            if (matchMsg.Success)
            {
                string etichettaGit = matchMsg.Groups[1].Value;
                string simSenzaPrimi = simTip.Replace("\u2032", string.Empty, StringComparison.Ordinal)
                    .Replace("\u2033", string.Empty, StringComparison.Ordinal);
                var matchSim = RegexPrefissoEtichetta.Match(simTip);
                if (!simSenzaPrimi.StartsWith(etichettaGit, StringComparison.Ordinal) ||
                    !matchSim.Success ||
                    !string.Equals(matchSim.Groups[1].Value, etichettaGit, StringComparison.Ordinal))
                {
                    Assert.Fail(
                        $"{contesto}: etichetta del commit di punta su '{branch}' diversa " +
                        $"(Sim='{simTip}', Git messaggio='{msgTipGit}').");
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        EliminaCartella(_dir);
        EliminaCartella(_dirConfig);
    }

    private List<string> TraduciArgomentiPerGit(ComandoGit cmd)
    {
        var tradotti = new List<string>(cmd.Argomenti.Count);
        bool puoAvereRefCommit = cmd.Verbo switch
        {
            "checkout" => !cmd.Opzioni.Contains("-b", StringComparer.Ordinal),
            "switch" => cmd.Opzioni.Contains("--detach", StringComparer.Ordinal),
            "reset" or "revert" or "cherry-pick" or "rebase" or "merge" => true,
            "branch" => !cmd.Opzioni.Contains("-d", StringComparer.Ordinal) &&
                        !cmd.Opzioni.Contains("-D", StringComparer.Ordinal),
            _ => false
        };

        for (int i = 0; i < cmd.Argomenti.Count; i++)
        {
            string arg = cmd.Argomenti[i];
            bool traduciQuesto = puoAvereRefCommit && (cmd.Verbo != "branch" || i == 1);
            tradotti.Add(traduciQuesto ? TraduciRiferimentoCommit(arg) : arg);
        }

        return tradotti;
    }

    private string TraduciRiferimentoCommit(string arg)
    {
        if (string.IsNullOrEmpty(arg) ||
            arg.StartsWith("HEAD", StringComparison.Ordinal) ||
            _sim.Branch.ContainsKey(arg))
        {
            return arg;
        }

        int pos = arg.IndexOfAny(['~', '^']);
        string baseParte = pos < 0 ? arg : arg[..pos];
        string suffisso = pos < 0 ? string.Empty : arg[pos..];

        return _etichettaToSha.TryGetValue(baseParte, out var sha)
            ? sha + suffisso
            : arg;
    }

    private List<string> CostruisciArgomentiGit(
        ComandoGit cmd,
        List<string> argomentiTradotti,
        EsitoComando esitoSim)
    {
        var args = new List<string> { cmd.Verbo };

        if (cmd.Verbo is "commit" or "merge" && cmd.Opzioni.Contains("-m", StringComparer.Ordinal))
        {
            foreach (string opz in cmd.Opzioni)
            {
                if (!string.Equals(opz, "-m", StringComparison.Ordinal))
                    args.Add(opz);
            }

            args.Add("-m");
            if (argomentiTradotti.Count > 0)
            {
                string msg = esitoSim.Ok && _sim.HeadCommit != null
                    ? $"{_sim.HeadCommit} {argomentiTradotti[0]}"
                    : argomentiTradotti[0];
                args.Add(msg);
            }

            for (int i = 1; i < argomentiTradotti.Count; i++)
                args.Add(argomentiTradotti[i]);

            return args;
        }

        args.AddRange(cmd.Opzioni);
        args.AddRange(argomentiTradotti);
        return args;
    }

    private void AggiornaMappaCommit()
    {
        if (_sim.HeadCommit == null)
            return;

        var res = EseguiProcessoGit(["rev-list", "--first-parent", "HEAD"]);
        if (res.ExitCode != 0)
            return;

        string[] shas = res.Stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToArray();

        string? curr = _sim.HeadCommit;
        int idx = 0;
        while (curr != null && idx < shas.Length)
        {
            if (!_etichettaToSha.ContainsKey(curr))
                _etichettaToSha[curr] = shas[idx];

            curr = _sim.Commit.TryGetValue(curr, out var c) && c.Genitori.Count > 0
                ? c.Genitori[0]
                : null;
            idx++;
        }
    }

    private void SincronizzaLavoroConDisco()
    {
        foreach (string fullPath in Directory.EnumerateFiles(_dir.FullName, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(_dir.FullName, fullPath).Replace('\\', '/');
            if (rel == ".git" || rel.StartsWith(".git/", StringComparison.Ordinal))
                continue;

            if (!_sim.Lavoro.ContainsKey(rel))
                File.Delete(fullPath);
        }

        foreach (var (rel, righe) in _sim.Lavoro)
        {
            string dest = Path.Combine(_dir.FullName, rel.Replace('/', Path.DirectorySeparatorChar));
            string? parent = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);

            File.WriteAllText(dest, FormattaRighe(righe), Utf8NoBom);
        }
    }

    private HashSet<string> LeggiBranchGit()
    {
        var res = EseguiGitObbligatorio(["for-each-ref", "--format=%(refname:short)", "refs/heads"], "for-each-ref");
        return res.Stdout
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.TrimEnd('\r'))
            .Where(s => s.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
    }

    private (bool Staccato, string? Branch) LeggiHeadGit()
    {
        var res = EseguiProcessoGit(["symbolic-ref", "-q", "--short", "HEAD"]);
        if (res.ExitCode != 0)
            return (true, null);

        return (false, res.Stdout.Trim());
    }

    private Dictionary<string, StatoFileGit> LeggiStatoFileGit()
    {
        var res = EseguiGitObbligatorio(
            ["-c", "status.renames=false", "-c", "core.quotePath=false", "status", "--porcelain=v1", "--untracked-files=all"],
            "status --porcelain");

        var stati = new Dictionary<string, StatoFileGit>(StringComparer.Ordinal);
        foreach (string rawLine in res.Stdout.Split('\n'))
        {
            string line = rawLine.TrimEnd('\r');
            if (line.Length < 4)
                continue;

            char x = line[0];
            char y = line[1];
            string path = line[3..];
            if (x == '!' && y == '!')
                continue;

            StatoFileGit stato;
            if (x == 'U' || y == 'U' || (x == 'D' && y == 'D') || (x == 'A' && y == 'A'))
                stato = StatoFileGit.InConflitto;
            else if (x == '?' && y == '?')
                stato = StatoFileGit.NonTracciato;
            else if (x != ' ' && y != ' ')
                stato = StatoFileGit.ModificatoEInStaging;
            else if (x != ' ')
                stato = StatoFileGit.InStaging;
            else if (y != ' ')
                stato = StatoFileGit.Modificato;
            else
                continue;

            if (stati.TryGetValue(path, out var precedente) &&
                ((precedente == StatoFileGit.InStaging && stato == StatoFileGit.NonTracciato) ||
                 (precedente == StatoFileGit.NonTracciato && stato == StatoFileGit.InStaging)))
            {
                stati[path] = StatoFileGit.ModificatoEInStaging;
            }
            else
            {
                stati[path] = stato;
            }
        }

        return stati;
    }

    private Dictionary<string, StatoFileGit> CalcolaStatoFileSimulatore()
    {
        var candidati = new HashSet<string>(StringComparer.Ordinal);
        foreach (string k in _sim.Lavoro.Keys) candidati.Add(k);
        foreach (string k in _sim.Indice.Keys) candidati.Add(k);
        foreach (string k in _sim.FileInConflitto.Keys) candidati.Add(k);
        if (_sim.HeadCommit != null && _sim.Commit.TryGetValue(_sim.HeadCommit, out var head))
        {
            foreach (string k in head.File.Keys) candidati.Add(k);
        }

        var stati = new Dictionary<string, StatoFileGit>(StringComparer.Ordinal);
        foreach (string f in candidati)
        {
            var st = _sim.StatoFile(f);
            if (st != StatoFileGit.Pulito)
                stati[f] = st;
        }

        return stati;
    }

    private HashSet<string> LeggiFileInConflittoGit()
    {
        var res = EseguiProcessoGit(["-c", "core.quotePath=false", "diff", "--name-only", "--diff-filter=U"]);
        if (res.ExitCode != 0)
            return new HashSet<string>(StringComparer.Ordinal);

        return res.Stdout
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.TrimEnd('\r'))
            .Where(s => s.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
    }

    private Dictionary<string, string> LeggiFileSuDisco()
    {
        var file = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string fullPath in Directory.EnumerateFiles(_dir.FullName, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(_dir.FullName, fullPath).Replace('\\', '/');
            if (rel == ".git" || rel.StartsWith(".git/", StringComparison.Ordinal))
                continue;

            file[rel] = File.ReadAllText(fullPath, Encoding.UTF8);
        }

        return file;
    }

    private HashSet<string> LeggiFileAlberoBranchGit(string refSpec)
    {
        var res = EseguiGitObbligatorio(
            ["-c", "core.quotePath=false", "ls-tree", "-r", "--name-only", refSpec],
            $"ls-tree {refSpec}");

        return res.Stdout
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.TrimEnd('\r'))
            .Where(s => s.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static string FormattaRighe(IReadOnlyList<string> righe) =>
        righe.Count == 0 ? string.Empty : string.Join("\n", righe) + "\n";

    private static string NormalizzaMarcatoriConflitto(string testo)
    {
        string[] righe = testo.Split('\n');
        for (int i = 0; i < righe.Length; i++)
        {
            if (righe[i].StartsWith("<<<<<<<", StringComparison.Ordinal))
                righe[i] = "<<<<<<<";
            else if (righe[i].StartsWith(">>>>>>>", StringComparison.Ordinal))
                righe[i] = ">>>>>>>";
        }

        return string.Join("\n", righe);
    }

    private (int ExitCode, string Stdout, string Stderr) EseguiGitObbligatorio(IEnumerable<string> args, string etichetta)
    {
        var res = EseguiProcessoGit(args);
        if (res.ExitCode != 0)
        {
            Assert.Fail(
                $"Comando git '{etichetta}' fallito (exit {res.ExitCode}):\nSTDOUT: {res.Stdout.Trim()}\nSTDERR: {res.Stderr.Trim()}");
        }

        return res;
    }

    private (int ExitCode, string Stdout, string Stderr) EseguiProcessoGit(IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "git",
            WorkingDirectory = _dir.FullName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        psi.Environment["GIT_CONFIG_GLOBAL"] = _globalConfig;
        psi.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        psi.Environment["GIT_EDITOR"] = "true";
        psi.Environment["LC_ALL"] = "C";
        psi.Environment["GIT_TERMINAL_PROMPT"] = "0";

        foreach (string arg in args)
            psi.ArgumentList.Add(arg);

        Process? proc;
        try
        {
            proc = Process.Start(psi);
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException)
        {
            Assert.Fail("git non trovato nel PATH: il confronto con git vero richiede git installato (escludibile con --filter \"Categoria!=GitVero\")");
            return (-1, string.Empty, string.Empty);
        }

        if (proc == null)
        {
            Assert.Fail("git non trovato nel PATH: il confronto con git vero richiede git installato (escludibile con --filter \"Categoria!=GitVero\")");
            return (-1, string.Empty, string.Empty);
        }

        using (proc)
        {
            var outTask = proc.StandardOutput.ReadToEndAsync();
            var errTask = proc.StandardError.ReadToEndAsync();
            proc.WaitForExit();
            return (proc.ExitCode, outTask.GetAwaiter().GetResult(), errTask.GetAwaiter().GetResult());
        }
    }

    private static void EliminaCartella(DirectoryInfo dir)
    {
        try
        {
            if (!dir.Exists)
                return;

            var opzioni = new EnumerationOptions
            {
                AttributesToSkip = 0,
                RecurseSubdirectories = true
            };

            foreach (string file in Directory.EnumerateFiles(dir.FullName, "*", opzioni))
            {
                try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
            }

            dir.Delete(recursive: true);
        }
        catch
        {
            // Pulizia best-effort in Dispose.
        }
    }
}
