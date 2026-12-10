using System.Text.Json;
using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.Core.Services.Git;

/// <summary>
/// Caricamento, verifica, sblocco e regole di esecuzione per i livelli del Laboratorio di git.
/// </summary>
public static class GitLabService
{
    /// <summary>Identificativo del tema e sottocartella dentro <c>laboratorio/</c>.</summary>
    public const string IdTema = "git";

    private static readonly HashSet<string> FormeComandiValide = new(StringComparer.Ordinal)
    {
        "crea",
        "modifica",
        "elimina",
        "risolvi",
        "status",
        "add",
        "commit",
        "commit -m",
        "commit --amend",
        "log",
        "diff",
        "branch",
        "branch -d",
        "branch -D",
        "switch",
        "switch -c",
        "switch --detach",
        "checkout",
        "checkout -b",
        "merge",
        "merge --abort",
        "restore",
        "restore --staged",
        "revert",
        "reset",
        "reset --soft",
        "reset --mixed",
        "reset --hard",
        "reflog",
        "rebase",
        "rebase --continue",
        "rebase --skip",
        "rebase --abort",
        "cherry-pick",
        "cherry-pick --continue",
        "cherry-pick --abort"
    };

    /// <summary>
    /// Carica tutti i livelli validi da <c>laboratorio/git/</c> (escluso <c>stage.json</c>),
    /// scartando senza eccezioni file rotti, duplicati o respinti da <see cref="Verifica"/>,
    /// e sovrapponendo l'eventuale traduzione per <paramref name="lingua"/>.
    /// </summary>
    public static List<LivelloGit> CaricaLivelli(IFonteDati fonte, string lingua = Lingue.Base)
    {
        var risultato = new List<LivelloGit>();
        if (fonte == null) return risultato;

        var idVisti = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in fonte.ElencaJson($"laboratorio/{IdTema}").OrderBy(f => f, StringComparer.Ordinal))
        {
            if (string.Equals(Path.GetFileName(file), "stage.json", StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                string json = fonte.LeggiTesto(file);
                var livello = JsonSerializer.Deserialize<LivelloGit>(json, StorageService.OpzioniLettura);
                if (livello == null || Verifica(livello).Count > 0)
                {
                    Console.Error.WriteLine($"[ATTENZIONE] Livello git non valido in '{file}', scartato.");
                    continue;
                }

                if (!idVisti.Add(livello.Id))
                {
                    Console.Error.WriteLine($"[ATTENZIONE] Id livello git duplicato '{livello.Id}' in '{file}', scartato.");
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(lingua) && lingua != Lingue.Base)
                    ApplicaTraduzioneLivello(fonte, livello, file, lingua);

                risultato.Add(livello);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ATTENZIONE] Impossibile leggere '{file}': {ex.Message}");
            }
        }

