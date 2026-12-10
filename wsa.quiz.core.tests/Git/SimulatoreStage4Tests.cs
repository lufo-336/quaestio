using System.Globalization;
using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.Core.Tests.Git;

public class SimulatoreStage4Tests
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
    public void Rebase_SenzaConflitto_StoriaLineareECopieConStesseModifiche()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "uno|due"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea feat1.txt \"f1\"");
        repo.Esegui("git add feat1.txt");
        repo.Esegui("git commit -m \"Feat 1\""); // C2
        repo.Esegui("crea feat2.txt \"f2\"");
        repo.Esegui("git add feat2.txt");
        repo.Esegui("git commit -m \"Feat 2\""); // C3

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 2 \"DUE\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Main 1\""); // C4

        repo.Esegui("git switch feature");

        var esito = repo.Esegui("git rebase main");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.False(repo.HeadStaccato);
        Assert.Equal("feature", repo.HeadBranch);
        Assert.Equal("C3\u2032", repo.HeadCommit);
        Assert.Equal("C3\u2032", repo.Branch["feature"]);
        Assert.Equal("C4", repo.Branch["main"]);

        var c2Copia = repo.Commit["C2\u2032"];
        var c3Copia = repo.Commit["C3\u2032"];
        Assert.Equal(new[] { "C4" }, c2Copia.Genitori);
        Assert.Equal(new[] { "C2" }, c2Copia.Modifiche.ToArray());
        Assert.Equal("Feat 1", c2Copia.Messaggio);

        Assert.Equal(new[] { "C2\u2032" }, c3Copia.Genitori);
        Assert.Equal(new[] { "C3" }, c3Copia.Modifiche.ToArray());
        Assert.Equal("Feat 2", c3Copia.Messaggio);

        Assert.Equal(new[] { "C3\u2032", "C2\u2032", "C4", "C1" }, repo.Raggiungibili("feature"));
        Assert.True(repo.Commit.ContainsKey("C2"));
        Assert.True(repo.Commit.ContainsKey("C3"));

        Assert.Equal(new[] { "uno", "DUE" }, repo.Lavoro["a.txt"]);
        Assert.Equal(new[] { "f1" }, repo.Lavoro["feat1.txt"]);
        Assert.Equal(new[] { "f2" }, repo.Lavoro["feat2.txt"]);

        Assert.StartsWith("HEAD@{0}: C3\u2032 rebase (finish): returning to refs/heads/feature", repo.Reflog[0]);
        Assert.StartsWith("HEAD@{1}: C3\u2032 rebase (pick): Feat 2", repo.Reflog[1]);
        Assert.StartsWith("HEAD@{2}: C2\u2032 rebase (pick): Feat 1", repo.Reflog[2]);
        Assert.StartsWith("HEAD@{3}: C4 rebase (start): checkout main", repo.Reflog[3]);
    }

    [Fact]
    public void Rebase_Conflitto_HeadStaccatoSullaBase()
    {
        var repo = CreaRepoConPrimoCommit("menu.txt", "Titolo|Prezzo: 10|Fine"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica menu.txt 2 \"Prezzo: 14\"");
        repo.Esegui("git add menu.txt");
        repo.Esegui("git commit -m \"Feat 1\""); // C2
        repo.Esegui("crea dopo.txt \"extra\"");
        repo.Esegui("git add dopo.txt");
        repo.Esegui("git commit -m \"Feat 2\""); // C3

        repo.Esegui("git switch main");
        repo.Esegui("modifica menu.txt 2 \"Prezzo: 12\"");
        repo.Esegui("git add menu.txt");
        repo.Esegui("git commit -m \"Main 1\""); // C4

        repo.Esegui("git switch feature");

        var esito = repo.Esegui("git rebase main");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal(OperazioneGit.Rebase, repo.Operazione);
        Assert.True(repo.HeadStaccato);
        Assert.Null(repo.HeadBranch);
        Assert.Equal("C4", repo.HeadCommit);
        Assert.Equal("C3", repo.Branch["feature"]);
        Assert.True(repo.FileInConflitto.ContainsKey("menu.txt"));
        Assert.False(repo.Commit.ContainsKey("C2\u2032"));
        Assert.False(repo.Commit.ContainsKey("C3\u2032"));
    }

    [Fact]
    public void Rebase_Conflitto_EtichetteLati()
    {
        var repo = CreaRepoConPrimoCommit("menu.txt", "Titolo|Prezzo: 10|Fine"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea intro.txt \"intro\"");
        repo.Esegui("git add intro.txt");
        repo.Esegui("git commit -m \"Intro\""); // C2
        repo.Esegui("modifica menu.txt 2 \"Prezzo: 14\"");
        repo.Esegui("git add menu.txt");
        repo.Esegui("git commit -m \"Prezzo feature\""); // C3

        repo.Esegui("git switch main");
        repo.Esegui("modifica menu.txt 2 \"Prezzo: 12\"");
        repo.Esegui("git add menu.txt");
        repo.Esegui("git commit -m \"Prezzo main\""); // C4

        repo.Esegui("git switch feature");
        var esito = repo.Esegui("git rebase main");

        Assert.True(esito.Ok);
        Assert.Equal(OperazioneGit.Rebase, repo.Operazione);
        Assert.Equal("C2\u2032", repo.HeadCommit);
        Assert.Equal(string.Format(Strings.Git_Conflitto_LatoNostro_Rebase, "main"), repo.EtichettaLatoNostro);
        Assert.Equal(string.Format(Strings.Git_Conflitto_LatoLoro_RebaseBranch, "C3", "feature"), repo.EtichettaLatoLoro);

        var baseTemplateIt = Strings.ResourceManager.GetString("Git_Conflitto_LatoNostro_Rebase", CultureInfo.InvariantCulture);
        var loroTemplateIt = Strings.ResourceManager.GetString("Git_Conflitto_LatoLoro_RebaseBranch", CultureInfo.InvariantCulture);
        Assert.Equal("base: main (HEAD)", string.Format(baseTemplateIt!, "main"));
        Assert.Equal("commit riapplicato: C3 da feature", string.Format(loroTemplateIt!, "C3", "feature"));
    }

    [Fact]
    public void Rebase_Conflitto_CommitRifiutato()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "1|2|3"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 2 \"feat\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Feat\""); // C2

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 2 \"main\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Main\""); // C3

        repo.Esegui("git switch feature");
        repo.Esegui("git rebase main");
        Assert.True(repo.RisolviBlocco("a.txt", 1, SceltaBlocco.Loro));
        repo.Esegui("git add a.txt");

        var commitSenzaM = repo.Esegui("git commit");
        var commitConM = repo.Esegui("git commit -m \"Prova\"");

        Assert.False(commitSenzaM.Ok);
        Assert.False(commitSenzaM.StatoCambiato);
        Assert.Equal(Strings.Git_Msg_CommitDuranteRebase, commitSenzaM.Messaggio);
        Assert.Contains("git rebase --continue", commitSenzaM.Messaggio);

        Assert.False(commitConM.Ok);
        Assert.False(commitConM.StatoCambiato);
        Assert.Equal(OperazioneGit.Rebase, repo.Operazione);
    }

    [Fact]
    public void Rebase_RisoluzioneSenzaDifferenze_ContinueScartaIlCommit()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "1|2|3"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 2 \"2-feat\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Feat\""); // C2

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 2 \"2-main\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Main\""); // C3

        repo.Esegui("git switch feature");
        repo.Esegui("git rebase main");

        Assert.True(repo.RisolviBlocco("a.txt", 1, SceltaBlocco.Nostro));
        Assert.True(repo.Esegui("git add a.txt").Ok);

        // git 2.56 (backend merge): --continue scarta il commit vuoto e chiude il rebase.
        var cont = repo.Esegui("git rebase --continue");

        Assert.True(cont.Ok);
        Assert.True(cont.StatoCambiato);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.False(repo.HeadStaccato);
        Assert.Equal("feature", repo.HeadBranch);
        Assert.Equal("C3", repo.HeadCommit);
        Assert.Equal("C3", repo.Branch["feature"]);
    }

    [Fact]
    public void Rebase_Skip_DopoConflitto_SaltaIlCommit()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "1|2|3"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 2 \"2-feat\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Feat\""); // C2

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 2 \"2-main\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Main\""); // C3

        repo.Esegui("git switch feature");
        repo.Esegui("git rebase main");

        var skip = repo.Esegui("git rebase --skip");
        Assert.True(skip.Ok);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Equal("feature", repo.HeadBranch);
        Assert.Equal("C3", repo.Branch["feature"]);
        Assert.Empty(repo.FileInConflitto);
    }

    [Fact]
    public void Rebase_Abort_RipristinaTutto()
    {
        var repo = CreaRepoConPrimoCommit("menu.txt", "Titolo|10|Fine"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea primo.txt \"ok\"");
        repo.Esegui("git add primo.txt");
        repo.Esegui("git commit -m \"Primo\""); // C2
        repo.Esegui("modifica menu.txt 2 \"14\"");
        repo.Esegui("git add menu.txt");
        repo.Esegui("git commit -m \"Secondo\""); // C3

        repo.Esegui("git switch main");
        repo.Esegui("modifica menu.txt 2 \"12\"");
        repo.Esegui("git add menu.txt");
        repo.Esegui("git commit -m \"Main\""); // C4

        repo.Esegui("git switch feature");
        repo.Esegui("crea appunti.txt \"non tracciato\"");
        Assert.True(repo.Esegui("git rebase main").Ok);
        Assert.Equal(OperazioneGit.Rebase, repo.Operazione);
        Assert.Equal("C2\u2032", repo.HeadCommit);

        var abort = repo.Esegui("git rebase --abort");

        Assert.True(abort.Ok);
        Assert.True(abort.StatoCambiato);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Empty(repo.FileInConflitto);
        Assert.False(repo.HeadStaccato);
        Assert.Equal("feature", repo.HeadBranch);
        Assert.Equal("C3", repo.HeadCommit);
        Assert.Equal("C3", repo.Branch["feature"]);
        Assert.Equal(new[] { "Titolo", "14", "Fine" }, repo.Lavoro["menu.txt"]);
        Assert.Equal(new[] { "ok" }, repo.Lavoro["primo.txt"]);
        Assert.Equal(new[] { "ok" }, repo.Indice["primo.txt"]);
        Assert.Equal(new[] { "non tracciato" }, repo.Lavoro["appunti.txt"]);
        Assert.Equal(StatoFileGit.Pulito, repo.StatoFile("menu.txt"));
        Assert.Equal(StatoFileGit.NonTracciato, repo.StatoFile("appunti.txt"));
    }

    [Fact]
    public void Rebase_DueConflittiDiFila_ContinuePoiSecondoConflitto()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "base"); // C1
        repo.Esegui("crea b.txt \"base\"");
        repo.Esegui("git add b.txt");
        repo.Esegui("git commit --amend --no-edit"); // C2 (ha sia a.txt che b.txt)

        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 1 \"feat-a\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Feat A\""); // C3
        repo.Esegui("modifica b.txt 1 \"feat-b\"");
        repo.Esegui("git add b.txt");
        repo.Esegui("git commit -m \"Feat B\""); // C4

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 1 \"main-a\"");
        repo.Esegui("modifica b.txt 1 \"main-b\"");
        repo.Esegui("git add .");
        repo.Esegui("git commit -m \"Main AB\""); // C5

        repo.Esegui("git switch feature");
        var start = repo.Esegui("git rebase main");
        Assert.True(start.Ok);
        Assert.Equal(OperazioneGit.Rebase, repo.Operazione);
        Assert.Equal("C5", repo.HeadCommit);
        Assert.True(repo.FileInConflitto.ContainsKey("a.txt"));

        Assert.True(repo.RisolviBlocco("a.txt", 0, SceltaBlocco.Loro));
        Assert.True(repo.Esegui("git add a.txt").Ok);
        var cont1 = repo.Esegui("git rebase --continue");

        Assert.True(cont1.Ok);
        Assert.True(cont1.StatoCambiato);
        Assert.Equal(OperazioneGit.Rebase, repo.Operazione);
        Assert.True(repo.HeadStaccato);
        Assert.Equal("C3\u2032", repo.HeadCommit);
        Assert.True(repo.FileInConflitto.ContainsKey("b.txt"));
        Assert.False(repo.FileInConflitto.ContainsKey("a.txt"));

        Assert.True(repo.RisolviBlocco("b.txt", 0, SceltaBlocco.Loro));
        Assert.True(repo.Esegui("git add b.txt").Ok);
        var cont2 = repo.Esegui("git rebase --continue");

        Assert.True(cont2.Ok);
        Assert.True(cont2.StatoCambiato);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.False(repo.HeadStaccato);
        Assert.Equal("feature", repo.HeadBranch);
        Assert.Equal("C4\u2032", repo.HeadCommit);
        Assert.Equal("C4\u2032", repo.Branch["feature"]);
        Assert.Equal(new[] { "C3\u2032" }, repo.Commit["C4\u2032"].Genitori);
        Assert.Equal(new[] { "C5" }, repo.Commit["C3\u2032"].Genitori);
    }

    [Fact]
    public void Rebase_SkipCommitGiaPresente()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "base"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 1 \"fatto\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Gia in main\""); // C2
        repo.Esegui("crea b.txt \"solo feature\"");
        repo.Esegui("git add b.txt");
        repo.Esegui("git commit -m \"Solo feature\""); // C3

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 1 \"fatto\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Uguale\""); // C4

        repo.Esegui("git switch feature");
        var esito = repo.Esegui("git rebase main");

        Assert.True(esito.Ok);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.False(repo.Commit.ContainsKey("C2\u2032"));
        Assert.Equal("C3\u2032", repo.HeadCommit);
        Assert.Equal(new[] { "C4" }, repo.Commit["C3\u2032"].Genitori);
        Assert.Equal(new[] { "fatto" }, repo.Lavoro["a.txt"]);
        Assert.Equal(new[] { "solo feature" }, repo.Lavoro["b.txt"]);
    }

    [Fact]
    public void Rebase_FastForward_SpostaBranch()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "v1"); // C1
        repo.Esegui("git branch feature");
        repo.Esegui("crea b.txt \"v2\"");
        repo.Esegui("git add b.txt");
        repo.Esegui("git commit -m \"Main avanza\""); // C2

        repo.Esegui("git switch feature");
        int commitPrima = repo.Commit.Count;

        var esito = repo.Esegui("git rebase main");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal(commitPrima, repo.Commit.Count);
        Assert.Equal("C2", repo.HeadCommit);
        Assert.Equal("C2", repo.Branch["feature"]);
        Assert.False(repo.HeadStaccato);
        Assert.Equal("feature", repo.HeadBranch);
        Assert.Equal(new[] { "v2" }, repo.Lavoro["b.txt"]);
    }

    [Fact]
    public void Rebase_GiaAggiornato_UpToDate()
    {
        var repo = CreaRepoConPrimoCommit(); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea f.txt \"x\"");
        repo.Esegui("git add f.txt");
        repo.Esegui("git commit -m \"Feat\""); // C2

        var esito = repo.Esegui("git rebase main");

        Assert.True(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Equal(string.Format(Strings.Git_Msg_RebaseGiaAggiornatoBranch, "feature"), esito.Messaggio);
        var enTemplate = Strings.ResourceManager.GetString("Git_Msg_RebaseGiaAggiornatoBranch", new CultureInfo("en"));
        Assert.Equal("Current branch feature is up to date.", string.Format(enTemplate!, "feature"));
    }

    [Fact]
    public void Rebase_SaltaCommitDiMerge()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "base"); // C1
        repo.Esegui("git switch -c topic");
        repo.Esegui("crea t.txt \"topic\"");
        repo.Esegui("git add t.txt");
        repo.Esegui("git commit -m \"Topic\""); // C2

        repo.Esegui("git switch main");
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea f.txt \"feat\"");
        repo.Esegui("git add f.txt");
        repo.Esegui("git commit -m \"Feat\""); // C3
        Assert.True(repo.Esegui("git merge topic").Ok); // C4 (merge)

        repo.Esegui("git switch main");
        repo.Esegui("crea m.txt \"main\"");
        repo.Esegui("git add m.txt");
        repo.Esegui("git commit -m \"Main\""); // C5

        repo.Esegui("git switch feature");
        var esito = repo.Esegui("git rebase main");

        Assert.True(esito.Ok);
        Assert.False(repo.Commit.ContainsKey("C4\u2032"));
        Assert.Equal("C3\u2032", repo.HeadCommit);
        Assert.Equal(new[] { "C2\u2032" }, repo.Commit["C3\u2032"].Genitori);
        Assert.Equal(new[] { "C5" }, repo.Commit["C2\u2032"].Genitori);
    }

    [Fact]
    public void CherryPick_CopiaC5Primo()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "base"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea f1.txt \"1\"");
        repo.Esegui("git add f1.txt");
        repo.Esegui("git commit -m \"C2\""); // C2
        repo.Esegui("crea f2.txt \"2\"");
        repo.Esegui("git add f2.txt");
        repo.Esegui("git commit -m \"C3\""); // C3
        repo.Esegui("crea f3.txt \"3\"");
        repo.Esegui("git add f3.txt");
        repo.Esegui("git commit -m \"C4\""); // C4
        repo.Esegui("crea f4.txt \"4\"");
        repo.Esegui("git add f4.txt");
        repo.Esegui("git commit -m \"Quinto\""); // C5

        repo.Esegui("git switch main");
        var esito = repo.Esegui("git cherry-pick C5");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal("C5\u2032", repo.HeadCommit);
        Assert.Equal("C5\u2032", repo.Branch["main"]);

        var copia = repo.Commit["C5\u2032"];
        Assert.Equal("Quinto", copia.Messaggio);
        Assert.Equal(new[] { "C1" }, copia.Genitori);
        Assert.Equal(new[] { "C5" }, copia.Modifiche.ToArray());
        Assert.Equal(new[] { "4" }, repo.Lavoro["f4.txt"]);
        Assert.StartsWith("HEAD@{0}: C5\u2032 cherry-pick: Quinto", repo.Reflog[0]);
    }

    [Fact]
    public void CherryPick_DueVolte_EtichettaDoppioPrimo()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "base"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea f.txt \"x\"");
        repo.Esegui("git add f.txt");
        repo.Esegui("git commit -m \"Feat\""); // C2

        repo.Esegui("git switch main");
        Assert.True(repo.Esegui("git cherry-pick C2").Ok);
        Assert.Equal("C2\u2032", repo.HeadCommit);

        repo.Esegui("git branch altro C1");
        repo.Esegui("git switch altro");
        var secondo = repo.Esegui("git cherry-pick C2");

        Assert.True(secondo.Ok);
        Assert.Equal("C2\u2033", repo.HeadCommit);
        Assert.Equal("C2\u2033", repo.Branch["altro"]);
        Assert.Equal(new[] { "C2" }, repo.Commit["C2\u2033"].Modifiche.ToArray());
    }

    [Fact]
    public void CherryPick_Conflitto_ContinueAbort()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "1|2|3"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 2 \"2-feat\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Feat\""); // C2

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 2 \"2-main\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Main\""); // C3
        repo.Esegui("crea nota.txt \"non tracciato\"");

        var cp = repo.Esegui("git cherry-pick C2");
        Assert.True(cp.Ok);
        Assert.Equal(OperazioneGit.CherryPick, repo.Operazione);
        Assert.Equal(Strings.Git_Conflitto_LatoNostro_CherryPick, repo.EtichettaLatoNostro);
        Assert.Equal(string.Format(Strings.Git_Conflitto_LatoLoro_CherryPick, "C2"), repo.EtichettaLatoLoro);

        // Con file in conflitto --continue rifiuta
        Assert.False(repo.Esegui("git cherry-pick --continue").Ok);

        // --abort ripristina tutto
        var abort = repo.Esegui("git cherry-pick --abort");
        Assert.True(abort.Ok);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Empty(repo.FileInConflitto);
        Assert.Equal("C3", repo.HeadCommit);
        Assert.Equal(new[] { "1", "2-main", "3" }, repo.Lavoro["a.txt"]);
        Assert.Equal(new[] { "non tracciato" }, repo.Lavoro["nota.txt"]);

        // Ripete cherry-pick, risolve e completa con --continue
        Assert.True(repo.Esegui("git cherry-pick C2").Ok);
        Assert.True(repo.RisolviBlocco("a.txt", 1, SceltaBlocco.Entrambi));
        Assert.True(repo.Esegui("git add a.txt").Ok);
        var cont = repo.Esegui("git cherry-pick --continue");

        Assert.True(cont.Ok);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Equal("C2\u2032", repo.HeadCommit);
        Assert.Equal("Feat", repo.Commit["C2\u2032"].Messaggio);
        Assert.Equal(new[] { "C2" }, repo.Commit["C2\u2032"].Modifiche.ToArray());
        Assert.StartsWith("HEAD@{0}: C2\u2032 cherry-pick: Feat", repo.Reflog[0]);
    }

    [Fact]
    public void CherryPick_CommitSenzaM_ChiudeOperazione()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "1|2|3"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 2 \"2-feat\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Feat\""); // C2

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 2 \"2-main\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Main\""); // C3

        Assert.True(repo.Esegui("git cherry-pick C2").Ok);
        Assert.True(repo.RisolviBlocco("a.txt", 1, SceltaBlocco.Loro));
        Assert.True(repo.Esegui("git add a.txt").Ok);

        var commit = repo.Esegui("git commit");

        Assert.True(commit.Ok);
        Assert.True(commit.StatoCambiato);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Equal("C2\u2032", repo.HeadCommit);
        Assert.Equal("Feat", repo.Commit["C2\u2032"].Messaggio);
        Assert.Equal(new[] { "C2" }, repo.Commit["C2\u2032"].Modifiche.ToArray());
        Assert.StartsWith("HEAD@{0}: C2\u2032 cherry-pick: Feat", repo.Reflog[0]);
    }

    [Fact]
    public void CherryPick_CommitDiMerge_Rifiuta()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "1|2|3"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 3 \"TRE\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Feat\""); // C2
        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 1 \"UNO\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Main\""); // C3
        Assert.True(repo.Esegui("git merge feature").Ok); // C4

        repo.Esegui("git switch -c altro C1");
        var esito = repo.Esegui("git cherry-pick C4");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
    }

    [Fact]
    public void Amend_NoEdit_ConservaModifiche()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "v1"); // C1
        repo.Esegui("modifica a.txt 1 \"v2\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Messaggio originale\""); // C2

        repo.Esegui("crea b.txt \"extra\"");
        repo.Esegui("git add b.txt");
        var esito = repo.Esegui("git commit --amend --no-edit");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal("C3", repo.HeadCommit);
        Assert.Equal("C3", repo.Branch["main"]);

        var c3 = repo.Commit["C3"];
        Assert.Equal("Messaggio originale", c3.Messaggio);
        Assert.Equal(new[] { "C1" }, c3.Genitori);
        Assert.Contains("C2", c3.Modifiche);
        Assert.Contains("C3", c3.Modifiche);
        Assert.True(repo.Commit.ContainsKey("C2"));
        Assert.Equal(new[] { "C3", "C1" }, repo.Raggiungibili("main"));
        Assert.StartsWith("HEAD@{0}: C3 commit (amend): Messaggio originale", repo.Reflog[0]);
    }

    [Fact]
    public void Amend_ConNuovoMessaggioSenzaStaging_ConservaSoloIdOriginale()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "v1"); // C1
        repo.Esegui("modifica a.txt 1 \"v2\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Vecchio\""); // C2

        var esito = repo.Esegui("git commit --amend -m \"Nuovo\"");

        Assert.True(esito.Ok);
        Assert.Equal("C3", repo.HeadCommit);
        var c3 = repo.Commit["C3"];
        Assert.Equal("Nuovo", c3.Messaggio);
        Assert.Equal(new[] { "C2" }, c3.Modifiche.ToArray());
    }

    [Fact]
    public void Amend_DuranteMerge_Rifiuta()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "1|2|3"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 2 \"feat\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Feat\""); // C2

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 2 \"main\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Main\""); // C3

        Assert.True(repo.Esegui("git merge feature").Ok);
        Assert.True(repo.RisolviBlocco("a.txt", 1, SceltaBlocco.Loro));
        Assert.True(repo.Esegui("git add a.txt").Ok);

        var amendNoEdit = repo.Esegui("git commit --amend --no-edit");
        var amendMsg = repo.Esegui("git commit --amend -m \"X\"");

        Assert.False(amendNoEdit.Ok);
        Assert.False(amendNoEdit.StatoCambiato);
        Assert.False(amendMsg.Ok);
        Assert.False(amendMsg.StatoCambiato);
        Assert.Equal(OperazioneGit.Merge, repo.Operazione);
        Assert.Equal("C3", repo.HeadCommit);
    }

    [Fact]
    public void Amend_PrimaDelPrimoCommit_Rifiuta()
    {
        var repo = new RepoSimulato();
        repo.Esegui("crea a.txt \"1\"");
        repo.Esegui("git add a.txt");

        var esito = repo.Esegui("git commit --amend -m \"Primo\"");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Empty(repo.Commit);
    }

    [Fact]
    public void Squash_ResetSoftCommit_UnioneModifiche()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "base"); // C1
        repo.Esegui("crea f1.txt \"1\"");
        repo.Esegui("git add f1.txt");
        repo.Esegui("git commit -m \"Passo 1\""); // C2
        repo.Esegui("crea f2.txt \"2\"");
        repo.Esegui("git add f2.txt");
        repo.Esegui("git commit -m \"Passo 2\""); // C3
        repo.Esegui("crea f3.txt \"3\"");
        repo.Esegui("git add f3.txt");
        repo.Esegui("git commit -m \"Passo 3\""); // C4

        Assert.True(repo.Esegui("git reset --soft C1").Ok);
        var squash = repo.Esegui("git commit -m \"Squash\"");

        Assert.True(squash.Ok);
        Assert.Equal("C5", repo.HeadCommit);
        Assert.Equal("C5", repo.Branch["main"]);

        var c5 = repo.Commit["C5"];
        Assert.Equal(new[] { "C1" }, c5.Genitori);
        Assert.Equal(new HashSet<string> { "C2", "C3", "C4" }, c5.Modifiche);

        // Con modifiche aggiuntive nello staging prima del commit finale aggiunge anche il nuovo id
        Assert.True(repo.Esegui("git reset --soft C1").Ok);
        repo.Esegui("crea f4.txt \"4\"");
        repo.Esegui("git add f4.txt");
        var squashConExtra = repo.Esegui("git commit -m \"Squash con extra\"");
        Assert.True(squashConExtra.Ok);
        Assert.Equal(new HashSet<string> { "C2", "C3", "C4", "C6" }, repo.Commit["C6"].Modifiche);
    }

    [Fact]
    public void Squash_PoiResetMixed_AzzeraModificheInAttesa()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "base"); // C1
        repo.Esegui("crea f1.txt \"1\"");
        repo.Esegui("git add f1.txt");
        repo.Esegui("git commit -m \"Passo 1\""); // C2

        Assert.True(repo.Esegui("git reset --soft C1").Ok);
        Assert.True(repo.Esegui("git reset C1").Ok);

        repo.Esegui("git add f1.txt");
        Assert.True(repo.Esegui("git commit -m \"Nuovo\"").Ok); // C3

        Assert.Equal(new[] { "C3" }, repo.Commit["C3"].Modifiche.ToArray());
    }

    [Fact]
    public void Detach_HeadStaccato()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "v1"); // C1
        repo.Esegui("crea b.txt \"v2\"");
        repo.Esegui("git add b.txt");
        repo.Esegui("git commit -m \"Secondo\""); // C2

        var detach = repo.Esegui("git switch --detach C1");

        Assert.True(detach.Ok);
        Assert.True(detach.StatoCambiato);
        Assert.True(repo.HeadStaccato);
        Assert.Null(repo.HeadBranch);
        Assert.Equal("C1", repo.HeadCommit);
        Assert.Equal("C2", repo.Branch["main"]);
        Assert.False(repo.Lavoro.ContainsKey("b.txt"));
        Assert.StartsWith("HEAD@{0}: C1 checkout: moving from main to C1", repo.Reflog[0]);

        // Un commit su HEAD staccato muove solo HEAD e non tocca i branch
        repo.Esegui("crea detached.txt \"x\"");
        repo.Esegui("git add detached.txt");
        var commit = repo.Esegui("git commit -m \"Su detached\"");
        Assert.True(commit.Ok);
        Assert.True(repo.HeadStaccato);
        Assert.Equal("C3", repo.HeadCommit);
        Assert.Equal("C2", repo.Branch["main"]);
        Assert.Equal(new[] { "C1" }, repo.Commit["C3"].Genitori);
    }

    [Fact]
    public void Checkout_RiferimentoRelativo_HeadStaccato()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "v1"); // C1
        repo.Esegui("crea b.txt \"v2\"");
        repo.Esegui("git add b.txt");
        repo.Esegui("git commit -m \"Secondo\""); // C2
        repo.Esegui("crea c.txt \"v3\"");
        repo.Esegui("git add c.txt");
        repo.Esegui("git commit -m \"Terzo\""); // C3

        var esito = repo.Esegui("git checkout HEAD~1");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.True(repo.HeadStaccato);
        Assert.Null(repo.HeadBranch);
        Assert.Equal("C2", repo.HeadCommit);
        Assert.Equal("C3", repo.Branch["main"]);
        Assert.False(repo.Lavoro.ContainsKey("c.txt"));
        Assert.StartsWith("HEAD@{0}: C2 checkout: moving from main to HEAD~1", repo.Reflog[0]);
    }

    [Fact]
    public void Rebase_PatchGiaNellUpstream_SaltaIlCommit()
    {
        // Come git: "skipped previously applied commit" (stessa patch-id).
        var repo = CreaRepoConPrimoCommit("a.txt", "1|2|3"); // C1
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 2 \"2-x\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Fix\""); // C2

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 2 \"2-x\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Stesso fix\""); // C3
        repo.Esegui("modifica a.txt 3 \"3-main\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Altro\""); // C4

        repo.Esegui("git switch feature");
        var es = repo.Esegui("git rebase main");

        Assert.True(es.Ok);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Equal("C4", repo.Branch["feature"]);
        Assert.DoesNotContain(repo.Commit.Keys, k => k.StartsWith("C2\u2032"));
    }
}
