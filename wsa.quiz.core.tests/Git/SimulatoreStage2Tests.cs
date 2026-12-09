using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.Core.Tests.Git;

public class SimulatoreStage2Tests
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
    public void Merge_FastForward_SpostaSoloEtichetta()
    {
        var repo = CreaRepoConPrimoCommit();
        Assert.True(repo.Esegui("git switch -c feature").Ok);
        Assert.True(repo.Esegui("crea feat.txt \"nuova\"").Ok);
        Assert.True(repo.Esegui("git add feat.txt").Ok);
        Assert.True(repo.Esegui("git commit -m \"Feature\"").Ok); // C2

        Assert.True(repo.Esegui("git switch main").Ok);
        int numeroCommitPrima = repo.Commit.Count;

        var esito = repo.Esegui("git merge feature");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal(numeroCommitPrima, repo.Commit.Count);
        Assert.Equal("C2", repo.Branch["main"]);
        Assert.Equal("C2", repo.HeadCommit);
        Assert.True(repo.Lavoro.ContainsKey("feat.txt"));
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.StartsWith("HEAD@{0}: C2 merge feature: Fast-forward", repo.Reflog[0]);
    }

    [Fact]
    public void Merge_TreVie_CommitConDueGenitori()
    {
        var repo = CreaRepoConPrimoCommit("note.txt", "uno|due|tre");
        Assert.True(repo.Esegui("git switch -c feature").Ok);
        Assert.True(repo.Esegui("modifica note.txt 3 \"TRE\"").Ok);
        Assert.True(repo.Esegui("git add note.txt").Ok);
        Assert.True(repo.Esegui("git commit -m \"Modifica riga 3\"").Ok); // C2

        Assert.True(repo.Esegui("git switch main").Ok);
        Assert.True(repo.Esegui("modifica note.txt 1 \"UNO\"").Ok);
        Assert.True(repo.Esegui("git add note.txt").Ok);
        Assert.True(repo.Esegui("git commit -m \"Modifica riga 1\"").Ok); // C3

        var esito = repo.Esegui("git merge feature");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal("C4", repo.HeadCommit);
        Assert.Equal("C4", repo.Branch["main"]);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Empty(repo.FileInConflitto);

        var c4 = repo.Commit["C4"];
        Assert.Equal(new[] { "C3", "C2" }, c4.Genitori);
        Assert.Equal("Merge branch 'feature'", c4.Messaggio);
        Assert.Equal(new[] { "UNO", "due", "TRE" }, c4.File["note.txt"]);
        Assert.Equal(new[] { "UNO", "due", "TRE" }, repo.Lavoro["note.txt"]);
        Assert.Empty(c4.Modifiche);
        Assert.StartsWith("HEAD@{0}: C4 merge feature: Merge made by the 'ort' strategy.", repo.Reflog[0]);
    }

    [Fact]
    public void Merge_Conflitto_FileInConflittoEOperazioneMerge()
    {
        var repo = CreaRepoConPrimoCommit("menu.txt", "Titolo|Pizza: 10|Fine");
        Assert.True(repo.Esegui("git switch -c feature").Ok);
        Assert.True(repo.Esegui("modifica menu.txt 2 \"Pizza: 14\"").Ok);
        Assert.True(repo.Esegui("git add menu.txt").Ok);
        Assert.True(repo.Esegui("git commit -m \"Prezzo feature\"").Ok); // C2

        Assert.True(repo.Esegui("git switch main").Ok);
        Assert.True(repo.Esegui("modifica menu.txt 2 \"Pizza: 12\"").Ok);
        Assert.True(repo.Esegui("git add menu.txt").Ok);
        Assert.True(repo.Esegui("git commit -m \"Prezzo main\"").Ok); // C3

        var esito = repo.Esegui("git merge feature");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal(OperazioneGit.Merge, repo.Operazione);
        Assert.Equal("C3", repo.HeadCommit);
        Assert.True(repo.FileInConflitto.ContainsKey("menu.txt"));
        Assert.Equal(StatoFileGit.InConflitto, repo.StatoFile("menu.txt"));

        var blocchi = repo.FileInConflitto["menu.txt"];
        Assert.Equal(3, blocchi.Count);
        Assert.True(blocchi[1].EConflitto);
        Assert.Equal(new[] { "Pizza: 12" }, blocchi[1].Nostro);
        Assert.Equal(new[] { "Pizza: 14" }, blocchi[1].Loro);

        Assert.Equal(string.Format(Strings.Git_Conflitto_LatoNostro_MergeBranch, "main"), repo.EtichettaLatoNostro);
        Assert.Equal(string.Format(Strings.Git_Conflitto_LatoLoro_Merge, "feature"), repo.EtichettaLatoLoro);
    }

    [Fact]
    public void Merge_Conflitto_RisoltoAddCommit_Chiude()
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

        repo.Esegui("git merge feature");

        // Prima della risoluzione e di git add, git commit deve essere rifiutato
        var commitPreAdd = repo.Esegui("git commit");
        Assert.False(commitPreAdd.Ok);
        Assert.False(commitPreAdd.StatoCambiato);

        Assert.True(repo.RisolviBlocco("menu.txt", 1, SceltaBlocco.Loro));
        Assert.Equal(new[] { "Titolo", "Pizza: 14", "Fine" }, repo.Lavoro["menu.txt"]);

        // Anche dopo RisolviBlocco, finché manca git add il file resta in conflitto e commit fallisce
        var commitSenzaAdd = repo.Esegui("git commit");
        Assert.False(commitSenzaAdd.Ok);

        var add = repo.Esegui("git add menu.txt");
        Assert.True(add.Ok);
        Assert.Empty(repo.FileInConflitto);
        Assert.Equal(StatoFileGit.InStaging, repo.StatoFile("menu.txt"));

        var commit = repo.Esegui("git commit");
        Assert.True(commit.Ok);
        Assert.True(commit.StatoCambiato);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Equal("C4", repo.HeadCommit);

        var c4 = repo.Commit["C4"];
        Assert.Equal("Merge branch 'feature'", c4.Messaggio);
        Assert.Equal(new[] { "C3", "C2" }, c4.Genitori);
        Assert.Equal(new[] { "Titolo", "Pizza: 14", "Fine" }, c4.File["menu.txt"]);
        Assert.StartsWith("HEAD@{0}: C4 commit (merge): Merge branch 'feature'", repo.Reflog[0]);
    }

    [Fact]
    public void Merge_Abort_RipristinaStato()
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
        Assert.True(repo.Lavoro.ContainsKey("extra.txt"));

        var abort = repo.Esegui("git merge --abort");

        Assert.True(abort.Ok);
        Assert.True(abort.StatoCambiato);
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
    public void BranchD_SuBranchCorrente_Rifiuta()
    {
        var repo = CreaRepoConPrimoCommit();

        var esitoD = repo.Esegui("git branch -d main");
        var esitoForzato = repo.Esegui("git branch -D main");

        Assert.False(esitoD.Ok);
        Assert.False(esitoD.StatoCambiato);
        Assert.False(esitoForzato.Ok);
        Assert.False(esitoForzato.StatoCambiato);
        Assert.True(repo.Branch.ContainsKey("main"));
    }

    [Fact]
    public void BranchD_NonUnito_Rifiuta_DMaiuscola_Cancella()
    {
        var repo = CreaRepoConPrimoCommit();
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea f.txt \"x\"");
        repo.Esegui("git add f.txt");
        repo.Esegui("git commit -m \"Non unito\""); // C2
        repo.Esegui("git switch main");

        var rifiuto = repo.Esegui("git branch -d feature");
        Assert.False(rifiuto.Ok);
        Assert.False(rifiuto.StatoCambiato);
        Assert.True(repo.Branch.ContainsKey("feature"));

        var forzato = repo.Esegui("git branch -D feature");
        Assert.True(forzato.Ok);
        Assert.True(forzato.StatoCambiato);
        Assert.False(repo.Branch.ContainsKey("feature"));
        // Il commit C2 resta nel dizionario dei commit (irraggiungibile)
        Assert.True(repo.Commit.ContainsKey("C2"));
    }

    [Fact]
    public void Switch_ModificheCheSiPerderebbero_Rifiuta()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "v1");
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 1 \"v2\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Cambia a\"");

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 1 \"locale\"");

        var esito = repo.Esegui("git switch feature");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Equal("main", repo.HeadBranch);
        Assert.Equal(new[] { "locale" }, repo.Lavoro["a.txt"]);
    }

    [Fact]
    public void RisolviBlocco_Entrambi_RigheComuniUnaVolta()
    {
        var repo = CreaRepoConPrimoCommit("lista.txt", "inizio|elemento|fine");
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica lista.txt 2 \"elemento feature\"");
        repo.Esegui("git add lista.txt");
        repo.Esegui("git commit -m \"Feature\"");

        repo.Esegui("git switch main");
        repo.Esegui("modifica lista.txt 2 \"elemento main\"");
        repo.Esegui("git add lista.txt");
        repo.Esegui("git commit -m \"Main\"");

        repo.Esegui("git merge feature");

        var blocchi = repo.FileInConflitto["lista.txt"];
        Assert.Equal(3, blocchi.Count);
        Assert.Equal(new[] { "inizio" }, blocchi[0].Comune);
        Assert.True(blocchi[1].EConflitto);
        Assert.Equal(new[] { "fine" }, blocchi[2].Comune);

        Assert.True(repo.RisolviBlocco("lista.txt", 1, SceltaBlocco.Entrambi));
        Assert.Equal(
            new[] { "inizio", "elemento main", "elemento feature", "fine" },
            repo.Lavoro["lista.txt"]);

        Assert.True(repo.Esegui("git add lista.txt").Ok);
        Assert.True(repo.Esegui("git commit").Ok);
        Assert.Single(repo.Commit["C4"].Modifiche);
    }

    [Fact]
    public void Branch_CreaEListaBranch()
    {
        var repo = CreaRepoConPrimoCommit();

        var crea = repo.Esegui("git branch dev");
        Assert.True(crea.Ok);
        Assert.True(crea.StatoCambiato);
        Assert.Equal("main", repo.HeadBranch);
        Assert.Equal("C1", repo.Branch["dev"]);

        var lista = repo.Esegui("git branch");
        Assert.True(lista.Ok);
        Assert.False(lista.StatoCambiato);
        Assert.Contains("* main", lista.Messaggio);
        Assert.Contains("  dev", lista.Messaggio);
    }

    [Fact]
    public void Branch_PrimaDelPrimoCommit_Rifiuta()
    {
        var repo = new RepoSimulato();

        var esito = repo.Esegui("git branch feature");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Empty(repo.Branch);
    }

    [Fact]
    public void Switch_ModificheSuFileNonToccatoDaAltroBranch_MantieneModifiche()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "v1");
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea b.txt \"su feature\"");
        repo.Esegui("git add b.txt");
        repo.Esegui("git commit -m \"Aggiunto b\"");

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 1 \"locale\"");

        var esito = repo.Esegui("git switch feature");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal("feature", repo.HeadBranch);
        Assert.Equal(new[] { "locale" }, repo.Lavoro["a.txt"]);
        Assert.Equal(new[] { "su feature" }, repo.Lavoro["b.txt"]);
    }

    [Fact]
    public void Switch_FileNonTracciatoCheSarebbeSovrascritto_Rifiuta()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "v1");
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea nuovo.txt \"committato su feature\"");
        repo.Esegui("git add nuovo.txt");
        repo.Esegui("git commit -m \"Nuovo\"");

        repo.Esegui("git switch main");
        repo.Esegui("crea nuovo.txt \"non tracciato su main\"");

        var esito = repo.Esegui("git switch feature");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Equal("main", repo.HeadBranch);
        Assert.Equal(new[] { "non tracciato su main" }, repo.Lavoro["nuovo.txt"]);
    }

    [Fact]
    public void CheckoutB_CreaECambiaBranchERegistraReflog()
    {
        var repo = CreaRepoConPrimoCommit();

        var esito = repo.Esegui("git checkout -b esperimento");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.Equal("esperimento", repo.HeadBranch);
        Assert.Equal("C1", repo.Branch["esperimento"]);
        Assert.StartsWith("HEAD@{0}: C1 checkout: moving from main to esperimento", repo.Reflog[0]);
    }

    [Fact]
    public void Merge_GiaAggiornato_NonCreaCommit()
    {
        var repo = CreaRepoConPrimoCommit();
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea b.txt \"b\"");
        repo.Esegui("git add b.txt");
        repo.Esegui("git commit -m \"C2\"");

        var esito = repo.Esegui("git merge main");

        Assert.True(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Equal(2, repo.Commit.Count);
        Assert.Equal("C2", repo.HeadCommit);
    }

    [Fact]
    public void Merge_ConModificheLocaliInConflitto_Rifiuta()
    {
        var repo = CreaRepoConPrimoCommit("a.txt", "base");
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 1 \"feature\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"Feature\"");

        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 1 \"locale\"");

        var esito = repo.Esegui("git merge feature");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
        Assert.Equal("C1", repo.HeadCommit);
        Assert.Equal(OperazioneGit.Nessuna, repo.Operazione);
        Assert.Equal(new[] { "locale" }, repo.Lavoro["a.txt"]);
    }

    [Fact]
    public void Merge_AbortSenzaMergeInCorso_Rifiuta()
    {
        var repo = CreaRepoConPrimoCommit();

        var esito = repo.Esegui("git merge --abort");

        Assert.False(esito.Ok);
        Assert.False(esito.StatoCambiato);
    }

    [Fact]
    public void BranchD_BranchUnito_CancellaConSuccesso()
    {
        var repo = CreaRepoConPrimoCommit();
        repo.Esegui("git switch -c feature");
        repo.Esegui("crea b.txt \"ok\"");
        repo.Esegui("git add b.txt");
        repo.Esegui("git commit -m \"Feature\"");
        repo.Esegui("git switch main");
        repo.Esegui("git merge feature");

        var del = repo.Esegui("git branch -d feature");

        Assert.True(del.Ok);
        Assert.True(del.StatoCambiato);
        Assert.False(repo.Branch.ContainsKey("feature"));
    }

    [Fact]
    public void RisolviBlocco_InputNonValido_RestituisceFalseSenzaEccezioni()
    {
        var repo = CreaRepoConPrimoCommit();

        Assert.False(repo.RisolviBlocco("inesistente.txt", 0, SceltaBlocco.Nostro));
        Assert.False(repo.RisolviBlocco("", -1, SceltaBlocco.Loro));
    }

    [Fact]
    public void Risolvi_FintoComando_NumeraIBlocchiAncoraAperti()
    {
        var repo = new RepoSimulato();
        Assert.True(repo.Esegui("crea a.txt \"r1|r2|r3|r4|r5|r6|r7\"").Ok);
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"base\"");
        repo.Esegui("git switch -c feature");
        repo.Esegui("modifica a.txt 1 \"r1-T\"");
        repo.Esegui("modifica a.txt 7 \"r7-T\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"feat\"");
        repo.Esegui("git switch main");
        repo.Esegui("modifica a.txt 1 \"r1-O\"");
        repo.Esegui("modifica a.txt 7 \"r7-O\"");
        repo.Esegui("git add a.txt");
        repo.Esegui("git commit -m \"main\"");
        Assert.True(repo.Esegui("git merge feature").Ok);
        Assert.Equal(2, repo.FileInConflitto["a.txt"].Count(b => b.EConflitto));

        Assert.False(repo.Esegui("risolvi a.txt 3 loro").Ok);
        Assert.False(repo.Esegui("risolvi a.txt 1 forse").Ok);
        Assert.True(repo.Esegui("risolvi a.txt 1 loro").Ok);   // r1
        Assert.True(repo.Esegui("risolvi a.txt 1 nostro").Ok); // ora il primo aperto è r7
        Assert.Equal(new[] { "r1-T", "r2", "r3", "r4", "r5", "r6", "r7-O" }, repo.Lavoro["a.txt"]);
        Assert.False(repo.Esegui("risolvi a.txt 1 loro").Ok);

        Assert.True(repo.Esegui("git add a.txt").Ok);
        Assert.True(repo.Esegui("git commit").Ok);
    }

    [Fact]
    public void Merge_FileEliminatoDaEntrambi_NonTracciatoOmonimoResta()
    {
        var repo = new RepoSimulato();
        Assert.True(repo.Esegui("crea app.txt \"riga 1|riga 2\"").Ok);
        Assert.True(repo.Esegui("crea temp.txt \"base\"").Ok);
        Assert.True(repo.Esegui("git add .").Ok);
        Assert.True(repo.Esegui("git commit -m \"Base\"").Ok);

        Assert.True(repo.Esegui("git switch -c feature").Ok);
        Assert.True(repo.Esegui("elimina temp.txt").Ok);
        Assert.True(repo.Esegui("git add temp.txt").Ok);
        Assert.True(repo.Esegui("modifica app.txt 1 \"A\"").Ok);
        Assert.True(repo.Esegui("git add app.txt").Ok);
        Assert.True(repo.Esegui("git commit -m \"Feature\"").Ok);

        Assert.True(repo.Esegui("git switch main").Ok);
        Assert.True(repo.Esegui("elimina temp.txt").Ok);
        Assert.True(repo.Esegui("git add temp.txt").Ok);
        Assert.True(repo.Esegui("crea altro.txt \"x\"").Ok);
        Assert.True(repo.Esegui("git add altro.txt").Ok);
        Assert.True(repo.Esegui("git commit -m \"Main\"").Ok);

        Assert.True(repo.Esegui("crea temp.txt \"mio\"").Ok);

        var esito = repo.Esegui("git merge feature");

        Assert.True(esito.Ok);
        Assert.True(esito.StatoCambiato);
        Assert.True(repo.Lavoro.ContainsKey("temp.txt"));
        Assert.Equal(new[] { "mio" }, repo.Lavoro["temp.txt"]);
        Assert.False(repo.Indice.ContainsKey("temp.txt"));
        Assert.Equal(StatoFileGit.NonTracciato, repo.StatoFile("temp.txt"));
    }
}
