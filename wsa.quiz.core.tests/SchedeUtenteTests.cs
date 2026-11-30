using System.Text.Json;
using System.Text.Json.Serialization;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.Core.Tests;

public sealed class SchedeUtenteTests : IDisposable
{
    private static readonly JsonSerializerOptions OpzioniSerializzazione = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly string _tempDir;
    private readonly ContenutiUtenteService _service;

    public SchedeUtenteTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"quaestio-schede-utente-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _service = new ContenutiUtenteService(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private static string JsonValido(
        string id = "mia-scheda",
        string linguaggio = "cs",
        string titolo = "Mia scheda")
    {
        var scheda = new SchedaLab
        {
            Id = id,
            Titolo = titolo,
            Livello = LivelliLab.Base,
            Requisito = "Restituisce il doppio del numero.",
            Chiamata = "Console.WriteLine(Doppio(3));",
            Linguaggio = linguaggio,
            CodiceSano = new List<string>
            {
                "int Doppio(int x)",
                "{",
                "    return x * 2;",
                "}"
            },
            Varianti = new List<VarianteLab>
            {
                new()
                {
                    Id = "v1",
                    Righe = new List<string>
                    {
                        "int Doppio(int x)",
                        "{",
                        "    return x + 2;",
                        "}"
                    },
                    Output = new List<string> { "5" },
                    Esche = new List<string> { "6", "4" },
                    Difetti = new List<DifettoLab>
                    {
                        new()
                        {
                            Riga = 3,
                            Tipo = TipiDifetto.OperandoSbagliato,
                            Indizio = "Controlla l'operatore.",
                            Spiegazione = "Usa + invece di *."
                        }
                    },
                    Input = new List<InputLab>
                    {
                        new() { Chiamata = "Console.WriteLine(Doppio(1));", Atteso = "2", Effettivo = "3" },
                        new() { Chiamata = "Console.WriteLine(Doppio(2));", Atteso = "4", Effettivo = "4" },
                        new() { Chiamata = "Console.WriteLine(Doppio(0));", Atteso = "0", Effettivo = "0" }
                    }
                },
                new()
                {
                    Id = "v2",
                    Righe = new List<string>
                    {
                        "int Doppio(int x)",
                        "{",
                        "    return x * 3;",
                        "}"
                    },
                    Output = new List<string> { "9" },
                    Esche = new List<string> { "6", "3" },
                    Difetti = new List<DifettoLab>
                    {
                        new()
                        {
                            Riga = 3,
                            Tipo = TipiDifetto.OperandoSbagliato,
                            Indizio = "Controlla il fattore.",
                            Spiegazione = "Moltiplica per 3 invece che per 2."
                        }
                    },
                    Input = new List<InputLab>
                    {
                        new() { Chiamata = "Console.WriteLine(Doppio(1));", Atteso = "2", Effettivo = "3" },
                        new() { Chiamata = "Console.WriteLine(Doppio(0));", Atteso = "0", Effettivo = "0" },
                        new() { Chiamata = "Console.WriteLine(Doppio(2));", Atteso = "4", Effettivo = "4" }
                    }
                }
            }
        };

        return JsonSerializer.Serialize(scheda, OpzioniSerializzazione);
    }

    [Fact]
    public void SalvaECarica_SchedaPropria_TornaConPropriaTrue()
    {
        Assert.Empty(_service.CaricaSchedeUtente());

        _service.SalvaSchedaUtente("cs", "mia-scheda", JsonValido("mia-scheda", "cs"));

        var caricate = _service.CaricaSchedeUtente();
        var scheda = Assert.Single(caricate);
        Assert.Equal("mia-scheda", scheda.Id);
        Assert.Equal("cs", scheda.Linguaggio);
        Assert.True(scheda.Propria);
    }

    [Fact]
    public void SalvaSchedaUtente_DueVolte_UnaSolaScheda()
    {
        _service.SalvaSchedaUtente("cs", "mia-scheda", JsonValido("mia-scheda", "cs", "Titolo uno"));
        _service.SalvaSchedaUtente("cs", "mia-scheda", JsonValido("mia-scheda", "cs", "Titolo due"));

        var caricate = _service.CaricaSchedeUtente();
        var scheda = Assert.Single(caricate);
        Assert.Equal("Titolo due", scheda.Titolo);
    }

    [Fact]
    public void EliminaSchedaUtente_LaToglie()
    {
        _service.SalvaSchedaUtente("py", "mia-scheda", JsonValido("mia-scheda", "py"));
        Assert.Single(_service.CaricaSchedeUtente());

        _service.EliminaSchedaUtente("py", "mia-scheda");

        Assert.Empty(_service.CaricaSchedeUtente());
    }

    [Fact]
    public void CaricaSchedeUtente_FileRotto_Saltato()
    {
        _service.SalvaSchedaUtente("cs", "scheda-valida", JsonValido("scheda-valida", "cs"));
        string fileRotto = Path.Combine(_tempDir, "ContenutiUtente", "laboratorio", "cs", "scheda-rotta.json");
        File.WriteAllText(fileRotto, "{ rotto");

        var caricate = _service.CaricaSchedeUtente();
        var scheda = Assert.Single(caricate);
        Assert.Equal("scheda-valida", scheda.Id);
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("a/b")]
    public void SalvaSchedaUtente_IdNonValido_Eccezione(string idNonValido)
    {
        Assert.Throws<ArgumentException>(() => _service.SalvaSchedaUtente("cs", idNonValido, "{}"));
        Assert.Throws<ArgumentException>(() => _service.EliminaSchedaUtente("cs", idNonValido));
    }

    [Fact]
    public void LinguaggioSconosciuto_Eccezione()
    {
        Assert.Throws<ArgumentException>(() => _service.SalvaSchedaUtente("js", "mia-scheda", "{}"));
        Assert.Throws<ArgumentException>(() => _service.EliminaSchedaUtente("js", "mia-scheda"));
    }

    [Fact]
    public void UnisciSchede_StessoIdDiUnaInclusa_VinceLInclusa()
    {
        var inclusa = new SchedaLab
        {
            Id = "media-voti",
            Linguaggio = "cs",
            Titolo = "Versione inclusa",
            Propria = false
        };
        var propria = new SchedaLab
        {
            Id = "media-voti",
            Linguaggio = "cs",
            Titolo = "Versione propria",
            Propria = true
        };

        var unite = LaboratorioService.UnisciSchede([inclusa], [propria]);

        var unica = Assert.Single(unite);
        Assert.Equal("Versione inclusa", unica.Titolo);
        Assert.False(unica.Propria);
    }

    [Fact]
    public void UnisciSchede_StessoIdAltroLinguaggio_TieneEntrambe()
    {
        var inclusa = new SchedaLab
        {
            Id = "media-voti",
            Linguaggio = "cs",
            Titolo = "Inclusa CS",
            Propria = false
        };
        var propria = new SchedaLab
        {
            Id = "media-voti",
            Linguaggio = "py",
            Titolo = "Propria PY",
            Propria = true
        };

        var unite = LaboratorioService.UnisciSchede([inclusa], [propria]);

        Assert.Equal(2, unite.Count);
        Assert.Equal(("cs", "Inclusa CS", false), (unite[0].Linguaggio, unite[0].Titolo, unite[0].Propria));
        Assert.Equal(("py", "Propria PY", true), (unite[1].Linguaggio, unite[1].Titolo, unite[1].Propria));
    }
}
