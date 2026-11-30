using System.Text.Json;
using System.Text.Json.Serialization;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.Core.Tests;

public class ValidatoreImportSchedeTests
{
    private static readonly JsonSerializerOptions OpzioniSerializzazione = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static SchedaLab SchedaValida(string id = "prova-scheda", string? linguaggio = "cs") => new()
    {
        Id = id,
        Titolo = "Prova scheda",
        Livello = LivelliLab.Base,
        Requisito = "Restituisce il doppio del numero.",
        Chiamata = "Console.WriteLine(Doppio(3));",
        Linguaggio = linguaggio!,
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

    private static string JsonValido(string id = "prova-scheda", string? linguaggio = "cs") =>
        JsonSerializer.Serialize(SchedaValida(id, linguaggio), OpzioniSerializzazione);

    private static string Serializza(SchedaLab scheda) =>
        JsonSerializer.Serialize(scheda, OpzioniSerializzazione);

    [Fact]
    public void Valida_SchedaValida_NessunErrore()
    {
        var (scheda, errori) = ValidatoreImportSchede.Valida(JsonValido(), []);

        Assert.Empty(errori);
        Assert.NotNull(scheda);
        Assert.Equal("cs", scheda.Linguaggio);
        Assert.False(scheda.Propria);
    }

    [Theory]
    [InlineData("[{\"domanda\":\"x\"}]")]
    [InlineData("{}")]
    [InlineData("")]
    [InlineData("non json")]
    public void Valida_FileNonScheda_ErroreSenzaEccezione(string contenuto)
    {
        var (scheda, errori) = ValidatoreImportSchede.Valida(contenuto, []);

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void Valida_ConBom_Accettata()
    {
        var (scheda, errori) = ValidatoreImportSchede.Valida("\uFEFF" + JsonValido(), []);

        Assert.Empty(errori);
        Assert.NotNull(scheda);
    }

    [Fact]
    public void Valida_LinguaggioMancante_Errore()
    {
        var (scheda, errori) = ValidatoreImportSchede.Valida(JsonValido(linguaggio: null), []);

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void Valida_LinguaggioDiversoDallaCartella_Errore()
    {
        var (scheda, errori) = ValidatoreImportSchede.Valida(JsonValido(linguaggio: "py"), [], "cs");

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void Valida_LinguaggioMancanteConCartella_Accettata()
    {
        var (scheda, errori) = ValidatoreImportSchede.Valida(JsonValido(linguaggio: null), [], "py");

        Assert.Empty(errori);
        Assert.NotNull(scheda);
        Assert.Equal("py", scheda.Linguaggio);
    }

    [Fact]
    public void Valida_LinguaggioSconosciuto_Errore()
    {
        var (scheda, errori) = ValidatoreImportSchede.Valida(JsonValido(linguaggio: "js"), []);

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Theory]
    [InlineData("../../preferenze")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    [InlineData("Maiuscola")]
    [InlineData("a--b")]
    public void Valida_IdNonKebab_Errore(string idNonValido)
    {
        var (scheda, errori) = ValidatoreImportSchede.Valida(JsonValido(id: idNonValido), []);

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Theory]
    [InlineData("../../preferenze")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    [InlineData("Maiuscola")]
    [InlineData("a--b")]
    public void Valida_IdVarianteNonKebab_Errore(string idVarianteNonValido)
    {
        var s = SchedaValida();
        s.Varianti[0].Id = idVarianteNonValido;

        var (scheda, errori) = ValidatoreImportSchede.Valida(Serializza(s), []);

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void Valida_IdDiUnaInclusa_Errore()
    {
        var (scheda, errori) = ValidatoreImportSchede.Valida(
            JsonValido(id: "prova-scheda", linguaggio: "cs"),
            [("cs", "prova-scheda")]);

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void Valida_IdDiUnaInclusaAltroLinguaggio_Accettata()
    {
        var (scheda, errori) = ValidatoreImportSchede.Valida(
            JsonValido(id: "prova-scheda", linguaggio: "cs"),
            [("py", "prova-scheda")]);

        Assert.Empty(errori);
        Assert.NotNull(scheda);
    }

    [Fact]
    public void Valida_RigaDifettoFuoriRange_Errore()
    {
        var s = SchedaValida();
        s.Varianti[0].Difetti[0].Riga = 99;

        var (scheda, errori) = ValidatoreImportSchede.Valida(Serializza(s), []);

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void Valida_TipoDifettoSconosciuto_Errore()
    {
        var s = SchedaValida();
        s.Varianti[0].Difetti[0].Tipo = "TipoInesistente";

        var (scheda, errori) = ValidatoreImportSchede.Valida(Serializza(s), []);

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void Valida_EscaUgualeOutput_Errore()
    {
        var s = SchedaValida();
        s.Varianti[0].Esche[0] = "5";

        var (scheda, errori) = ValidatoreImportSchede.Valida(Serializza(s), []);

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void Valida_NessunInputEspone_Errore()
    {
        var s = SchedaValida();
        s.Varianti[0].Input[0].Effettivo = s.Varianti[0].Input[0].Atteso;

        var (scheda, errori) = ValidatoreImportSchede.Valida(Serializza(s), []);

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void Valida_LivelloSconosciuto_Errore()
    {
        var s = SchedaValida();
        s.Livello = "impossibile";

        var (scheda, errori) = ValidatoreImportSchede.Valida(Serializza(s), []);

        Assert.Null(scheda);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void ValidaLotto_IdPropria_Sostituisce()
    {
        var esiti = ValidatoreImportSchede.ValidaLotto(
            [("prova.json", "\uFEFF" + JsonValido())],
            [],
            [("cs", "prova-scheda")]);

        var esito = Assert.Single(esiti);
        Assert.Empty(esito.Errori);
        Assert.NotNull(esito.Scheda);
        Assert.True(esito.Sostituisce);
        Assert.False(esito.Json.StartsWith('\uFEFF'));
    }

    [Fact]
    public void ValidaLotto_DuplicatoNelLotto_SecondoInErrore()
    {
        string json = JsonValido();
        var esiti = ValidatoreImportSchede.ValidaLotto(
            [("prima.json", json), ("seconda.json", json)],
            [],
            []);

        Assert.Equal(2, esiti.Count);
        Assert.Empty(esiti[0].Errori);
        Assert.NotNull(esiti[0].Scheda);
        Assert.NotEmpty(esiti[1].Errori);
        Assert.Null(esiti[1].Scheda);
    }
}
