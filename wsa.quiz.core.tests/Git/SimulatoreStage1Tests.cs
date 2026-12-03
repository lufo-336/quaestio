using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.Core.Tests.Git;

public class SimulatoreStage1Tests
{
    [Fact]
    public void StatoIniziale_RepoNuovo_MainSenzaCommit()
    {
        var repo = new RepoSimulato();

        Assert.Empty(repo.Commit);
        Assert.Empty(repo.Branch);
        Assert.Equal("main", repo.HeadBranch);
        Assert.Null(repo.HeadCommit);
        Assert.False(repo.HeadStaccato);
        Assert.Empty(repo.Lavoro);
        Assert.Empty(repo.Indice);
        Assert.Empty(repo.Reflog);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Null(repo.Risolvi("HEAD"));
        Assert.Null(repo.Risolvi("main"));
        Assert.Empty(repo.Raggiungibili("HEAD"));
    }

    [Fact]
    public void Commit_PrimoCommit_CreaC1SuMain()
    {
        var repo = new RepoSimulato();
        Assert.True(repo.Esegui("crea README.md \"Titolo\"").Ok);
        Assert.True(repo.Esegui("git add README.md").Ok);

        var esito = repo.Esegui("git commit -m \"Primo commit\"");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal("C1", repo.HeadCommit);
        Assert.Equal("main", repo.HeadBranch);
        Assert.False(repo.HeadStaccato);
        Assert.Equal("C1", repo.Branch["main"]);
        Assert.Equal("C1", repo.Risolvi("HEAD"));
        Assert.Equal("C1", repo.Risolvi("main"));

        var c1 = repo.Commit["C1"];
        Assert.Equal("C1", c1.Etichetta);
        Assert.Equal("Primo commit", c1.Messaggio);
        Assert.Empty(c1.Genitori);
        Assert.Equal(new[] { "Titolo" }, c1.File["README.md"]);
        Assert.Contains("C1", c1.Modifiche);
        Assert.Empty(c1.Annullate);
        Assert.Equal(StatoFileGit.Pulito, repo.StatoFile("README.md"));
        Assert.Single(repo.Reflog);
        Assert.StartsWith("HEAD@{0}: C1", repo.Reflog[0]);
    }

