using System.Text.Json;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.Core.Tests;

public class ValidatoreSchedeArchTests
{
    private static string DirDati(string sottocartella) =>
        Path.Combine(AppContext.BaseDirectory, "Dati", "SchedeArch", sottocartella);

    private static SchedaArch Carica(string path) =>
        JsonSerializer.Deserialize<SchedaArch>(File.ReadAllText(path), StorageService.OpzioniLettura)
        ?? throw new InvalidOperationException($"Scheda nulla in {path}");

    public static TheoryData<string> SchedeValide()
    {
        var data = new TheoryData<string>();
        string dir = DirDati("Valide");
        if (!Directory.Exists(dir)) return data;

        foreach (var file in Directory.GetFiles(dir, "*.json").OrderBy(p => p, StringComparer.Ordinal))
            data.Add(Path.GetFileName(file));
        return data;
    }

    public static TheoryData<string, string> SchedeRotte() => new()
    {
        { "percorso-non-collegato.json", "client->api" },
        { "difetti-sovrapposti.json", "insiemi non disgiunti" },
        { "casella-doppia.json", "casella (0,1)" },
        { "spof-con-due-istanze.json", TipiDifettoArch.PuntoSingoloGuasto },
        { "catena-solo-client-ingresso.json", TipiDifettoArch.ChiamateSincroneCatena },
        { "esposto-su-ingresso.json", TipiDifettoArch.InternoEsposto },
        { "db-condiviso-un-servizio.json", TipiDifettoArch.DatabaseCondiviso },
        { "doppia-scrittura-una-freccia.json", TipiDifettoArch.DoppiaScrittura },
        { "media-senza-correzione-giusta.json", "1 correzione giusta" },
        { "eventi-tutti-espongono.json", "non deve esporre" },
        { "id-non-kebab.json", "id non valido" },
        { "livello-non-valido.json", "livello 'esperto' non valido" },
        { "varianti-una-sola.json", "2 a 4 varianti" },
        { "variante-id-duplicato.json", "id variante duplicato" },
        { "testo-vuoto.json", "scenario mancante" },
        { "colonna-fuori-griglia.json", "fuori griglia" },
        { "ruolo-non-valido.json", "ruolo 'broker' non valido" },
        { "istanze-zero.json", "istanze 0" },
        { "collegamento-id-collisione.json", "id già usato da un componente" },
        { "collegamento-da-inesistente.json", "sorgente 'fantasma' inesistente" },
        { "operazione-non-valida.json", "operazione 'elimina' non valida" },
        { "percorso-corto.json", "almeno 2 componenti" },
        { "difetto-tipo-non-valido.json", "tipo difetto 'ColloDiBottiglia' non valido" },
        { "difetto-elemento-inesistente.json", "elemento 'fantasma': elemento inesistente" },
        { "base-con-correzioni.json", "correzioni devono essere assenti" },
        { "alta-un-solo-difetto.json", "2 a 3 difetti" },
        { "stato-sul-nodo-false.json", TipiDifettoArch.StatoSulNodo },
        { "spof-su-client.json", TipiDifettoArch.PuntoSingoloGuasto },
        { "esposto-su-servizio-di-bordo.json", TipiDifettoArch.InternoEsposto },
        { "eventi-pochi.json", "3 a 4 eventi" },
        { "eventi-nessuno-espone.json", "almeno un evento deve esporre" }
    };

    [Fact]
    public void SchedeValide_CopronoTuttiITreLivelli()
    {
        string dir = DirDati("Valide");
        Assert.True(Directory.Exists(dir), $"Cartella non copiata nell'output di test: {dir}");

        var schede = Directory.GetFiles(dir, "*.json").Select(Carica).ToList();
        Assert.Equal(3, schede.Count);
        Assert.Equal(
            LivelliLab.Tutti.OrderBy(l => l, StringComparer.Ordinal),
            schede.Select(s => s.Livello).OrderBy(l => l, StringComparer.Ordinal));
    }

    [Theory]
    [MemberData(nameof(SchedeValide))]
    public void Verifica_SchedaValida_NessunErrore(string nomeFile)
    {
        var scheda = Carica(Path.Combine(DirDati("Valide"), nomeFile));
        var errori = ValidatoreSchedeArch.Verifica(scheda);

        Assert.True(errori.Count == 0, $"{nomeFile}: {string.Join(" | ", errori)}");
    }

    [Theory]
    [MemberData(nameof(SchedeRotte))]
    public void Verifica_SchedaRotta_SegnalaRegolaViolata(string nomeFile, string frammentoAtteso)
    {
        string path = Path.Combine(DirDati("Rotte"), nomeFile);
        Assert.True(File.Exists(path), $"File di test mancante nell'output: {path}");

        var scheda = Carica(path);
        var errori = ValidatoreSchedeArch.Verifica(scheda);

        Assert.NotEmpty(errori);
        Assert.Contains(errori, e => e.Contains(frammentoAtteso, StringComparison.Ordinal));
        Assert.Contains(errori, e => e.Contains(scheda.Id, StringComparison.Ordinal));
    }

    [Fact]
    public void SchedeRotte_TuttiIFileDellaCartellaSonoTestati()
    {
        string dir = DirDati("Rotte");
        Assert.True(Directory.Exists(dir), $"Cartella non copiata nell'output di test: {dir}");

        var suDisco = Directory.GetFiles(dir, "*.json")
            .Select(p => Path.GetFileName(p)!)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        var neiTest = SchedeRotte()
            .Select(r => (string)r[0])
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(suDisco, neiTest);
    }

    [Fact]
    public void Verifica_SchedaNulla_ErroreSenzaEccezione()
    {
        var errori = ValidatoreSchedeArch.Verifica(null);
        Assert.Single(errori);
    }

    [Theory]
    [InlineData(TipiDifettoArch.MancaCoda)]
    [InlineData(TipiDifettoArch.Cache)]
    [InlineData(TipiDifettoArch.TimeoutRetryIdempotenza)]
    [InlineData(TipiDifettoArch.NessunLimiteTraffico)]
    public void Verifica_TipiSenzaRegolaPlausibilita_Passano(string tipo)
    {
        var scheda = Carica(Path.Combine(DirDati("Valide"), "base-checkout-spof.json"));
        scheda.Varianti[0].Difetti[0].Tipo = tipo;
        scheda.Varianti[0].Difetti[0].Elementi = ["api-db"];

        var errori = ValidatoreSchedeArch.Verifica(scheda);

        Assert.Empty(errori);
    }
}
