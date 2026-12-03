using System.Globalization;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;
using Wsa.Quiz.Core.Risorse;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.Core.Tests;

public class EtichetteArchTests
{
    [Fact]
    public void LabArchNome_PresenteInItEEn()
    {
        string risorse = Path.Combine(LaboratorioCoerenzaTests.Radice(), "wsa.quiz.core", "Risorse");
        foreach (var file in new[] { "Strings.resx", "Strings.en.resx" })
        {
            string testo = File.ReadAllText(Path.Combine(risorse, file));
            Assert.Contains("name=\"Lab_Arch_Nome\"", testo);
        }

        Assert.Equal("Architettura", Strings.ResourceManager.GetString("Lab_Arch_Nome", CultureInfo.GetCultureInfo("it")));
        Assert.Equal("Architecture", Strings.ResourceManager.GetString("Lab_Arch_Nome", CultureInfo.GetCultureInfo("en")));
    }

    [Fact]
    public void MateriaECategoria_ArchitetturaInInglese_TradotteECodiceInvariato()
    {
        var culturaPrecedente = Strings.Culture;
        try
        {
            var en = CultureInfo.GetCultureInfo("en");
            Strings.Culture = en;
            var etichette = new EtichetteContenuti();

            Assert.Equal($"Architecture · {Strings.Lab_ModoLaboratorio}", etichette.Materia(ArchitetturaService.MateriaNome));
            Assert.Equal("Architecture · Lab", etichette.Materia("Architettura · Laboratorio"));
            Assert.Equal($"C# · {Strings.Lab_ModoLaboratorio}", etichette.Materia("C# · Laboratorio"));

            string? spofEn = Strings.ResourceManager.GetString(
                $"Lab_DifettoArch_{TipiDifettoArch.PuntoSingoloGuasto}", en);
            Assert.False(string.IsNullOrWhiteSpace(spofEn));
            Assert.Equal(spofEn, etichette.Categoria("Architettura · Laboratorio", "Punto singolo di guasto"));

            foreach (var tipo in TipiDifettoArch.Tutti)
            {
                string canonica = TipiDifettoArch.EtichettaCanonica(tipo);
                string? attesaEn = Strings.ResourceManager.GetString($"Lab_DifettoArch_{tipo}", en);
                Assert.False(string.IsNullOrWhiteSpace(attesaEn));
                Assert.Equal(attesaEn, etichette.Categoria(ArchitetturaService.MateriaNome, canonica));
            }

            // Il Laboratorio di codice continua a risolvere le sole categorie TipiDifetto
            Assert.Equal(
                TipiDifetto.Etichetta(TipiDifetto.DivisioneIntera),
                etichette.Categoria("C# · Laboratorio", "Divisione intera"));
            Assert.Equal(
                "Punto singolo di guasto",
                etichette.Categoria("C# · Laboratorio", "Punto singolo di guasto"));

            // Categoria non riconosciuta restituisce la chiave originale
            Assert.Equal(
                "Categoria sconosciuta",
                etichette.Categoria("Architettura · Laboratorio", "Categoria sconosciuta"));
        }
        finally
        {
            Strings.Culture = culturaPrecedente;
        }
    }

    [Fact]
    public void MateriaECategoria_ArchitetturaInItaliano_RestanoCanoniche()
    {
        var culturaPrecedente = Strings.Culture;
        try
        {
            Strings.Culture = CultureInfo.GetCultureInfo("it");
            var etichette = new EtichetteContenuti();

            Assert.Equal("Architettura · Laboratorio", etichette.Materia("Architettura · Laboratorio"));
            Assert.Equal(
                "Punto singolo di guasto",
                etichette.Categoria("Architettura · Laboratorio", "Punto singolo di guasto"));
            Assert.Equal(
                "Divisione intera",
                etichette.Categoria("C# · Laboratorio", "Divisione intera"));
        }
        finally
        {
            Strings.Culture = culturaPrecedente;
        }
    }
}
