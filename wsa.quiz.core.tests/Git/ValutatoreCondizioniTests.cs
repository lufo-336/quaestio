using System.Globalization;
using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Risorse;
using Wsa.Quiz.Core.Services.Git;

namespace Wsa.Quiz.Core.Tests.Git;

public class ValutatoreCondizioniTests
{
    private static CondizioneGit Cond(string tipo, params string[] args) =>
        new() { Tipo = tipo, Argomenti = args.ToList() };

    private static RepoSimulato RepoBaseConDueCommit()
    {
        var r = new RepoSimulato();
        Assert.True(r.Esegui("crea a.txt \"uno|due\"").Ok);
        Assert.True(r.Esegui("git add a.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C1\"").Ok);
        Assert.True(r.Esegui("crea b.txt \"tre\"").Ok);
        Assert.True(r.Esegui("git add b.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C2\"").Ok);
        return r;
    }

    [Fact]
    public void SuBranch_VeroEFalso()
    {
        var r = RepoBaseConDueCommit();
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("SuBranch", "main")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("SuBranch", "feature")));

        Assert.True(r.Esegui("git switch --detach HEAD").Ok);
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("SuBranch", "main")));
    }

    [Fact]
    public void HeadStaccato_VeroEFalso()
    {
        var r = RepoBaseConDueCommit();
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("HeadStaccato")));

        Assert.True(r.Esegui("git switch --detach C1").Ok);
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("HeadStaccato")));
    }

    [Fact]
    public void BranchEsisteENonEsiste_VeroEFalso()
    {
        var r = RepoBaseConDueCommit();
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("BranchEsiste", "main")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("BranchEsiste", "feature")));
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("BranchNonEsiste", "feature")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("BranchNonEsiste", "main")));

        Assert.True(r.Esegui("git branch feature").Ok);
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("BranchEsiste", "feature")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("BranchNonEsiste", "feature")));
    }

    [Fact]
    public void BranchPuntaA_VeroEFalso()
    {
        var r = RepoBaseConDueCommit();
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("BranchPuntaA", "main", "C2")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("BranchPuntaA", "main", "C1")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("BranchPuntaA", "feature", "C2")));
    }

    [Fact]
    public void StessoCommit_VeroEFalso()
    {
        var r = RepoBaseConDueCommit();
        Assert.True(r.Esegui("git branch feature").Ok);
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("StessoCommit", "main", "feature")));
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("StessoCommit", "HEAD", "main")));

        Assert.True(r.Esegui("git switch feature").Ok);
        Assert.True(r.Esegui("crea c.txt \"quattro\"").Ok);
        Assert.True(r.Esegui("git add c.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C3\"").Ok);

        Assert.False(ValutatoreCondizioni.Vera(r, Cond("StessoCommit", "main", "feature")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("StessoCommit", "main", "inesistente")));
    }

    [Fact]
    public void BranchContieneModifiche_CopiaC3Primo_Vale()
    {
        var r = new RepoSimulato();
        Assert.True(r.Esegui("crea a.txt \"uno\"").Ok);
        Assert.True(r.Esegui("git add a.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C1\"").Ok);

        Assert.True(r.Esegui("git switch -c feature").Ok);
        Assert.True(r.Esegui("crea f1.txt \"f1\"").Ok);
        Assert.True(r.Esegui("git add f1.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C2\"").Ok);
        Assert.True(r.Esegui("crea f2.txt \"f2\"").Ok);
        Assert.True(r.Esegui("git add f2.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C3\"").Ok);

        Assert.True(r.Esegui("git switch main").Ok);
        Assert.True(r.Esegui("crea m1.txt \"m1\"").Ok);
        Assert.True(r.Esegui("git add m1.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C4\"").Ok);

        Assert.False(ValutatoreCondizioni.Vera(r, Cond("BranchContieneModifiche", "main", "C3")));
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("BranchNonContieneModifiche", "main", "C3")));

        Assert.True(r.Esegui("git switch feature").Ok);
        Assert.True(r.Esegui("git rebase main").Ok); // C2′, C3′ su C4

        Assert.True(ValutatoreCondizioni.Vera(r, Cond("BranchContieneModifiche", "feature", "C2", "C3", "C4")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("BranchNonContieneModifiche", "feature", "C3")));
    }

    [Fact]
    public void BranchContieneModifiche_DopoRevert_Falsa()
    {
        var r = RepoBaseConDueCommit();
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("BranchContieneModifiche", "main", "C2")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("BranchNonContieneModifiche", "main", "C2")));

        Assert.True(r.Esegui("git revert C2").Ok); // C3

        Assert.False(ValutatoreCondizioni.Vera(r, Cond("BranchContieneModifiche", "main", "C2")));
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("BranchNonContieneModifiche", "main", "C2")));
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("BranchContieneModifiche", "main", "C1")));

        // Se si fa cherry-pick di C2 dopo il revert, la modifica torna attiva
        Assert.True(r.Esegui("git cherry-pick C2").Ok); // C2′
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("BranchContieneModifiche", "main", "C2")));
    }

    [Fact]
    public void CommitInStoria_OriginaleVale_CopiaNonVale()
    {
        var r = new RepoSimulato();
        Assert.True(r.Esegui("crea a.txt \"uno\"").Ok);
        Assert.True(r.Esegui("git add a.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C1\"").Ok);
        Assert.True(r.Esegui("git switch -c feature").Ok);
        Assert.True(r.Esegui("crea f.txt \"f\"").Ok);
        Assert.True(r.Esegui("git add f.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C2\"").Ok);

        Assert.True(r.Esegui("git switch main").Ok);
        Assert.True(r.Esegui("crea m.txt \"m\"").Ok);
        Assert.True(r.Esegui("git add m.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C3\"").Ok);

        Assert.True(r.Esegui("git switch feature").Ok);
        Assert.True(r.Esegui("git rebase main").Ok); // C2′

        Assert.False(ValutatoreCondizioni.Vera(r, Cond("CommitInStoria", "feature", "C2")));
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("CommitInStoria", "feature", "C2\u2032")));
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("CommitInStoria", "feature", "C3")));
    }

    [Fact]
    public void ModificaAnnullata_DistingueRevertDaReset()
    {
        var rRevert = RepoBaseConDueCommit();
        Assert.False(ValutatoreCondizioni.Vera(rRevert, Cond("ModificaAnnullata", "main", "C2")));
        Assert.True(rRevert.Esegui("git revert C2").Ok);
        Assert.True(ValutatoreCondizioni.Vera(rRevert, Cond("ModificaAnnullata", "main", "C2")));

        var rReset = RepoBaseConDueCommit();
        Assert.True(rReset.Esegui("git reset --hard C1").Ok);
        Assert.False(ValutatoreCondizioni.Vera(rReset, Cond("ModificaAnnullata", "main", "C2")));
        Assert.False(ValutatoreCondizioni.Vera(rReset, Cond("CommitInStoria", "main", "C2")));
    }

    [Fact]
    public void StoriaLineare_VeroEFalso()
    {
        var r = new RepoSimulato();
        Assert.True(r.Esegui("crea a.txt \"uno\"").Ok);
        Assert.True(r.Esegui("git add a.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C1\"").Ok);
        Assert.True(r.Esegui("git switch -c feature").Ok);
        Assert.True(r.Esegui("crea f.txt \"f\"").Ok);
        Assert.True(r.Esegui("git add f.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C2\"").Ok);

        Assert.True(r.Esegui("git switch main").Ok);
        Assert.True(r.Esegui("crea m.txt \"m\"").Ok);
        Assert.True(r.Esegui("git add m.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C3\"").Ok);

        Assert.True(ValutatoreCondizioni.Vera(r, Cond("StoriaLineare", "main")));

        Assert.True(r.Esegui("git merge feature").Ok); // C4 (merge commit)
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("StoriaLineare", "main")));
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("StoriaLineare", "feature")));
    }

    [Fact]
    public void NumeroCommit_VeroEFalso_EContaTuttiIGenitori()
    {
        var rVuoto = new RepoSimulato();
        Assert.True(ValutatoreCondizioni.Vera(rVuoto, Cond("NumeroCommit", "main", "0")));
        Assert.False(ValutatoreCondizioni.Vera(rVuoto, Cond("NumeroCommit", "main", "1")));
        Assert.False(ValutatoreCondizioni.Vera(rVuoto, Cond("NumeroCommit", "feature", "0")));

        var r = new RepoSimulato();
        Assert.True(r.Esegui("crea a.txt \"uno\"").Ok);
        Assert.True(r.Esegui("git add a.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C1\"").Ok);
        Assert.True(r.Esegui("git switch -c feature").Ok);
        Assert.True(r.Esegui("crea f.txt \"f\"").Ok);
        Assert.True(r.Esegui("git add f.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C2\"").Ok);
        Assert.True(r.Esegui("git switch main").Ok);
        Assert.True(r.Esegui("crea m.txt \"m\"").Ok);
        Assert.True(r.Esegui("git add m.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C3\"").Ok);
        Assert.True(r.Esegui("git merge feature").Ok); // C4: raggiungibili = C4, C3, C2, C1 = 4

        Assert.True(ValutatoreCondizioni.Vera(r, Cond("NumeroCommit", "main", "4")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("NumeroCommit", "main", "3")));
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("NumeroCommit", "feature", "2")));
    }

    [Fact]
    public void Pulito_VeroEFalso()
    {
        var r = RepoBaseConDueCommit();
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("Pulito")));

        Assert.True(r.Esegui("crea non_tracciato.txt \"x\"").Ok);
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("Pulito")));
        Assert.True(r.Esegui("elimina non_tracciato.txt").Ok);
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("Pulito")));

        Assert.True(r.Esegui("modifica a.txt 1 \"UNO\"").Ok);
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("Pulito")));

        Assert.True(r.Esegui("git add a.txt").Ok);
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("Pulito")));

        Assert.True(r.Esegui("git commit -m \"C3\"").Ok);
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("Pulito")));
    }

    [Fact]
    public void InStaging_ModificatoNonInStaging_NonTracciato_FileNonEsiste_VeroEFalso()
    {
        var r = RepoBaseConDueCommit();

        // NonTracciato + FileNonEsiste
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("FileNonEsiste", "nuovo.txt")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("FileNonEsiste", "a.txt")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("NonTracciato", "nuovo.txt")));

        Assert.True(r.Esegui("crea nuovo.txt \"riga\"").Ok);
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("NonTracciato", "nuovo.txt")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("FileNonEsiste", "nuovo.txt")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("InStaging", "nuovo.txt")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("ModificatoNonInStaging", "nuovo.txt")));

        // InStaging
        Assert.True(r.Esegui("git add nuovo.txt").Ok);
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("NonTracciato", "nuovo.txt")));
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("InStaging", "nuovo.txt")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("ModificatoNonInStaging", "nuovo.txt")));

        // ModificatoNonInStaging + ModificatoEInStaging (vale sia InStaging sia ModificatoNonInStaging)
        Assert.True(r.Esegui("modifica nuovo.txt 1 \"riga 2\"").Ok);
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("InStaging", "nuovo.txt")));
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("ModificatoNonInStaging", "nuovo.txt")));

        // Solo ModificatoNonInStaging su file già tracciato
        Assert.True(r.Esegui("modifica a.txt 1 \"mod\"").Ok);
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("ModificatoNonInStaging", "a.txt")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("InStaging", "a.txt")));
    }

    [Fact]
    public void FileContiene_ZoneLavoroStagingHead_VeroEFalso()
    {
        var r = new RepoSimulato();
        Assert.True(r.Esegui("crea menu.txt \"Titolo|Prezzo: 10\"").Ok);
        Assert.True(r.Esegui("git add menu.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"Base\"").Ok);

        Assert.True(r.Esegui("modifica menu.txt 2 \"Prezzo: 12\"").Ok);
        Assert.True(r.Esegui("git add menu.txt").Ok);
        Assert.True(r.Esegui("modifica menu.txt 2 \"Prezzo: 14\"").Ok);

        Assert.True(ValutatoreCondizioni.Vera(r, Cond("FileContiene", "menu.txt", "Prezzo: 14", "lavoro")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("FileContiene", "menu.txt", "Prezzo: 12", "lavoro")));

        Assert.True(ValutatoreCondizioni.Vera(r, Cond("FileContiene", "menu.txt", "Prezzo: 12", "staging")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("FileContiene", "menu.txt", "Prezzo: 14", "staging")));

        Assert.True(ValutatoreCondizioni.Vera(r, Cond("FileContiene", "menu.txt", "Prezzo: 10", "HEAD")));
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("FileContiene", "menu.txt", "Prezzo: 12", "HEAD")));

        Assert.False(ValutatoreCondizioni.Vera(r, Cond("FileContiene", "mancante.txt", "Prezzo", "lavoro")));
    }

    [Fact]
    public void NessunaOperazioneInCorso_VeroEFalso()
    {
        var r = new RepoSimulato();
        Assert.True(r.Esegui("crea f.txt \"base\"").Ok);
        Assert.True(r.Esegui("git add f.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C1\"").Ok);

        Assert.True(r.Esegui("git switch -c feat").Ok);
        Assert.True(r.Esegui("modifica f.txt 1 \"feat\"").Ok);
        Assert.True(r.Esegui("git add f.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C2\"").Ok);

        Assert.True(r.Esegui("git switch main").Ok);
        Assert.True(r.Esegui("modifica f.txt 1 \"main\"").Ok);
        Assert.True(r.Esegui("git add f.txt").Ok);
        Assert.True(r.Esegui("git commit -m \"C3\"").Ok);

        Assert.True(ValutatoreCondizioni.Vera(r, Cond("NessunaOperazioneInCorso")));

        Assert.True(r.Esegui("git merge feat").Ok);
        Assert.Equal(OperazioneGit.Merge, r.Operazione);
        Assert.False(ValutatoreCondizioni.Vera(r, Cond("NessunaOperazioneInCorso")));

        Assert.True(r.Esegui("git merge --abort").Ok);
        Assert.True(ValutatoreCondizioni.Vera(r, Cond("NessunaOperazioneInCorso")));
    }

    [Fact]
    public void TipoSconosciutoOArgomentiSbagliati_VerificaSegnalaEVeraRestituisceFalse()
    {
        var r = RepoBaseConDueCommit();

        CondizioneGit[] invalide =
        [
            Cond("CondizioneInesistente", "main"),
            Cond("SuBranch"),
            Cond("SuBranch", "main", "extra"),
            Cond("HeadStaccato", "main"),
            Cond("Pulito", "a.txt"),
            Cond("NessunaOperazioneInCorso", "x"),
            Cond("BranchContieneModifiche", "main"),
            Cond("BranchNonContieneModifiche", "main"),
            Cond("NumeroCommit", "main", "abc"),
            Cond("NumeroCommit", "main", "-1"),
            Cond("FileContiene", "a.txt", "uno", "remoto"),
            Cond("FileContiene", "a.txt", "uno"),
            Cond("", "main")
        ];

        foreach (var c in invalide)
        {
            Assert.NotNull(ValutatoreCondizioni.Verifica(c));
            Assert.False(ValutatoreCondizioni.Vera(r, c));
            _ = ValutatoreCondizioni.Testo(c);
        }

        Assert.NotNull(ValutatoreCondizioni.Verifica(null));
        Assert.False(ValutatoreCondizioni.Vera(r, null));
        Assert.False(ValutatoreCondizioni.Vera(null, Cond("Pulito")));
        Assert.Equal(string.Empty, ValutatoreCondizioni.Testo(null));
    }

    [Fact]
    public void Testo_TuttiITipiValidi_LocalizzatiItEdEn()
    {
        CondizioneGit[] valide =
        [
            Cond("SuBranch", "main"),
            Cond("HeadStaccato"),
            Cond("BranchEsiste", "feature"),
            Cond("BranchNonEsiste", "feature"),
            Cond("BranchPuntaA", "main", "C2"),
            Cond("StessoCommit", "main", "feature"),
            Cond("BranchContieneModifiche", "main", "C3", "C4"),
            Cond("BranchNonContieneModifiche", "main", "C5"),
            Cond("CommitInStoria", "main", "C2"),
            Cond("ModificaAnnullata", "main", "C2"),
            Cond("StoriaLineare", "main"),
            Cond("NumeroCommit", "main", "3"),
            Cond("Pulito"),
            Cond("InStaging", "a.txt"),
            Cond("ModificatoNonInStaging", "a.txt"),
            Cond("NonTracciato", "a.txt"),
            Cond("FileNonEsiste", "a.txt"),
            Cond("FileContiene", "a.txt", "ciao", "staging"),
            Cond("NessunaOperazioneInCorso")
        ];

        var en = CultureInfo.GetCultureInfo("en");
        foreach (var c in valide)
        {
            Assert.Null(ValutatoreCondizioni.Verifica(c));
            string testo = ValutatoreCondizioni.Testo(c);
            Assert.False(string.IsNullOrWhiteSpace(testo));

            string chiave = $"Git_Cond_{c.Tipo}";
            string? risEn = Strings.ResourceManager.GetString(chiave, en);
            Assert.False(string.IsNullOrWhiteSpace(risEn), $"Chiave '{chiave}' mancante in Strings.en.resx");
        }

        var conTestoCustom = new CondizioneGit
        {
            Tipo = "Pulito",
            Argomenti = [],
            Testo = "Custom translated text"
        };
        Assert.Equal("Custom translated text", ValutatoreCondizioni.Testo(conTestoCustom));
    }
}
