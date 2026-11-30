using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.Core.Tests;

public sealed class RipresaPausaLabTests
{
    private static PausaLaboratorio CreaPausa(
        List<string>? coppie = null,
        int indiceScheda = 2,
        string linguaggio = "cs") =>
        new()
        {
            Linguaggio = linguaggio,
            Livello = LivelliLab.Base,
            Coppie = coppie ?? ["a/v1", "b/v1", "c/v1", "d/v1"],
            IndiceScheda = indiceScheda
        };

    private static List<SchedaLab> Schede(params string[] ids) =>
        ids.Select(id => new SchedaLab
        {
            Id = id,
            Linguaggio = "cs",
            Varianti = [new VarianteLab { Id = "v1" }]
        }).ToList();

    [Fact]
    public void RicostruisciPausa_TuttePresenti_Invariata()
    {
        var pausa = CreaPausa();

        var (coppie, indice, nome) = LaboratorioService.RicostruisciPausa(pausa, Schede("a", "b", "c", "d"));

        Assert.Equal(4, coppie.Count);
        Assert.Equal(2, indice);
        Assert.Equal("C#", nome);
        Assert.Equal("c", coppie[indice].Scheda.Id);
    }

    [Fact]
    public void RicostruisciPausa_MancaSvolta_IndiceScala()
    {
        var pausa = CreaPausa();

        var (coppie, indice, _) = LaboratorioService.RicostruisciPausa(pausa, Schede("b", "c", "d"));

        Assert.Equal(3, coppie.Count);
        Assert.Equal(1, indice);
        Assert.Equal("c", coppie[indice].Scheda.Id);
    }

    [Fact]
    public void RicostruisciPausa_MancaCorrente_RiprendeDallaSuccessiva()
    {
        var pausa = CreaPausa();

        var (coppie, indice, _) = LaboratorioService.RicostruisciPausa(pausa, Schede("a", "b", "d"));

        Assert.Equal(3, coppie.Count);
        Assert.Equal(2, indice);
        Assert.Equal("d", coppie[indice].Scheda.Id);
    }

    [Fact]
    public void RicostruisciPausa_MancanoTutteLeDaSvolgere_Orfana()
    {
        var pausa = CreaPausa();

        Assert.Throws<InvalidOperationException>(() =>
            LaboratorioService.RicostruisciPausa(pausa, Schede("a", "b")));
    }

    [Fact]
    public void RicostruisciPausa_NessunaPresente_Orfana()
    {
        var pausa = CreaPausa();

        Assert.Throws<InvalidOperationException>(() =>
            LaboratorioService.RicostruisciPausa(pausa, []));
    }

    [Fact]
    public void RicostruisciPausa_VoceMalformata_Orfana()
    {
        var pausa = CreaPausa(coppie: ["a/v1", "senzaslash", "c/v1", "d/v1"], indiceScheda: 2);

        Assert.Throws<InvalidOperationException>(() =>
            LaboratorioService.RicostruisciPausa(pausa, Schede("a", "b", "c", "d")));
    }
}
