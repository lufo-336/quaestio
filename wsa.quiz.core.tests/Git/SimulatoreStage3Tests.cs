using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.Core.Tests.Git;

public class SimulatoreStage3Tests
{
    private static RepoSimulato CreaRepoConPrimoCommit(string file = "app.txt", string contenuto = "riga 1|riga 2|riga 3")
    {
        var repo = new RepoSimulato();
        Assert.True(repo.Esegui($"crea {file} \"{contenuto}\"").Ok);
        Assert.True(repo.Esegui($"git add {file}").Ok);
        Assert.True(repo.Esegui("git commit -m \"Base\"").Ok);
        return repo;
    }

    [Fact]
    public void Restore_FileNonTracciato_Rifiuta()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea bozza.txt \"temp\"");

        var esito = repo.Esegui("git restore bozza.txt");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Equal(string.Format(Strings.Git_Msg_RestoreFileInesistente, "bozza.txt"), esito.Messaggio);
        Assert.Equal(StatoFileGit.NonTracciato, repo.StatoFile("bozza.txt"));
        Assert.Equal(new[] { "temp" }, repo.Lavoro["bozza.txt"]);
    }

    [Fact]
    public void Restore_ModificaInLavoro_RipristinaDaIndice()
    {
        var repo = CreaRepoConPrimoCommit("app.txt", "uno|due");
        repo.Esegui("modifica app.txt 2 \"DUE_STAGED\"");
        repo.Esegui("git add app.txt");
        repo.Esegui("modifica app.txt 2 \"DUE_LAVORO\"");
        Assert.Equal(StatoFileGit.ModificatoEInStaging, repo.StatoFile("app.txt"));

        var esito = repo.Esegui("git restore app.txt");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal(new[] { "uno", "DUE_STAGED" }, repo.Lavoro["app.txt"]);
        Assert.Equal(new[] { "uno", "DUE_STAGED" }, repo.Indice["app.txt"]);
        Assert.Equal(StatoFileGit.InStaging, repo.StatoFile("app.txt"));
    }

    [Fact]
    public void RestoreStaged_PrimaDelPrimoCommit_Rifiuta()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea a.txt \"uno\"");
        repo.Esegui("git add a.txt");

        var esito = repo.Esegui("git restore --staged a.txt");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Equal(Strings.Git_Msg_RestoreStagedNessunCommit, esito.Messaggio);
        Assert.True(repo.Indice.ContainsKey("a.txt"));
    }

    [Fact]
    public void RestoreStaged_FileNuovo_ToglieDaIndice()
    {
        var repo = CreaRepoConPrimoCommit("base.txt", "v1");
        repo.Esegui("crea extra.txt \"nuovo\"");
        repo.Esegui("git add extra.txt");
        Assert.Equal(StatoFileGit.InStaging, repo.StatoFile("extra.txt"));

        var esito = repo.Esegui("git restore --staged extra.txt");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.False(repo.Indice.ContainsKey("extra.txt"));
        Assert.True(repo.Lavoro.ContainsKey("extra.txt"));
        Assert.Equal(StatoFileGit.NonTracciato, repo.StatoFile("extra.txt"));
    }

    [Fact]
    public void RestoreStaged_FileModificato_RipristinaIndiceDaHeadLasciandoLavoro()
    {
        var repo = CreaRepoConPrimoCommit("app.txt", "v1");
        repo.Esegui("modifica app.txt 1 \"v2\"");
        repo.Esegui("git add app.txt");
        repo.Esegui("modifica app.txt 1 \"v3\"");

        var esito = repo.Esegui("git restore --staged app.txt");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal(new[] { "v1" }, repo.Indice["app.txt"]);
        Assert.Equal(new[] { "v3" }, repo.Lavoro["app.txt"]);
        Assert.Equal(StatoFileGit.Modificato, repo.StatoFile("app.txt"));
    }

    [Fact]
    public void Revert_CreaCommitNuovo_OriginaleResta()
    {
        var repo = CreaRepoConPrimoCommit("app.txt", "uno|due");
        repo.Esegui("modifica app.txt 2 \"DUE\"");
        repo.Esegui("git add app.txt");
        repo.Esegui("git commit -m \"Maiuscolo\""); // C2

        var esito = repo.Esegui("git revert C2");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal("C3", repo.HeadCommit);
        Assert.Equal("C3", repo.Branch["main"]);
        Assert.Equal(new[] { "uno", "due" }, repo.Lavoro["app.txt"]);
        Assert.Equal(new[] { "uno", "due" }, repo.Indice["app.txt"]);
        Assert.True(repo.Commit.ContainsKey("C2"));

        var c3 = repo.Commit["C3"];
        Assert.Equal("Revert \"Maiuscolo\"", c3.Messaggio);
        Assert.Equal(new[] { "C2" }, c3.Genitori);
        Assert.Contains("C3", c3.Modifiche);
        Assert.Equal(new[] { "C2" }, c3.Annullate.ToArray());
        Assert.Equal(new[] { "C3", "C2", "C1" }, repo.Raggiungibili("HEAD"));
        Assert.StartsWith("HEAD@{0}: C3 revert: Revert \"Maiuscolo\"", repo.Reflog[0]);
    }

    [Fact]
    public void Revert_ModificaSuRigaDiversa_FondeSenzaConflitto()
    {
        var repo = CreaRepoConPrimoCommit("note.txt", "uno|due|tre");
        repo.Esegui("modifica note.txt 1 \"UNO\"");
        repo.Esegui("git add note.txt");
        repo.Esegui("git commit -m \"Cambia prima riga\""); // C2

        repo.Esegui("modifica note.txt 3 \"TRE\"");
        repo.Esegui("git add note.txt");
        repo.Esegui("git commit -m \"Cambia terza riga\""); // C3

        var esito = repo.Esegui("git revert C2");

        Assert.True(esito.Ok);
        Assert.Equal("C4", repo.HeadCommit);
        Assert.Equal(new[] { "uno", "due", "TRE" }, repo.Commit["C4"].File["note.txt"]);
        Assert.Equal(new[] { "uno", "due", "TRE" }, repo.Lavoro["note.txt"]);
        Assert.Equal(new[] { "C2" }, repo.Commit["C4"].Annullate.ToArray());
    }

    [Fact]
    public void Revert_CommitDiMerge_Rifiuta()
    {
        var repo = CreaRepoConPrimoCommit("note.txt", "uno|due|tre");
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica note.txt 3 \"TRE\"");
        repo.Esegui("git add note.txt");
        repo.Esegui("git commit -m \"Feature\""); // C2

        repo.Esegui("git switch main");
        repo.Esegui("modifica note.txt 1 \"UNO\"");
        repo.Esegui("git add note.txt");
        repo.Esegui("git commit -m \"Main\""); // C3
        Assert.True(repo.Esegui("git merge feature").Ok); // C4

        var esito = repo.Esegui("git revert C4");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Equal("C4", repo.HeadCommit);
        Assert.Equal(4, repo.Commit.Count);
    }

    [Fact]
    public void Revert_ConConflitto_RifiutaSenzaCambiareStato()
    {
        var repo = CreaRepoConPrimoCommit("app.txt", "uno|due");
        repo.Esegui("modifica app.txt 2 \"DUE\"");
        repo.Esegui("git add app.txt");
        repo.Esegui("git commit -m \"Cambia due\""); // C2

        repo.Esegui("modifica app.txt 2 \"2\"");
        repo.Esegui("git add app.txt");
        repo.Esegui("git commit -m \"Cambia ancora due\""); // C3

        var esito = repo.Esegui("git revert C2");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Equal("C3", repo.HeadCommit);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Empty(repo.FileInConflitto);
        Assert.Equal(new[] { "uno", "2" }, repo.Lavoro["app.txt"]);
    }

    [Fact]
    public void Revert_IndiceDiversoDaHead_Rifiuta()
    {
        var repo = CreaRepoConPrimoCommit("app.txt", "uno");
        repo.Esegui("crea b.txt \"due\"");
        repo.Esegui("git add b.txt");
        repo.Esegui("git commit -m \"Aggiungi b\""); // C2

        repo.Esegui("crea staged.txt \"non committato\"");
        repo.Esegui("git add staged.txt");

        var esito = repo.Esegui("git revert C2");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Equal("C2", repo.HeadCommit);
    }

    [Fact]
    public void ResetSoft_LasciaInStaging()
    {
        var repo = CreaRepoConPrimoCommit("app.txt", "v1");
        repo.Esegui("modifica app.txt 1 \"v2\"");
        repo.Esegui("git add app.txt");
        repo.Esegui("git commit -m \"Secondo\""); // C2

        var esito = repo.Esegui("git reset --soft HEAD~1");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal("C1", repo.HeadCommit);
        Assert.Equal("C1", repo.Branch["main"]);
        Assert.Equal(new[] { "v2" }, repo.Indice["app.txt"]);
        Assert.Equal(new[] { "v2" }, repo.Lavoro["app.txt"]);
        Assert.Equal(StatoFileGit.InStaging, repo.StatoFile("app.txt"));
        Assert.True(repo.Commit.ContainsKey("C2"));
        Assert.StartsWith("HEAD@{0}: C1 reset: moving to HEAD~1", repo.Reflog[0]);
    }

    [Fact]
    public void ResetMixed_LasciaInLavoro()
    {
        var repo = CreaRepoConPrimoCommit("app.txt", "v1");
        repo.Esegui("modifica app.txt 1 \"v2\"");
        repo.Esegui("git add app.txt");
        repo.Esegui("git commit -m \"Secondo\""); // C2

        var esito = repo.Esegui("git reset HEAD~1");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal("C1", repo.HeadCommit);
        Assert.Equal(new[] { "v1" }, repo.Indice["app.txt"]);
        Assert.Equal(new[] { "v2" }, repo.Lavoro["app.txt"]);
        Assert.Equal(StatoFileGit.Modificato, repo.StatoFile("app.txt"));
        Assert.True(repo.Commit.ContainsKey("C2"));
    }

    [Fact]
    public void ResetHard_NonToccaNonTracciati()
    {
        var repo = CreaRepoConPrimoCommit("app.txt", "v1");
        repo.Esegui("crea b.txt \"su C2\"");
        repo.Esegui("modifica app.txt 1 \"v2\"");
        repo.Esegui("git add .");
        repo.Esegui("git commit -m \"Secondo\""); // C2

        repo.Esegui("crea appunti.txt \"non tracciato\"");
        repo.Esegui("modifica app.txt 1 \"sporco\"");

        var esito = repo.Esegui("git reset --hard C1");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal("C1", repo.HeadCommit);
        Assert.Equal(new[] { "v1" }, repo.Indice["app.txt"]);
        Assert.Equal(new[] { "v1" }, repo.Lavoro["app.txt"]);
        Assert.False(repo.Indice.ContainsKey("b.txt"));
        Assert.False(repo.Lavoro.ContainsKey("b.txt"));
        Assert.True(repo.Lavoro.ContainsKey("appunti.txt"));
        Assert.Equal(new[] { "non tracciato" }, repo.Lavoro["appunti.txt"]);
        Assert.Equal(StatoFileGit.NonTracciato, repo.StatoFile("appunti.txt"));
        Assert.True(repo.Commit.ContainsKey("C2"));
    }

    [Fact]
    public void Risolvi_HeadTildeECaret2()
    {
        var repo = CreaRepoConPrimoCommit("note.txt", "uno|due|tre"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea feat1.txt \"a\"");
        repo.Esegui("git add feat1.txt");
        repo.Esegui("git commit -m \"Feat 1\""); // C2
        repo.Esegui("modifica note.txt 3 \"TRE\"");
        repo.Esegui("git add note.txt");
        repo.Esegui("git commit -m \"Feat 2\""); // C3

        repo.Esegui("git switch main");
        repo.Esegui("modifica note.txt 1 \"UNO\"");
        repo.Esegui("git add note.txt");
        repo.Esegui("git commit -m \"Main 1\""); // C4
        Assert.True(repo.Esegui("git merge feature").Ok); // C5 (genitori: C4, C3)

        Assert.Equal("C5", repo.Risolvi("HEAD"));
        Assert.Equal("C5", repo.Risolvi("HEAD~0"));
        Assert.Equal("C4", repo.Risolvi("HEAD^"));
        Assert.Equal("C4", repo.Risolvi("HEAD^1"));
        Assert.Equal("C3", repo.Risolvi("HEAD^2"));
        Assert.Equal("C4", repo.Risolvi("HEAD~1"));
        Assert.Equal("C1", repo.Risolvi("HEAD~2"));
        Assert.Equal("C1", repo.Risolvi("main~2"));
        Assert.Equal("C3", repo.Risolvi("C5^2"));
        Assert.Equal("C2", repo.Risolvi("HEAD^2~1"));
        Assert.Equal("C1", repo.Risolvi("C5^2^^"));
    }

    [Fact]
    public void Risolvi_RiferimentoInesistente_Null()
    {
        var repo = CreaRepoConPrimoCommit();

        Assert.Null(repo.Risolvi(null));
        Assert.Null(repo.Risolvi(""));
        Assert.Null(repo.Risolvi("   "));
        Assert.Null(repo.Risolvi("branch-inesistente"));
        Assert.Null(repo.Risolvi("C99"));
        Assert.Null(repo.Risolvi("HEAD~1"));
        Assert.Null(repo.Risolvi("HEAD^2"));
        Assert.Null(repo.Risolvi("HEAD@{99}"));
        Assert.Null(repo.Risolvi("HEAD@{-1}"));
        Assert.Null(repo.Risolvi("HEAD@{abc}"));
        Assert.Null(repo.Risolvi("HEAD~abc"));
        Assert.Null(repo.Risolvi("main@{0}"));
        Assert.Null(repo.Risolvi("~1"));
    }

    [Fact]
    public void Reflog_ElencaMovimentiEHeadAt()
    {
        var repo = new RepoSimulato();
        var vuoto = repo.Esegui("git reflog");
        Assert.False(vuoto.Ok);

        repo.Esegui("crea a.txt \"v1\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Primo\""); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea b.txt \"v2\"");
        repo.Esegui("git add b.txt");
        repo.Esegui("git commit -m \"Secondo\""); // C2
        repo.Esegui("git switch main");

        var reflog = repo.Esegui("git reflog");

        Assert.True(reflog.Ok);
        Assert.False(reflog.StatoCambiato);
        var righe = reflog.Messaggio.Split(Environment.NewLine);
        Assert.Equal(4, righe.Length);
        Assert.StartsWith("HEAD@{0}: C1 checkout: moving from feature to main", righe[0]);
        Assert.StartsWith("HEAD@{1}: C2 commit: Secondo", righe[1]);
        Assert.StartsWith("HEAD@{2}: C1 checkout: moving from main to feature", righe[2]);
        Assert.StartsWith("HEAD@{3}: C1 commit (initial): Primo", righe[3]);

        Assert.Equal("C1", repo.Risolvi("HEAD@{0}"));
        Assert.Equal("C2", repo.Risolvi("HEAD@{1}"));
        Assert.Equal("C1", repo.Risolvi("HEAD@{2}"));
        Assert.Equal("C1", repo.Risolvi("HEAD@{3}"));
    }

    [Fact]
    public void ResetHard_PoiResetHeadAt1_Recupera()
    {
        var repo = CreaRepoConPrimoCommit("app.txt", "v1"); // C1
        repo.Esegui("crea nuovo.txt \"importante\"");
        repo.Esegui("git add nuovo.txt");
        repo.Esegui("git commit -m \"Secondo\""); // C2

        var reset = repo.Esegui("git reset --hard HEAD~1");
        Assert.True(reset.Ok);
        Assert.Equal("C1", repo.HeadCommit);
        Assert.DoesNotContain("C2", repo.Raggiungibili("HEAD"));
        Assert.False(repo.Lavoro.ContainsKey("nuovo.txt"));

        var recupera = repo.Esegui("git reset --hard HEAD@{1}");

        Assert.True(recupera.Ok);
        Assert.True(recupera.StatoCambiato);
        Assert.Equal("C2", repo.HeadCommit);
        Assert.Equal("C2", repo.Branch["main"]);
        Assert.Contains("C2", repo.Raggiungibili("HEAD"));
        Assert.Equal(new[] { "importante" }, repo.Lavoro["nuovo.txt"]);
    }

    [Fact]
    public void ResetHard_DuranteMerge_AnnullaOperazione()
    {
        var repo = CreaRepoConPrimoCommit("menu.txt", "Titolo|Pizza: 10|Fine");
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea extra.txt \"da feature\"");
        repo.Esegui("modifica menu.txt 2 \"Pizza: 14\"");
        repo.Esegui("git add .");
        repo.Esegui("git commit -m \"Feature\""); // C2

        repo.Esegui("git switch main");
        repo.Esegui("modifica menu.txt 2 \"Pizza: 12\"");
        repo.Esegui("git add menu.txt");
        repo.Esegui("git commit -m \"Main\""); // C3
        repo.Esegui("crea appunti.txt \"non tracciato\"");

        Assert.True(repo.Esegui("git merge feature").Ok);
        Assert.Equal(OperazioneGit.Merge, repo.Operazione);

        var reset = repo.Esegui("git reset --hard");

        Assert.True(reset.Ok);
        Assert.True(reset.StatoCambiato);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Empty(repo.FileInConflitto);
        Assert.Equal("C3", repo.HeadCommit);
        Assert.Equal(new[] { "Titolo", "Pizza: 12", "Fine" }, repo.Lavoro["menu.txt"]);
        Assert.False(repo.Lavoro.ContainsKey("extra.txt"));
        Assert.False(repo.Indice.ContainsKey("extra.txt"));
        Assert.True(repo.Lavoro.ContainsKey("appunti.txt"));
        Assert.Equal(StatoFileGit.Pulito, repo.StatoFile("menu.txt"));
    }

    [Fact]
    public void ResetMixedESoft_DuranteMerge_MixedAnnullaESoftRifiuta()
    {
        var repo = CreaRepoConPrimoCommit("menu.txt", "Titolo|Pizza: 10|Fine");
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica menu.txt 2 \"Pizza: 14\"");
        repo.Esegui("git add menu.txt");
        repo.Esegui("git commit -m \"Feature\""); // C2

        repo.Esegui("git switch main");
        repo.Esegui("modifica menu.txt 2 \"Pizza: 12\"");
        repo.Esegui("git add menu.txt");
        repo.Esegui("git commit -m \"Main\""); // C3
        Assert.True(repo.Esegui("git merge feature").Ok);

        var soft = repo.Esegui("git reset --soft");
        Assert.False(soft.Ok);
        Assert.False(soft.StatoCambiato);
        Assert.Equal(OperazioneGit.Merge, repo.Operazione);
        Assert.True(repo.FileInConflitto.ContainsKey("menu.txt"));

        var mixed = repo.Esegui("git reset");
        Assert.True(mixed.Ok);
        Assert.True(mixed.StatoCambiato);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Empty(repo.FileInConflitto);
        Assert.Equal("C3", repo.HeadCommit);
        Assert.Equal(new[] { "Titolo", "Pizza: 12", "Fine" }, repo.Indice["menu.txt"]);
    }
}
