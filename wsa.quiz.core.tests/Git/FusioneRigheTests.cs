using Wsa.Quiz.Core.Services.Git;

namespace Wsa.Quiz.Core.Tests.Git;

public class FusioneRigheTests
{
    [Fact]
    public void Fondi_RigheDiverse_NessunConflitto()
    {
        var baseRighe = new[] { "uno", "due", "tre" };
        var nostro = new[] { "UNO", "due", "tre" };
        var loro = new[] { "uno", "due", "TRE" };

        var res = FusioneRighe.Fondi(baseRighe, nostro, loro);

        Assert.False(res.Conflitto);
        Assert.Single(res.Blocchi);
        Assert.False(res.Blocchi[0].EConflitto);
        Assert.Equal(new[] { "UNO", "due", "TRE" }, res.Blocchi[0].Comune);
    }

    [Fact]
    public void Fondi_StesseRighe_Conflitto()
    {
        var baseRighe = new[] { "inizio", "prezzo: 10", "fine" };
        var nostro = new[] { "inizio", "prezzo: 12", "fine" };
        var loro = new[] { "inizio", "prezzo: 14", "fine" };

        var res = FusioneRighe.Fondi(baseRighe, nostro, loro);

        Assert.True(res.Conflitto);
        Assert.Equal(3, res.Blocchi.Count);

        Assert.False(res.Blocchi[0].EConflitto);
        Assert.Equal(new[] { "inizio" }, res.Blocchi[0].Comune);

        Assert.True(res.Blocchi[1].EConflitto);
        Assert.Null(res.Blocchi[1].Comune);
        Assert.Equal(new[] { "prezzo: 12" }, res.Blocchi[1].Nostro);
        Assert.Equal(new[] { "prezzo: 14" }, res.Blocchi[1].Loro);

        Assert.False(res.Blocchi[2].EConflitto);
        Assert.Equal(new[] { "fine" }, res.Blocchi[2].Comune);
    }

    [Fact]
    public void Fondi_UnLatoSolo_PrendeQuelLato()
    {
        var baseRighe = new[] { "riga 1", "riga 2" };
        var nostro = new[] { "riga 1", "riga 2" };
        var loro = new[] { "riga 1", "riga 2", "riga 3" };

        var res = FusioneRighe.Fondi(baseRighe, nostro, loro);

        Assert.False(res.Conflitto);
        Assert.Single(res.Blocchi);
        Assert.Equal(new[] { "riga 1", "riga 2", "riga 3" }, res.Blocchi[0].Comune);
    }

    [Fact]
    public void Fondi_EntrambiStessaModifica_NessunConflitto()
    {
        var baseRighe = new[] { "a", "b", "c" };
        var nostro = new[] { "a", "B", "c" };
        var loro = new[] { "a", "B", "c" };

        var res = FusioneRighe.Fondi(baseRighe, nostro, loro);

        Assert.False(res.Conflitto);
        Assert.Single(res.Blocchi);
        Assert.Equal(new[] { "a", "B", "c" }, res.Blocchi[0].Comune);
    }

    [Fact]
    public void Fondi_RigheAdiacentiModificate_ConflittoComeGit()
    {
        var baseRighe = new[] { "riga 1", "riga 2", "riga 3" };
        var nostro = new[] { "riga 1 nostra", "riga 2", "riga 3" };
        var loro = new[] { "riga 1", "riga 2 loro", "riga 3" };

        var res = FusioneRighe.Fondi(baseRighe, nostro, loro);

        Assert.True(res.Conflitto);
        Assert.Equal(2, res.Blocchi.Count);
        Assert.True(res.Blocchi[0].EConflitto);
        Assert.Equal(new[] { "riga 1 nostra", "riga 2" }, res.Blocchi[0].Nostro);
        Assert.Equal(new[] { "riga 1", "riga 2 loro" }, res.Blocchi[0].Loro);
        Assert.Equal(new[] { "riga 3" }, res.Blocchi[1].Comune);
    }

    [Fact]
    public void Fondi_InserimentoStessaPosizioneDiverso_Conflitto()
    {
        var baseRighe = new[] { "sopra", "sotto" };
        var nostro = new[] { "sopra", "nostra", "sotto" };
        var loro = new[] { "sopra", "loro", "sotto" };

        var res = FusioneRighe.Fondi(baseRighe, nostro, loro);

        Assert.True(res.Conflitto);
        Assert.Equal(3, res.Blocchi.Count);
        Assert.Equal(new[] { "sopra" }, res.Blocchi[0].Comune);
        Assert.True(res.Blocchi[1].EConflitto);
        Assert.Equal(new[] { "nostra" }, res.Blocchi[1].Nostro);
        Assert.Equal(new[] { "loro" }, res.Blocchi[1].Loro);
        Assert.Equal(new[] { "sotto" }, res.Blocchi[2].Comune);
    }

