using System.Text.Json;
using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.Core.Tests.Git;

/// <summary>
/// Confronta il simulatore <see cref="RepoSimulato"/> con <c>git</c> vero su sequenze rappresentative
/// degli stage 1–4 e sulle soluzioni dei livelli in <c>laboratorio/git/*.json</c>.
/// </summary>
[Trait("Categoria", "GitVero")]
public class GitVeroTests
{
    public static TheoryData<string, string[]> SequenzeDiProva()
    {
        var data = new TheoryData<string, string[]>();

        data.Add("01_AddCommitRestoreStaged",
        [
            "crea a.txt \"alfa|beta\"",
            "crea b.txt \"gamma|delta\"",
            "git add a.txt",
            "git commit -m \"Primo\"",
            "modifica a.txt 2 \"BETA_2\"",
            "git add a.txt b.txt",
            "git restore --staged b.txt",
            "git restore --staged a.txt",
            "git add a.txt",
            "git commit -m \"Secondo\""
        ]);

        data.Add("02_BranchSwitchESwitchC",
        [
            "crea base.txt \"uno|due\"",
            "git add base.txt",
            "git commit -m \"Base\"",
            "git branch bozza",
            "git switch -c feature",
            "crea feat.txt \"lavoro feature\"",
            "git add feat.txt",
            "git commit -m \"Feature\"",
            "git switch main",
            "git switch bozza"
        ]);

        data.Add("03_MergeFastForward",
        [
            "crea a.txt \"riga1|riga2\"",
            "git add a.txt",
            "git commit -m \"Base\"",
            "git switch -c feature",
            "crea f.txt \"nuovo file\"",
            "git add f.txt",
            "git commit -m \"Feature\"",
            "git switch main",
            "git merge feature"
        ]);

        data.Add("04_MergeTreViePulito",
        [
            "crea note.txt \"uno|due|tre|quattro|cinque\"",
            "git add note.txt",
            "git commit -m \"Base\"",
            "git switch -c feature",
            "modifica note.txt 5 \"CINQUE\"",
            "git add note.txt",
            "git commit -m \"Fine nota\"",
            "git switch main",
            "modifica note.txt 1 \"UNO\"",
            "git add note.txt",
            "git commit -m \"Inizio nota\"",
            "git merge feature"
        ]);

        data.Add("05_MergeConConflittoRisolto",
        [
            "crea menu.txt \"Antipasto|Pizza: 10|Dolce\"",
            "git add menu.txt",
            "git commit -m \"Menu iniziale\"",
            "git switch -c feature",
            "modifica menu.txt 2 \"Pizza: 14\"",
            "git add menu.txt",
            "git commit -m \"Prezzo feature\"",
            "git switch main",
            "modifica menu.txt 2 \"Pizza: 12\"",
            "git add menu.txt",
            "git commit -m \"Prezzo main\"",
            "git merge feature",
            "risolvi menu.txt 1 entrambi",
            "git add menu.txt",
            "git commit -m \"Risolto conflitto\""
        ]);

        data.Add("06_MergeAbort",
        [
            "crea menu.txt \"Titolo|Prezzo: 10|Fine\"",
            "git add menu.txt",
            "git commit -m \"Init\"",
            "git switch -c feature",
            "crea extra.txt \"contenuto extra\"",
            "modifica menu.txt 2 \"Prezzo: 14\"",
            "git add .",
            "git commit -m \"Feature\"",
            "git switch main",
            "modifica menu.txt 2 \"Prezzo: 12\"",
            "git add menu.txt",
            "git commit -m \"Main\"",
            "crea appunti.txt \"non tracciato\"",
            "git merge feature",
            "git merge --abort"
        ]);

        data.Add("07_BranchDRifiutatoPoiForzato",
        [
            "crea a.txt \"uno|due\"",
            "git add a.txt",
            "git commit -m \"Base\"",
            "git switch -c esperimento",
            "crea b.txt \"lavoro non fuso\"",
            "git add b.txt",
            "git commit -m \"Esperimento\"",
            "git switch main",
            "git branch -d esperimento",
            "git branch -D esperimento"
        ]);

        data.Add("08_ResetSoftMixedHard",
        [
            "crea a.txt \"v1|linea2\"",
            "git add a.txt",
            "git commit -m \"Uno\"",
            "modifica a.txt 1 \"v2\"",
            "crea b.txt \"nuovo b\"",
            "git add .",
            "git commit -m \"Due\"",
            "modifica a.txt 1 \"v3\"",
            "git add a.txt",
            "git commit -m \"Tre\"",
            "git reset --soft HEAD~1",
            "git reset --mixed HEAD~1",
            "git add b.txt",
            "git commit -m \"Con b\"",
            "crea appunti.txt \"non tracciato\"",
            "git reset --hard HEAD~1"
        ]);

        data.Add("09_Revert",
        [
            "crea note.txt \"prima|seconda|terza\"",
            "git add note.txt",
            "git commit -m \"Base\"",
            "modifica note.txt 1 \"PRIMA\"",
            "git add note.txt",
            "git commit -m \"Cambia prima\"",
            "modifica note.txt 3 \"TERZA\"",
            "git add note.txt",
            "git commit -m \"Cambia terza\"",
            "git revert HEAD~1"
        ]);

        data.Add("10_RestoreFile",
        [
            "crea doc.txt \"riga alpha|riga beta|riga gamma\"",
            "git add doc.txt",
            "git commit -m \"Base\"",
            "modifica doc.txt 2 \"riga BETA_STAGED\"",
            "git add doc.txt",
            "modifica doc.txt 3 \"riga GAMMA_LAVORO\"",
            "git restore doc.txt",
            "crea temp.txt \"non tracciato\"",
            "git restore temp.txt",
            "git restore --staged doc.txt",
            "git restore doc.txt"
        ]);

        data.Add("11_RebaseSenzaConflitto",
        [
            "crea base.txt \"uno|due|tre\"",
            "git add base.txt",
            "git commit -m \"Base\"",
            "git switch -c feature",
            "crea feat1.txt \"contenuto f1\"",
            "git add feat1.txt",
            "git commit -m \"Feat 1\"",
            "crea feat2.txt \"contenuto f2\"",
            "git add feat2.txt",
            "git commit -m \"Feat 2\"",
            "git switch main",
            "modifica base.txt 2 \"DUE_MAIN\"",
            "git add base.txt",
            "git commit -m \"Main 1\"",
            "git switch feature",
            "git rebase main"
        ]);

        data.Add("12_RebaseConConflittoContinue",
        [
            "crea cfg.txt \"host=localhost|port=8080|timeout=30\"",
            "git add cfg.txt",
            "git commit -m \"Config base\"",
            "git switch -c feature",
            "modifica cfg.txt 2 \"port=9090\"",
            "git add cfg.txt",
            "git commit -m \"Porta 9090\"",
            "crea extra.txt \"nota feature\"",
            "git add extra.txt",
            "git commit -m \"Extra feature\"",
            "git switch main",
            "modifica cfg.txt 2 \"port=7070\"",
            "git add cfg.txt",
            "git commit -m \"Porta 7070\"",
            "git switch feature",
            "git rebase main",
            "risolvi cfg.txt 1 loro",
            "git add cfg.txt",
            "git rebase --continue"
        ]);

        data.Add("13_RebaseSkip",
        [
            "crea cfg.txt \"alfa|beta|gamma\"",
            "git add cfg.txt",
            "git commit -m \"Base\"",
            "git switch -c feature",
            "modifica cfg.txt 2 \"BETA_FEAT\"",
            "git add cfg.txt",
            "git commit -m \"Cambia beta feat\"",
            "crea dopo.txt \"file dopo\"",
            "git add dopo.txt",
            "git commit -m \"Dopo\"",
            "git switch main",
            "modifica cfg.txt 2 \"BETA_MAIN\"",
            "git add cfg.txt",
            "git commit -m \"Cambia beta main\"",
            "git switch feature",
            "git rebase main",
            "git rebase --skip"
        ]);

        data.Add("14_RebaseAbort",
        [
            "crea menu.txt \"Primo|Secondo: 10|Terzo\"",
            "git add menu.txt",
            "git commit -m \"Init\"",
            "git switch -c feature",
            "crea primo.txt \"file primo\"",
            "git add primo.txt",
            "git commit -m \"Primo feat\"",
            "modifica menu.txt 2 \"Secondo: 14\"",
            "git add menu.txt",
            "git commit -m \"Prezzo feat\"",
            "git switch main",
            "modifica menu.txt 2 \"Secondo: 12\"",
            "git add menu.txt",
            "git commit -m \"Prezzo main\"",
            "git switch feature",
            "crea bozza.txt \"non tracciato\"",
            "git rebase main",
            "git rebase --abort"
        ]);

        data.Add("15_CherryPickPulito",
        [
            "crea a.txt \"base uno|base due\"",
            "git add a.txt",
            "git commit -m \"Base\"",
            "git switch -c feature",
            "crea f1.txt \"primo feat\"",
            "git add f1.txt",
            "git commit -m \"Feat uno\"",
            "crea f2.txt \"secondo feat\"",
            "git add f2.txt",
            "git commit -m \"Feat due\"",
            "git switch main",
            "git cherry-pick feature"
        ]);

        data.Add("16_CherryPickConConflittoContinue",
        [
            "crea a.txt \"riga A|riga B|riga C\"",
            "git add a.txt",
            "git commit -m \"Base\"",
            "git switch -c feature",
            "modifica a.txt 2 \"riga B feat\"",
            "git add a.txt",
            "git commit -m \"Feat B\"",
            "git switch main",
            "modifica a.txt 2 \"riga B main\"",
            "git add a.txt",
            "git commit -m \"Main B\"",
            "git cherry-pick feature",
            "risolvi a.txt 1 entrambi",
            "git add a.txt",
            "git cherry-pick --continue"
        ]);

        data.Add("17_CherryPickAbort",
        [
            "crea a.txt \"uno|due|tre\"",
            "git add a.txt",
            "git commit -m \"Base\"",
            "git switch -c feature",
            "modifica a.txt 2 \"due feat\"",
            "git add a.txt",
            "git commit -m \"Feat\"",
            "git switch main",
            "modifica a.txt 2 \"due main\"",
            "git add a.txt",
            "git commit -m \"Main\"",
            "crea nota.txt \"non tracciato\"",
            "git cherry-pick feature",
            "git cherry-pick --abort"
        ]);

        data.Add("18_CommitAmend",
        [
            "crea a.txt \"v1|v2\"",
            "git add a.txt",
            "git commit -m \"Base\"",
            "modifica a.txt 1 \"v1_corretta\"",
            "git add a.txt",
            "git commit -m \"Bozza\"",
            "crea b.txt \"dimenticato\"",
            "git add b.txt",
            "git commit --amend -m \"Commit completo\""
        ]);

        data.Add("19_SquashResetSoftECommit",
        [
            "crea a.txt \"inizio\"",
            "git add a.txt",
            "git commit -m \"Base\"",
            "crea f1.txt \"passo 1\"",
            "git add f1.txt",
            "git commit -m \"Passo 1\"",
            "crea f2.txt \"passo 2\"",
            "git add f2.txt",
            "git commit -m \"Passo 2\"",
            "git reset --soft HEAD~2",
            "git commit -m \"Squash 1 e 2\""
        ]);

        data.Add("20_CheckoutHeadStaccatoESwitchC",
        [
            "crea a.txt \"uno\"",
            "git add a.txt",
            "git commit -m \"Primo\"",
            "crea b.txt \"due\"",
            "git add b.txt",
            "git commit -m \"Secondo\"",
            "git checkout HEAD~1",
            "crea fix.txt \"sul ramo nuovo\"",
            "git add fix.txt",
            "git commit -m \"Fix da staccato\"",
            "git switch -c hotfix"
        ]);

        return data;
    }

    [Theory]
    [MemberData(nameof(SequenzeDiProva))]
    public void SequenzaDiProva_ComeGitVero(string nome, string[] righe)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nome);
        using var esecutore = new EsecutoreGitVero();
        esecutore.EseguiSequenza(righe, verificaOgniRiga: true);
    }

    [Theory]
    [MemberData(nameof(GitCoerenzaTests.FileLivelli), MemberType = typeof(GitCoerenzaTests))]
    public void Livello_ComeGitVero(string percorsoRelativo)
    {
        if (string.IsNullOrEmpty(percorsoRelativo)) return;

        string path = Path.Combine(LaboratorioCoerenzaTests.Radice(), percorsoRelativo);
        var livello = JsonSerializer.Deserialize<LivelloGit>(File.ReadAllText(path), StorageService.OpzioniLettura)
            ?? throw new InvalidOperationException($"Livello nullo in {percorsoRelativo}");

        using var esecutore = new EsecutoreGitVero();
        esecutore.EseguiSequenza(livello.Preparazione, verificaOgniRiga: false);
        esecutore.EseguiSequenza(livello.Soluzione, verificaOgniRiga: false);
    }
}