        return risultato;
    }

    /// <summary>
    /// Carica gli stage ordinati da <c>laboratorio/git/stage.json</c>,
    /// applicando l'eventuale traduzione per <paramref name="lingua"/>.
    /// Restituisce una lista vuota se il file manca o non è leggibile.
    /// </summary>
    public static List<StageGit> CaricaStage(IFonteDati fonte, string lingua = Lingue.Base)
    {
        if (fonte == null) return new();

        string percorso = $"laboratorio/{IdTema}/stage.json";
        if (!fonte.Esiste(percorso))
            return new();

        List<StageGit>? grezzi;
        try
        {
            string json = fonte.LeggiTesto(percorso);
            grezzi = JsonSerializer.Deserialize<List<StageGit>>(json, StorageService.OpzioniLettura);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[ATTENZIONE] Impossibile leggere '{percorso}': {ex.Message}");
            return new();
        }

        if (grezzi == null || grezzi.Count == 0)
            return new();

        var risultato = grezzi
            .Where(s => s != null && !string.IsNullOrWhiteSpace(s.Id) && !string.IsNullOrWhiteSpace(s.Nome))
            .OrderBy(s => s.Ordine)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();

        if (!string.IsNullOrWhiteSpace(lingua) && lingua != Lingue.Base)
            ApplicaTraduzioneStage(fonte, risultato, lingua);

        return risultato;
    }

    /// <summary>
    /// Verifica struttura, coerenza e risolvibilità di <paramref name="livello"/> (spec §6.2.2).
    /// Restituisce una lista vuota se il livello è valido.
    /// </summary>
    public static List<string> Verifica(LivelloGit? livello)
    {
        var errori = new List<string>();
        if (livello == null)
        {
            errori.Add(Strings.Git_Val_LivelloNullo);
            return errori;
        }

        string idLabel = string.IsNullOrWhiteSpace(livello.Id) ? "(senza id)" : livello.Id.Trim();

        if (string.IsNullOrWhiteSpace(livello.Id))
            errori.Add(string.Format(Strings.Git_Val_IdMancante, idLabel));
        else if (!ValidatoreImportSchede.IdValido(livello.Id))
            errori.Add(string.Format(Strings.Git_Val_IdNonValido, idLabel));

        if (string.IsNullOrWhiteSpace(livello.Stage))
            errori.Add(string.Format(Strings.Git_Val_StageMancante, idLabel));

        if (livello.Ordine < 1)
            errori.Add(string.Format(Strings.Git_Val_OrdineNonValido, idLabel, livello.Ordine));

        if (string.IsNullOrWhiteSpace(livello.Titolo))
            errori.Add(string.Format(Strings.Git_Val_TitoloMancante, idLabel));

        if (string.IsNullOrWhiteSpace(livello.Spiegazione))
            errori.Add(string.Format(Strings.Git_Val_SpiegazioneMancante, idLabel));

        if (livello.ComandiAmmessi == null || livello.ComandiAmmessi.Count == 0)
        {
            errori.Add(string.Format(Strings.Git_Val_ComandiAmmessiMancanti, idLabel));
        }
        else
        {
            foreach (string forma in livello.ComandiAmmessi)
            {
                if (string.IsNullOrWhiteSpace(forma) || !FormeComandiValide.Contains(forma))
                    errori.Add(string.Format(Strings.Git_Val_ComandoAmmessoNonValido, idLabel, forma ?? string.Empty));
            }
        }

        bool condizioniValide = true;
        if (livello.Condizioni == null || livello.Condizioni.Count == 0)
        {
            errori.Add(string.Format(Strings.Git_Val_CondizioniMancanti, idLabel));
            condizioniValide = false;
        }
        else
        {
            foreach (var cond in livello.Condizioni)
            {
                string? errCond = ValutatoreCondizioni.Verifica(cond);
                if (errCond != null)
                {
                    errori.Add($"{idLabel}: {errCond}");
                    condizioniValide = false;
                }
            }
        }

        if (livello.Soluzione == null || livello.Soluzione.Count == 0)
            errori.Add(string.Format(Strings.Git_Val_SoluzioneMancante, idLabel));

        var repo = new RepoSimulato();
        bool prepOk = true;
        if (livello.Preparazione != null)
        {
            for (int i = 0; i < livello.Preparazione.Count; i++)
            {
                string cmd = livello.Preparazione[i] ?? string.Empty;
                var esito = repo.Esegui(cmd);
                if (!esito.Ok)
                {
                    errori.Add(string.Format(Strings.Git_Val_PreparazioneErrore, idLabel, i + 1, cmd, esito.Messaggio));
                    prepOk = false;
                    break;
                }
            }
        }

        if (prepOk && condizioniValide)
        {
            bool tutteVereAllInizio = livello.Condizioni!.All(c => ValutatoreCondizioni.Vera(repo, c));
            if (tutteVereAllInizio)
                errori.Add(string.Format(Strings.Git_Val_GiaRisolto, idLabel));
        }

        if (prepOk && livello.Soluzione != null && livello.Soluzione.Count > 0)
        {
            bool solOk = true;
            for (int i = 0; i < livello.Soluzione.Count; i++)
            {
                string cmd = livello.Soluzione[i] ?? string.Empty;
                if (!Ammesso(livello, cmd))
                {
                    errori.Add(string.Format(Strings.Git_Val_SoluzioneFuoriAmmessi, idLabel, i + 1, cmd));
                    solOk = false;
                }

                var esito = repo.Esegui(cmd);
                if (!esito.Ok)
                {
                    errori.Add(string.Format(Strings.Git_Val_SoluzioneErrore, idLabel, i + 1, cmd, esito.Messaggio));
                    solOk = false;
                    break;
                }
            }

            if (solOk && condizioniValide)
            {
                foreach (var cond in livello.Condizioni!)
                {
                    if (!ValutatoreCondizioni.Vera(repo, cond))
                    {
                        errori.Add(string.Format(
                            Strings.Git_Val_SoluzioneCondizioneFalsa,
                            idLabel,
                            ValutatoreCondizioni.Testo(cond)));
                    }
                }
            }
        }

        return errori;
    }

    /// <summary>
    /// Crea un repository ed esegue <see cref="LivelloGit.Preparazione"/> senza applicare il filtro
    /// <see cref="LivelloGit.ComandiAmmessi"/>.
    /// </summary>
    public static RepoSimulato StatoIniziale(LivelloGit? livello)
    {
        var repo = new RepoSimulato();
        if (livello?.Preparazione == null)
            return repo;

        foreach (string cmd in livello.Preparazione)
            repo.Esegui(cmd);

        return repo;
    }

    /// <summary>
    /// True se <paramref name="riga"/> è sintatticamente valida e la sua forma canonica
    /// compare in <see cref="LivelloGit.ComandiAmmessi"/>.
    /// </summary>
    public static bool Ammesso(LivelloGit? livello, string? riga)
    {
        if (livello?.ComandiAmmessi == null || livello.ComandiAmmessi.Count == 0)
            return false;

        var cmd = ParserComandiGit.Analizza(riga);
        if (cmd == null)
            return false;

        return livello.ComandiAmmessi.Contains(cmd.Forma, StringComparer.Ordinal);
    }

    /// <summary>
    /// Regola di sblocco (spec §5.1): i livelli già completati restano giocabili;
    /// nello stage i livelli si aprono in ordine; lo stage successivo si apre solo quando
    /// tutti i livelli degli stage precedenti sono completati.
    /// </summary>
    public static bool Sbloccato(
        LivelloGit? livello,
        ProgressoGit? progresso,
        IReadOnlyList<LivelloGit>? tutti,
        IReadOnlyList<StageGit>? stage)
    {
        if (livello == null || string.IsNullOrWhiteSpace(livello.Id))
            return false;

        var completati = progresso?.Completati;
        if (completati != null && completati.ContainsKey(livello.Id))
            return true;

        if (stage == null || stage.Count == 0 || tutti == null)
            return false;

        var stageOrdinati = stage
            .Where(s => s != null && !string.IsNullOrWhiteSpace(s.Id))
            .OrderBy(s => s.Ordine)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();

        int idxStage = stageOrdinati.FindIndex(s => string.Equals(s.Id, livello.Stage, StringComparison.Ordinal));
        if (idxStage < 0)
            return false;

        for (int i = 0; i < idxStage; i++)
        {
            string stagePrecId = stageOrdinati[i].Id;
            foreach (var l in tutti)
            {
                if (l != null &&
                    string.Equals(l.Stage, stagePrecId, StringComparison.Ordinal) &&
                    (completati == null || !completati.ContainsKey(l.Id)))
                {
                    return false;
                }
            }
        }

        var livelliStage = tutti
            .Where(l => l != null && string.Equals(l.Stage, livello.Stage, StringComparison.Ordinal))
            .OrderBy(l => l.Ordine)
            .ThenBy(l => l.Id, StringComparer.Ordinal)
            .ToList();

        int idxLivello = livelliStage.FindIndex(l => string.Equals(l.Id, livello.Id, StringComparison.Ordinal));
        if (idxLivello < 0)
        {
            return livelliStage
                .Where(l => l.Ordine < livello.Ordine)
                .All(l => completati != null && completati.ContainsKey(l.Id));
        }

        for (int i = 0; i < idxLivello; i++)
        {
            if (completati == null || !completati.ContainsKey(livelliStage[i].Id))
                return false;
        }

        return true;
    }

    private static void ApplicaTraduzioneLivello(IFonteDati fonte, LivelloGit livello, string fileOrigine, string lingua)
    {
        string percorso = $"traduzioni/{lingua}/laboratorio/{IdTema}/{livello.Id}.json";
        if (!fonte.Esiste(percorso))
        {
            string nomeFile = Path.GetFileName(fileOrigine);
            string alternativo = $"traduzioni/{lingua}/laboratorio/{IdTema}/{nomeFile}";
            if (!fonte.Esiste(alternativo))
                return;
            percorso = alternativo;
        }

        TraduzioneLivelloGit? t;
        try
        {
            t = JsonSerializer.Deserialize<TraduzioneLivelloGit>(fonte.LeggiTesto(percorso), StorageService.OpzioniLettura);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[ATTENZIONE] Traduzione '{percorso}' illeggibile: {ex.Message}");
            return;
        }
        if (t == null) return;

        if (!string.IsNullOrWhiteSpace(t.Titolo)) livello.Titolo = t.Titolo;
        if (!string.IsNullOrWhiteSpace(t.Spiegazione)) livello.Spiegazione = t.Spiegazione;

        if (t.Condizioni != null)
        {
            if (t.Condizioni.Count != livello.Condizioni.Count)
            {
                Console.Error.WriteLine($"[ATTENZIONE] {percorso}: {t.Condizioni.Count} condizioni invece di {livello.Condizioni.Count}.");
            }
            else
            {
                for (int i = 0; i < livello.Condizioni.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(t.Condizioni[i]))
                        livello.Condizioni[i].Testo = t.Condizioni[i];
                }
            }
        }
    }

    private static void ApplicaTraduzioneStage(IFonteDati fonte, List<StageGit> stage, string lingua)
    {
        string percorso = $"traduzioni/{lingua}/laboratorio/{IdTema}/stage.json";
        if (!fonte.Esiste(percorso))
            return;

        try
        {
            string json = fonte.LeggiTesto(percorso);
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            var nomiTradotti = new Dictionary<string, string>(StringComparer.Ordinal);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind == JsonValueKind.String)
                    {
                        string? val = prop.Value.GetString();
                        if (!string.IsNullOrWhiteSpace(val))
                            nomiTradotti[prop.Name] = val;
                    }
                    else if (prop.Value.ValueKind == JsonValueKind.Object &&
                             prop.Value.TryGetProperty("nome", out var nomeProp) &&
                             nomeProp.ValueKind == JsonValueKind.String)
                    {
                        string? val = nomeProp.GetString();
                        if (!string.IsNullOrWhiteSpace(val))
                            nomiTradotti[prop.Name] = val;
                    }
                }
            }
            else if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                var voci = JsonSerializer.Deserialize<List<TraduzioneStageGit>>(json, StorageService.OpzioniLettura);
                if (voci != null)
                {
                    foreach (var v in voci)
                    {
                        if (!string.IsNullOrWhiteSpace(v?.Id) && !string.IsNullOrWhiteSpace(v.Nome))
                            nomiTradotti[v.Id] = v.Nome;
                    }
                }
            }

            foreach (var s in stage)
            {
                if (nomiTradotti.TryGetValue(s.Id, out var nome) && !string.IsNullOrWhiteSpace(nome))
                    s.Nome = nome;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[ATTENZIONE] Traduzione '{percorso}' illeggibile: {ex.Message}");
        }
    }
}