    [Fact]
    public void Fondi_EliminaVsModifica_ConflittoConLatoVuoto()
    {
        var baseRighe = new[] { "a", "b", "c" };
        var nostro = new[] { "a", "c" };
        var loro = new[] { "a", "B", "c" };

        var res = FusioneRighe.Fondi(baseRighe, nostro, loro);

        Assert.True(res.Conflitto);
        Assert.Equal(3, res.Blocchi.Count);
        Assert.Equal(new[] { "a" }, res.Blocchi[0].Comune);
        Assert.True(res.Blocchi[1].EConflitto);
        Assert.Empty(res.Blocchi[1].Nostro!);
        Assert.Equal(new[] { "B" }, res.Blocchi[1].Loro);
        Assert.Equal(new[] { "c" }, res.Blocchi[2].Comune);
    }

    [Fact]
    public void Fondi_ConflittoConPrefissoComuneNellaRegione_RaffinaComeGit()
    {
        var baseRighe = new[] { "vecchio 1", "vecchio 2" };
        var nostro = new[] { "titolo comune", "corpo nostro" };
        var loro = new[] { "titolo comune", "corpo loro" };

        var res = FusioneRighe.Fondi(baseRighe, nostro, loro);

        Assert.True(res.Conflitto);
        Assert.Equal(2, res.Blocchi.Count);
        Assert.Equal(new[] { "titolo comune" }, res.Blocchi[0].Comune);
        Assert.True(res.Blocchi[1].EConflitto);
        Assert.Equal(new[] { "corpo nostro" }, res.Blocchi[1].Nostro);
        Assert.Equal(new[] { "corpo loro" }, res.Blocchi[1].Loro);
    }

    [Fact]
    public void Fondi_ConflittiSeparatiDaTreRighe_SiUnisconoInUnBlocco()
    {
        // Come git (xdl_simplify_non_conflicts): conflitti separati da <= 3 righe
        // comuni diventano un solo blocco che include le righe in mezzo.
        var baseRighe = new[] { "r1", "r2", "r3", "r4", "r5" };
        var nostro = new[] { "r1-O", "r2", "r3", "r4-O", "r5" };
        var loro = new[] { "r1-T", "r2", "r3", "r4-T", "r5" };

        var res = FusioneRighe.Fondi(baseRighe, nostro, loro);

        Assert.True(res.Conflitto);
        Assert.Equal(2, res.Blocchi.Count);
        Assert.True(res.Blocchi[0].EConflitto);
        Assert.Equal(new[] { "r1-O", "r2", "r3", "r4-O" }, res.Blocchi[0].Nostro);
        Assert.Equal(new[] { "r1-T", "r2", "r3", "r4-T" }, res.Blocchi[0].Loro);

        Assert.False(res.Blocchi[1].EConflitto);
        Assert.Equal(new[] { "r5" }, res.Blocchi[1].Comune);
    }

    [Fact]
    public void Fondi_ConflittiSeparatiDaQuattroRighe_RestanoBlocchiDistinti()
    {
        var baseRighe = new[] { "r1", "r2", "r3", "r4", "r5", "r6", "r7" };
        var nostro = new[] { "r1-O", "r2", "r3", "r4", "r5", "r6-O", "r7" };
        var loro = new[] { "r1-T", "r2", "r3", "r4", "r5", "r6-T", "r7" };

        var res = FusioneRighe.Fondi(baseRighe, nostro, loro);

        Assert.True(res.Conflitto);
        Assert.Equal(4, res.Blocchi.Count);
        Assert.True(res.Blocchi[0].EConflitto);
        Assert.Equal(new[] { "r1-O" }, res.Blocchi[0].Nostro);
        Assert.Equal(new[] { "r1-T" }, res.Blocchi[0].Loro);

        Assert.False(res.Blocchi[1].EConflitto);
        Assert.Equal(new[] { "r2", "r3", "r4", "r5" }, res.Blocchi[1].Comune);

        Assert.True(res.Blocchi[2].EConflitto);
        Assert.Equal(new[] { "r6-O" }, res.Blocchi[2].Nostro);
        Assert.Equal(new[] { "r6-T" }, res.Blocchi[2].Loro);

        Assert.False(res.Blocchi[3].EConflitto);
        Assert.Equal(new[] { "r7" }, res.Blocchi[3].Comune);
    }

    [Fact]
    public void Fondi_ModificaDiUnLatoFraDueConflitti_RestanoSeparati()
    {
        // Come git (verificato con git merge-file): la cancellazione di r3 da un lato solo
        // è una modifica a sé e impedisce di riunire i due conflitti vicini.
        var baseRighe = new[] { "r1", "r2", "r3", "r4", "r5", "r6" };
        var nostro = new[] { "r2", "r4", "r6" };
        var loro = new[] { "r1-T", "r2", "r3", "r4", "nuova", "r5", "r6" };

        var res = FusioneRighe.Fondi(baseRighe, nostro, loro);

        var conflitti = res.Blocchi.Where(b => b.EConflitto).ToList();
        Assert.Equal(2, conflitti.Count);
        Assert.Empty(conflitti[0].Nostro!);
        Assert.Equal(new[] { "r1-T" }, conflitti[0].Loro);
        Assert.Empty(conflitti[1].Nostro!);
        Assert.Equal(new[] { "nuova", "r5" }, conflitti[1].Loro);
    }
}