    [Fact]
    public void Add_FileNonTracciato_VaInStaging()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea app.txt \"riga 1\"");

        Assert.Equal(StatoFileGit.NonTracciato, repo.StatoFile("app.txt"));
        Assert.False(repo.Indice.ContainsKey("app.txt"));

        var esito = repo.Esegui("git add app.txt");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.True(repo.Indice.ContainsKey("app.txt"));
        Assert.Equal(new[] { "riga 1" }, repo.Indice["app.txt"]);
        Assert.Equal(StatoFileGit.InStaging, repo.StatoFile("app.txt"));
    }

    [Fact]
    public void Commit_SenzaM_FuoriDaMerge_Errore()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea a.txt");
        repo.Esegui("git add a.txt");

        var esito = repo.Esegui("git commit");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Equal(Strings.Git_Msg_CommitSenzaM, esito.Messaggio);
        Assert.Empty(repo.Commit);
        Assert.Null(repo.HeadCommit);
    }

    [Fact]
    public void Commit_NienteInStaging_Errore()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea a.txt");

        var esitoPrima = repo.Esegui("git commit -m \"Vuoto\"");
        Assert.False(esitoPrima.Ok);
        Assert.False(esitoPrima.StatoCambiato);
        Assert.Empty(repo.Commit);

        repo.Esegui("git add a.txt");
        Assert.True(repo.Esegui("git commit -m \"Primo\"").Ok);

        // Nessuna nuova modifica in staging: il secondo commit deve fallire
        repo.Esegui("modifica a.txt");
        var esitoDopo = repo.Esegui("git commit -m \"Senza add\"");
        Assert.False(esitoDopo.Ok);
        Assert.False(esitoDopo.StatoCambiato);
        Assert.Single(repo.Commit);
    }

    [Fact]
    public void Log_SenzaAll_SoloRaggiungibili()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea a.txt");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Base\"");

        Assert.True(repo.Esegui("git switch -c feature").Ok);
        repo.Esegui("crea b.txt");
        repo.Esegui("git add b.txt");
        Assert.True(repo.Esegui("git commit -m \"Lavoro su feature\"").Ok);
        var c2 = repo.HeadCommit!;

        Assert.True(repo.Esegui("git switch main").Ok);
        repo.Esegui("modifica a.txt");
        repo.Esegui("git add a.txt");
        Assert.True(repo.Esegui("git commit -m \"Avanzamento main\"").Ok); // C3

        var log = repo.Esegui("git log --oneline");
        Assert.True(log.Ok);
        Assert.False(log.StatoCambiato);
        Assert.Contains("C3", log.Messaggio);
        Assert.Contains("C1", log.Messaggio);
        Assert.DoesNotContain(c2, log.Messaggio);

        var logAll = repo.Esegui("git log --all --oneline");
        Assert.True(logAll.Ok);
        Assert.Contains("C3", logAll.Messaggio);
        Assert.Contains(c2, logAll.Messaggio);
        Assert.Contains("C1", logAll.Messaggio);
        Assert.Equal(new[] { "C3", "C1" }, repo.Raggiungibili("HEAD"));
    }

    [Fact]
    public void Status_DescriveZone()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea tracciato.txt \"v1\"");
        repo.Esegui("git add tracciato.txt");
        repo.Esegui("git commit -m \"Init\"");

        repo.Esegui("modifica tracciato.txt 1 \"v2\"");
        repo.Esegui("crea staged.txt \"nuovo\"");
        repo.Esegui("git add staged.txt");
        repo.Esegui("crea untracked.txt \"libero\"");

        var status = repo.Esegui("git status");

        Assert.True(status.Ok);
        Assert.False(status.StatoCambiato);
        Assert.Contains(string.Format(Strings.Git_Msg_StatusSulBranch, "main"), status.Messaggio);
        Assert.Contains(Strings.Git_Msg_StatusInStaging, status.Messaggio);
        Assert.Contains("staged.txt", status.Messaggio);
        Assert.Contains(Strings.Git_Msg_StatusModificati, status.Messaggio);
        Assert.Contains("tracciato.txt", status.Messaggio);
        Assert.Contains(Strings.Git_Msg_StatusNonTracciati, status.Messaggio);
        Assert.Contains("untracked.txt", status.Messaggio);
    }

    [Fact]
    public void Modifica_SenzaTesto_AggiungeRigaDeterministica()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea note.txt \"inizio\"");

        var e1 = repo.Esegui("modifica note.txt");
        var e2 = repo.Esegui("modifica note.txt");

        Assert.True(e1.Ok);
        Assert.True(e1.StatoCambiato);
        Assert.True(e2.Ok);
        Assert.True(e2.StatoCambiato);
        Assert.Equal(
            new[] { "inizio", "modifica n. 1 su main", "modifica n. 2 su main" },
            repo.Lavoro["note.txt"]);
    }

    [Fact]
    public void Modifica_RigaSpecifica_SostituisceERifiutaFuoriRange()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea menu.txt \"Pizza|Pasta|Dolce\"");

        var ok = repo.Esegui("modifica menu.txt 2 \"Prezzo: 14 €\"");
        Assert.True(ok.Ok);
        Assert.Equal(new[] { "Pizza", "Prezzo: 14 €", "Dolce" }, repo.Lavoro["menu.txt"]);

        var fuori = repo.Esegui("modifica menu.txt 4 \"Extra\"");
        Assert.False(fuori.Ok);
        Assert.False(fuori.StatoCambiato);
        Assert.Equal(new[] { "Pizza", "Prezzo: 14 €", "Dolce" }, repo.Lavoro["menu.txt"]);
    }

    [Fact]
    public void Crea_DuplicatoOInvalido_ErroreStatoInvariato()
    {
        var repo = new RepoSimulato();
        Assert.True(repo.Esegui("crea a.txt \"uno\"").Ok);

        var dup = repo.Esegui("crea a.txt \"due\"");
        Assert.False(dup.Ok);
        Assert.False(dup.StatoCambiato);
        Assert.Equal(new[] { "uno" }, repo.Lavoro["a.txt"]);

        var invalido = repo.Esegui("crea ../segreto.txt");
        Assert.False(invalido.Ok);
        Assert.False(invalido.StatoCambiato);
        Assert.Single(repo.Lavoro);
    }

    [Fact]
    public void Elimina_FileTracciatoEAdd_StagiaEliminazione()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea temp.txt \"dati\"");
        repo.Esegui("git add .");
        repo.Esegui("git commit -m \"Aggiunto temp\"");

        var del = repo.Esegui("elimina temp.txt");
        Assert.True(del.Ok);
        Assert.Equal(StatoFileGit.Modificato, repo.StatoFile("temp.txt"));

        var add = repo.Esegui("git add temp.txt");
        Assert.True(add.Ok);
        Assert.False(repo.Indice.ContainsKey("temp.txt"));
        Assert.Equal(StatoFileGit.InStaging, repo.StatoFile("temp.txt"));

        var commit = repo.Esegui("git commit -m \"Rimosso temp\"");
        Assert.True(commit.Ok);
        Assert.Empty(repo.Commit["C2"].File);
        Assert.Equal(StatoFileGit.Pulito, repo.StatoFile("temp.txt"));
    }

    [Fact]
    public void Add_FileInesistente_ErroreAtomicoSenzaEffetti()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea valido.txt");

        var esito = repo.Esegui("git add valido.txt inesistente.txt");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Empty(repo.Indice);
    }

    [Fact]
    public void StatoFile_ModificatoEInStaging_RilevatoDopoAddEModificaSuccessiva()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea f.txt \"v1\"");
        repo.Esegui("git add f.txt");
        repo.Esegui("modifica f.txt 1 \"v2\"");

        Assert.Equal(StatoFileGit.ModificatoEInStaging, repo.StatoFile("f.txt"));
    }

    [Fact]
    public void Diff_WorkingVsStagingEStagingVsHead()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea a.txt \"uno|due\"");
        repo.Esegui("crea solo_lavoro.txt \"non tracciato\"");

        // Senza add, git diff ignora i file non tracciati
        var diffVuoto = repo.Esegui("git diff");
        Assert.True(diffVuoto.Ok);
        Assert.Equal(Strings.Git_Msg_DiffNessunaDifferenza, diffVuoto.Messaggio);

        repo.Esegui("git add a.txt");
        var diffStaged = repo.Esegui("git diff --staged");
        Assert.True(diffStaged.Ok);
        Assert.Contains("+++ b/a.txt", diffStaged.Messaggio);
        Assert.Contains("+uno", diffStaged.Messaggio);

        repo.Esegui("modifica a.txt 2 \"DUE\"");
        var diffWork = repo.Esegui("git diff");
        Assert.True(diffWork.Ok);
        Assert.Contains("-due", diffWork.Messaggio);
        Assert.Contains("+DUE", diffWork.Messaggio);
        Assert.DoesNotContain("solo_lavoro.txt", diffWork.Messaggio);
    }

    [Fact]
    public void Log_SenzaCommit_RestituisceErroreComeGit()
    {
        var repo = new RepoSimulato();

        var log = repo.Esegui("git log");

        Assert.False(log.Ok);
        Assert.False(log.StatoCambiato);
    }

    [Fact]
    public void Commit_MessaggioVuoto_ErroreStatoInvariato()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea a.txt");
        repo.Esegui("git add a.txt");

        var esito = repo.Esegui("git commit -m \"   \"");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Empty(repo.Commit);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("git commit -m \"aperta")]
    [InlineData("git status --opzione-inventata")]
    [InlineData("git add --all-inventato .")]
    [InlineData("git log --grafo-inventato")]
    [InlineData("git diff --inventato")]
    [InlineData("git comando-inesistente")]
    [InlineData("status")]
    public void Esegui_InputSporcoEOpzioniSconosciute_ErroreStatoInvariatoSenzaEccezioni(string riga)
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea base.txt \"v1\"");
        repo.Esegui("git add base.txt");
        repo.Esegui("git commit -m \"Base\"");

        var esito = repo.Esegui(riga);

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.False(string.IsNullOrWhiteSpace(esito.Messaggio));
        Assert.Single(repo.Commit);
        Assert.Equal("C1", repo.HeadCommit);
    }
}
