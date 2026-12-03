using Wsa.Quiz.Core.Models;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;
using Wsa.Quiz.Core.Risorse;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.Core.Tests;

public class ArchitetturaServiceTests
{
    private static SchedaArch CreaScheda(string id, string livello = LivelliLab.Base, int numVarianti = 2)
    {
        var varianti = Enumerable.Range(1, numVarianti)
            .Select(i => new VarianteArch { Id = $"v{i}" })
            .ToList();
        return new SchedaArch
        {
            Id = id,
            Titolo = id,
            Livello = livello,
            Varianti = varianti
        };
    }

    private static RisultatoQuiz CreaSessioneArch(
        DateTime data,
        string schedaId,
        string varianteId,
        params (string Passo, bool Corretta, bool SecondoTentativo)[] passi)
    {
        return new RisultatoQuiz
        {
            DataOra = data,
            Modalita = LaboratorioService.Modalita,
            MateriaNome = ArchitetturaService.MateriaNome,
            Dettagli = passi.Select(p => new DettaglioRisposta
            {
                IdDomanda = $"lab:{ArchitetturaService.IdTema}:{schedaId}:{varianteId}:{p.Passo}",
                Corretta = p.Corretta,
                SecondoTentativo = p.SecondoTentativo,
                Tentativi = 1
            }).ToList()
        };
    }

    [Fact]
    public void CostantiEIdPasso_Corretti()
    {
        Assert.Equal("arch", ArchitetturaService.IdTema);
        Assert.Equal("Architettura", ArchitetturaService.NomeCanonico);
        Assert.Equal("Architettura · Laboratorio", ArchitetturaService.MateriaNome);

        var s = CreaScheda("checkout-spof");
        var v = s.Varianti[0];

        Assert.Equal("lab:arch:checkout-spof:v1:percorso",
            ArchitetturaService.IdPasso(s, v, ArchitetturaService.PassoPercorso));
        Assert.Equal("lab:arch:checkout-spof:v1:difetto",
            ArchitetturaService.IdPasso(s, v, ArchitetturaService.PassoDifetto));
        Assert.Equal("lab:arch:checkout-spof:v1:evento",
            ArchitetturaService.IdPasso(s, v, ArchitetturaService.PassoEvento));

        Assert.True(LaboratorioService.EDettaglioLab(new DettaglioRisposta
        {
            IdDomanda = ArchitetturaService.IdPasso(s, v, ArchitetturaService.PassoPercorso)
        }));
    }

    [Fact]
    public void PercorsoCorretto_Base_SoloArchivioScritto()
    {
        var varianteConScrittura = new VarianteArch
        {
            Percorso = ["client", "gw", "api", "db", "notifiche"],
            Collegamenti =
            [
                new() { Id = "c1", Da = "client", A = "gw", Operazione = OperazioniArch.Richiesta },
                new() { Id = "c2", Da = "gw", A = "api", Operazione = OperazioniArch.Richiesta },
                new() { Id = "c3", Da = "api", A = "db", Operazione = OperazioniArch.Scrittura },
                new() { Id = "c4", Da = "db", A = "notifiche", Operazione = OperazioniArch.Pubblicazione },
            ]
        };

        Assert.True(ArchitetturaService.PercorsoCorretto(varianteConScrittura, LivelliLab.Base, ["db"]));
        Assert.False(ArchitetturaService.PercorsoCorretto(varianteConScrittura, LivelliLab.Base, ["notifiche"]));
        Assert.False(ArchitetturaService.PercorsoCorretto(varianteConScrittura, LivelliLab.Base, ["api"]));
        Assert.False(ArchitetturaService.PercorsoCorretto(varianteConScrittura, LivelliLab.Base, ["client", "gw", "api", "db"]));

        // Nessun collegamento di scrittura -> ripiega sull'ultimo componente del percorso
        var varianteSenzaScrittura = new VarianteArch
        {
            Percorso = ["client", "gw", "api", "cache"],
            Collegamenti =
            [
                new() { Id = "c1", Da = "client", A = "gw", Operazione = OperazioniArch.Richiesta },
                new() { Id = "c2", Da = "gw", A = "api", Operazione = OperazioniArch.Richiesta },
                new() { Id = "c3", Da = "api", A = "cache", Operazione = OperazioniArch.Lettura },
            ]
        };

        Assert.True(ArchitetturaService.PercorsoCorretto(varianteSenzaScrittura, LivelliLab.Base, ["cache"]));
        Assert.False(ArchitetturaService.PercorsoCorretto(varianteSenzaScrittura, LivelliLab.Base, ["api"]));
    }

    [Fact]
    public void PercorsoCorretto_Media_OrdineLibero()
    {
        var v = new VarianteArch { Percorso = ["client", "gw", "api", "db"] };

        Assert.True(ArchitetturaService.PercorsoCorretto(v, LivelliLab.Media, ["client", "gw", "api", "db"]));
        Assert.True(ArchitetturaService.PercorsoCorretto(v, LivelliLab.Media, ["db", "api", "gw", "client"]));
        Assert.False(ArchitetturaService.PercorsoCorretto(v, LivelliLab.Media, ["client", "gw", "api"]));
        Assert.False(ArchitetturaService.PercorsoCorretto(v, LivelliLab.Media, ["client", "gw", "api", "db", "cache"]));
    }

    [Fact]
    public void PercorsoCorretto_Alta_OrdineConta()
    {
        var v = new VarianteArch { Percorso = ["client", "gw", "api", "db"] };

        Assert.True(ArchitetturaService.PercorsoCorretto(v, LivelliLab.Alta, ["client", "gw", "api", "db"]));
        Assert.False(ArchitetturaService.PercorsoCorretto(v, LivelliLab.Alta, ["client", "api", "gw", "db"]));
        Assert.False(ArchitetturaService.PercorsoCorretto(v, LivelliLab.Alta, ["client", "gw", "api"]));
        Assert.False(ArchitetturaService.PercorsoCorretto(v, LivelliLab.Alta, Array.Empty<string>()));
    }

    [Fact]
    public void DifettoTipoCorrezioneEEvento_VerificanoEsattamente()
    {
        var v = new VarianteArch
        {
            Difetti =
            [
                new()
                {
                    Elementi = ["db", "api-db"],
                    Tipo = TipiDifettoArch.DatabaseCondiviso,
                    Correzioni =
                    [
                        new() { Testo = "Opzione sbagliata", Giusta = false },
                        new() { Testo = "Separa i database", Giusta = true },
                        new() { Testo = "Altra opzione", Giusta = false },
                    ]
                }
            ],
            Eventi =
            [
                new() { Testo = "E1", Esito = "Ok", Espone = false },
                new() { Testo = "E2", Esito = "Ko", Espone = true },
            ]
        };

        Assert.NotNull(ArchitetturaService.DifettoDi(v, "api-db"));
        Assert.Null(ArchitetturaService.DifettoDi(v, "client"));

        Assert.True(ArchitetturaService.TipoCorretto(v, "db", TipiDifettoArch.DatabaseCondiviso));
        Assert.True(ArchitetturaService.TipoCorretto(v, "api-db", TipiDifettoArch.DatabaseCondiviso));
        Assert.False(ArchitetturaService.TipoCorretto(v, "db", TipiDifettoArch.PuntoSingoloGuasto));
        Assert.False(ArchitetturaService.TipoCorretto(v, "client", TipiDifettoArch.DatabaseCondiviso));

        Assert.False(ArchitetturaService.CorrezioneCorretta(v, "db", 0));
        Assert.True(ArchitetturaService.CorrezioneCorretta(v, "api-db", 1));
        Assert.False(ArchitetturaService.CorrezioneCorretta(v, "db", -1));
        Assert.False(ArchitetturaService.CorrezioneCorretta(v, "db", 3));
        Assert.False(ArchitetturaService.CorrezioneCorretta(v, "client", 1));

        Assert.False(ArchitetturaService.EventoCorretto(v, 0));
        Assert.True(ArchitetturaService.EventoCorretto(v, 1));
        Assert.False(ArchitetturaService.EventoCorretto(v, -1));
        Assert.False(ArchitetturaService.EventoCorretto(v, 2));
    }

    private static VarianteArch CreaVarianteReview() => new()
    {
        Componenti =
        [
            new() { Id = "client" },
            new() { Id = "gw" },
            new() { Id = "cat" },
            new() { Id = "play" },
            new() { Id = "lic" },
            new() { Id = "db-audit" },
            new() { Id = "coda" },
        ],
        Collegamenti =
        [
            new() { Id = "c-gw" },
            new() { Id = "gw-cat" },
            new() { Id = "cat-play" },
            new() { Id = "play-lic" },
            new() { Id = "lic-audit" },
            new() { Id = "lic-coda" },
        ],
        Difetti =
        [
            new()
            {
                Elementi = ["cat-play", "play-lic"],
                Tipo = TipiDifettoArch.ChiamateSincroneCatena
            },
            new()
            {
                Elementi = ["db-audit"],
                Tipo = TipiDifettoArch.InternoEsposto
            },
            new()
            {
                Elementi = ["lic", "lic-audit", "lic-coda"],
                Tipo = TipiDifettoArch.DoppiaScrittura
            }
        ]
    };

    [Fact]
    public void PunteggioReview_TuttoGiusto_1()
    {
        var v = CreaVarianteReview();
        var segni = new Dictionary<string, string>
        {
            ["cat-play"] = TipiDifettoArch.ChiamateSincroneCatena,
            ["db-audit"] = TipiDifettoArch.InternoEsposto,
            ["lic"] = TipiDifettoArch.DoppiaScrittura,
        };

        double p = ArchitetturaService.PunteggioReview(v, segni);
        Assert.Equal(1.0, p, 6);
        Assert.Equal((true, false), LaboratorioService.EsitoReview(p));
    }

    [Fact]
    public void PunteggioReview_SegnaTuttoNonConviene()
    {
        var v = CreaVarianteReview();
        var segni = new Dictionary<string, string>();
        foreach (var c in v.Componenti)
            segni[c.Id] = TipiDifettoArch.PuntoSingoloGuasto;
        foreach (var k in v.Collegamenti)
            segni[k.Id] = TipiDifettoArch.ChiamateSincroneCatena;

        double p = ArchitetturaService.PunteggioReview(v, segni);
        Assert.True(p < 0.5, $"Atteso < 0.5 ma ottenuto {p}");
        Assert.Equal((false, false), LaboratorioService.EsitoReview(p));
    }

    [Fact]
    public void PunteggioReview_DueSegniStessoInsiemeStessoTipo_Neutro()
    {
        var v = CreaVarianteReview();
        var segni = new Dictionary<string, string>
        {
            ["cat-play"] = TipiDifettoArch.ChiamateSincroneCatena,
            ["play-lic"] = TipiDifettoArch.ChiamateSincroneCatena,
            ["db-audit"] = TipiDifettoArch.InternoEsposto,
            ["lic-audit"] = TipiDifettoArch.DoppiaScrittura,
            ["lic-coda"] = TipiDifettoArch.DoppiaScrittura,
        };

        Assert.Equal(1.0, ArchitetturaService.PunteggioReview(v, segni), 6);
    }

    [Fact]
    public void PunteggioReview_DueSegniStessoInsiemeTipoDiverso_Penalizza()
    {
        var v = CreaVarianteReview();
        var segni = new Dictionary<string, string>
        {
            ["cat-play"] = TipiDifettoArch.ChiamateSincroneCatena,
            ["play-lic"] = TipiDifettoArch.PuntoSingoloGuasto, // stesso insieme, tipo diverso -> +1 - 1 = 0
            ["db-audit"] = TipiDifettoArch.InternoEsposto,     // +1
            ["lic"] = TipiDifettoArch.DoppiaScrittura,         // +1
        };

        // Totale = (1 - 1) + 1 + 1 = 2 su 3 difetti -> 2/3
        double p = ArchitetturaService.PunteggioReview(v, segni);
        Assert.Equal(2.0 / 3.0, p, 6);
        Assert.True(p < 1.0);
    }

    [Fact]
    public void PunteggioReview_TipoSbagliato_Mezzo()
    {
        var v = new VarianteArch
        {
            Difetti =
            [
                new() { Elementi = ["db"], Tipo = TipiDifettoArch.PuntoSingoloGuasto },
                new() { Elementi = ["srv"], Tipo = TipiDifettoArch.StatoSulNodo },
            ]
        };

        // Entrambi sugli elementi giusti ma un tipo sbagliato -> (1 + 0.5) / 2 = 0.75
        double unoSbagliato = ArchitetturaService.PunteggioReview(v, new Dictionary<string, string>
        {
            ["db"] = TipiDifettoArch.PuntoSingoloGuasto,
            ["srv"] = TipiDifettoArch.Cache,
        });
        Assert.Equal(0.75, unoSbagliato, 6);

        // Entrambi con tipo sbagliato -> (0.5 + 0.5) / 2 = 0.5 (secondo tentativo)
        double entrambiSbagliati = ArchitetturaService.PunteggioReview(v, new Dictionary<string, string>
        {
            ["db"] = TipiDifettoArch.Cache,
            ["srv"] = TipiDifettoArch.Cache,
        });
        Assert.Equal(0.5, entrambiSbagliati, 6);
        Assert.Equal((true, true), LaboratorioService.EsitoReview(entrambiSbagliati));

        // Due segni sullo stesso insieme entrambi col tipo sbagliato -> 0.5 - 1 = -0.5 (+ 0 sul secondo) -> clamp 0
        var vMulti = new VarianteArch
        {
            Difetti = [new() { Elementi = ["e1", "e2"], Tipo = TipiDifettoArch.DoppiaScrittura }]
        };
        double dueSbagliati = ArchitetturaService.PunteggioReview(vMulti, new Dictionary<string, string>
        {
            ["e1"] = TipiDifettoArch.Cache,
            ["e2"] = TipiDifettoArch.MancaCoda,
        });
        Assert.Equal(0.0, dueSbagliati, 6);
    }

    [Fact]
    public void CategoriaPassoDifetto_PrimoMancato()
    {
        var v = CreaVarianteReview();

        // Tutti giusti -> primo difetto (ChiamateSincroneCatena)
        Assert.Equal(
            TipiDifettoArch.EtichettaCanonica(TipiDifettoArch.ChiamateSincroneCatena),
            ArchitetturaService.CategoriaPassoDifetto(v, new Dictionary<string, string>
            {
                ["cat-play"] = TipiDifettoArch.ChiamateSincroneCatena,
                ["db-audit"] = TipiDifettoArch.InternoEsposto,
                ["lic"] = TipiDifettoArch.DoppiaScrittura,
            }));

        // Primo giusto, secondo mancato -> InternoEsposto
        Assert.Equal(
            TipiDifettoArch.EtichettaCanonica(TipiDifettoArch.InternoEsposto),
            ArchitetturaService.CategoriaPassoDifetto(v, new Dictionary<string, string>
            {
                ["cat-play"] = TipiDifettoArch.ChiamateSincroneCatena,
                ["lic"] = TipiDifettoArch.DoppiaScrittura,
            }));

        // Primi due giusti, terzo col tipo sbagliato -> DoppiaScrittura
        Assert.Equal(
            TipiDifettoArch.EtichettaCanonica(TipiDifettoArch.DoppiaScrittura),
            ArchitetturaService.CategoriaPassoDifetto(v, new Dictionary<string, string>
            {
                ["cat-play"] = TipiDifettoArch.ChiamateSincroneCatena,
                ["db-audit"] = TipiDifettoArch.InternoEsposto,
                ["lic"] = TipiDifettoArch.Cache,
            }));

        // Nessun segno -> primo difetto
        Assert.Equal(
            TipiDifettoArch.EtichettaCanonica(TipiDifettoArch.ChiamateSincroneCatena),
            ArchitetturaService.CategoriaPassoDifetto(v, new Dictionary<string, string>()));
    }

    private const string SchedaMediaValidaJson = """
        {
          "id": "notifiche-coda",
          "titolo": "Titolo IT",
          "livello": "media",
          "scenario": "Scenario IT",
          "operazione": "Operazione IT",
          "varianti": [
            {
              "id": "v1",
              "componenti": [
                { "id": "client", "nome": "Browser IT", "dettaglio": "SPA IT", "ruolo": "client", "riga": 0, "colonna": 0, "istanze": 1, "conStato": false, "esposto": false },
                { "id": "api", "nome": "API IT", "dettaglio": "stateless IT", "ruolo": "servizio", "riga": 1, "colonna": 0, "istanze": 2, "conStato": false, "esposto": false },
                { "id": "db", "nome": "DB IT", "dettaglio": "PostgreSQL IT", "ruolo": "archivio", "riga": 2, "colonna": 0, "istanze": 1, "conStato": true, "esposto": false }
              ],
              "collegamenti": [
                { "id": "c-api", "da": "client", "a": "api", "etichetta": "HTTPS IT", "operazione": "richiesta", "sincrono": true },
                { "id": "api-db", "da": "api", "a": "db", "etichetta": "salva IT", "operazione": "scrittura", "sincrono": true }
              ],
              "percorso": ["client", "api", "db"],
              "spiegazionePercorso": "Spiegazione percorso v1 IT",
              "difetti": [
                {
                  "elementi": ["db"],
                  "tipo": "PuntoSingoloGuasto",
                  "indizio": "Indizio v1 IT",
                  "spiegazione": "Spiegazione v1 IT",
                  "correzioni": [
                    { "testo": "Correzione 1 IT", "giusta": true },
                    { "testo": "Correzione 2 IT", "giusta": false },
                    { "testo": "Correzione 3 IT", "giusta": false }
                  ]
                }
              ],
              "eventi": [
                { "testo": "Evento 1 IT", "esito": "Esito 1 IT", "espone": true },
                { "testo": "Evento 2 IT", "esito": "Esito 2 IT", "espone": false },
                { "testo": "Evento 3 IT", "esito": "Esito 3 IT", "espone": false }
              ]
            },
            {
              "id": "v2",
              "componenti": [
                { "id": "client", "nome": "App IT", "dettaglio": "mobile IT", "ruolo": "client", "riga": 0, "colonna": 0, "istanze": 1, "conStato": false, "esposto": false },
                { "id": "api", "nome": "Servizio IT", "dettaglio": "in RAM", "ruolo": "servizio", "riga": 1, "colonna": 0, "istanze": 2, "conStato": true, "esposto": false }
              ],
              "collegamenti": [
                { "id": "c-api", "da": "client", "a": "api", "etichetta": "HTTPS", "operazione": "richiesta", "sincrono": true }
              ],
              "percorso": ["client", "api"],
              "spiegazionePercorso": "Spiegazione percorso v2 IT",
              "difetti": [
                {
                  "elementi": ["api"],
                  "tipo": "StatoSulNodo",
                  "indizio": "Indizio v2 IT",
                  "spiegazione": "Spiegazione v2 IT",
                  "correzioni": [
                    { "testo": "Sposta su Redis IT", "giusta": true },
                    { "testo": "Aumenta RAM IT", "giusta": false },
                    { "testo": "Aggiungi cache client IT", "giusta": false }
                  ]
                }
              ],
              "eventi": [
                { "testo": "Evento v2 1 IT", "esito": "Esito v2 1 IT", "espone": true },
                { "testo": "Evento v2 2 IT", "esito": "Esito v2 2 IT", "espone": false },
                { "testo": "Evento v2 3 IT", "esito": "Esito v2 3 IT", "espone": false }
              ]
            }
          ]
        }
        """;

    private static string CreaDirTemporaneaConScheda(string? jsonTraduzione = null, string linguaTrad = "en")
    {
        string dir = Path.Combine(Path.GetTempPath(), $"quaestio-arch-test-{Guid.NewGuid():N}");
        string dirArch = Path.Combine(dir, "laboratorio", "arch");
        Directory.CreateDirectory(dirArch);
        File.WriteAllText(Path.Combine(dirArch, "notifiche-coda.json"), SchedaMediaValidaJson);

        if (jsonTraduzione != null)
        {
            string dirTrad = Path.Combine(dir, "traduzioni", linguaTrad, "laboratorio", "arch");
            Directory.CreateDirectory(dirTrad);
            File.WriteAllText(Path.Combine(dirTrad, "notifiche-coda.json"), jsonTraduzione);
        }

        return dir;
    }

    [Fact]
    public void CaricaSchede_SaltaFileRotto()
    {
        string dir = CreaDirTemporaneaConScheda();
        try
        {
            string dirArch = Path.Combine(dir, "laboratorio", "arch");
            File.WriteAllText(Path.Combine(dirArch, "rotto.json"), "{ json non valido [");
            File.WriteAllText(Path.Combine(dirArch, "invalido.json"), """{ "id": "invalido", "varianti": [] }""");

            var schede = ArchitetturaService.CaricaSchede(new FileSystemFonteDati(dir));
            var s = Assert.Single(schede);
            Assert.Equal("notifiche-coda", s.Id);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CaricaSchede_TraduzioneEn_SovrapponeTesti()
    {
        const string tradJson = """
            {
              "titolo": "Title EN",
              "scenario": "Scenario EN",
              "operazione": "Operation EN",
              "varianti": {
                "v1": {
                  "spiegazionePercorso": "Path explanation v1 EN",
                  "componenti": {
                    "client": { "nome": "Browser EN", "dettaglio": "SPA EN" },
                    "api": { "nome": "API EN", "dettaglio": "stateless EN" },
                    "db": { "nome": "DB EN", "dettaglio": "PostgreSQL EN" }
                  },
                  "collegamenti": {
                    "c-api": "HTTPS EN",
                    "api-db": "save EN"
                  },
                  "difetti": [
                    {
                      "indizio": "Hint v1 EN",
                      "spiegazione": "Explanation v1 EN",
                      "correzioni": ["Fix 1 EN", "Fix 2 EN", "Fix 3 EN"]
                    }
                  ],
                  "eventi": [
                    { "testo": "Event 1 EN", "esito": "Outcome 1 EN" },
                    { "testo": "Event 2 EN", "esito": "Outcome 2 EN" },
                    { "testo": "Event 3 EN", "esito": "Outcome 3 EN" }
                  ]
                }
              }
            }
            """;

        string dir = CreaDirTemporaneaConScheda(tradJson, "en");
        try
        {
            var schede = ArchitetturaService.CaricaSchede(new FileSystemFonteDati(dir), "en");
            var s = Assert.Single(schede);

            Assert.Equal("Title EN", s.Titolo);
            Assert.Equal("Scenario EN", s.Scenario);
            Assert.Equal("Operation EN", s.Operazione);

            var v1 = s.Varianti[0];
            Assert.Equal("Path explanation v1 EN", v1.SpiegazionePercorso);
            Assert.Equal("Browser EN", v1.Componenti[0].Nome);
            Assert.Equal("SPA EN", v1.Componenti[0].Dettaglio);
            Assert.Equal("save EN", v1.Collegamenti[1].Etichetta);
            Assert.Equal("Hint v1 EN", v1.Difetti[0].Indizio);
            Assert.Equal("Explanation v1 EN", v1.Difetti[0].Spiegazione);
            Assert.Equal("Fix 1 EN", v1.Difetti[0].Correzioni[0].Testo);
            Assert.Equal("Event 1 EN", v1.Eventi[0].Testo);
            Assert.Equal("Outcome 1 EN", v1.Eventi[0].Esito);

            // Campi strutturali intatti
            Assert.Equal("notifiche-coda", s.Id);
            Assert.Equal(LivelliLab.Media, s.Livello);
            Assert.Equal(RuoliArch.Archivio, v1.Componenti[2].Ruolo);
            Assert.Equal(1, v1.Componenti[2].Istanze);
            Assert.Equal(OperazioniArch.Scrittura, v1.Collegamenti[1].Operazione);
            Assert.True(v1.Difetti[0].Correzioni[0].Giusta);
            Assert.False(v1.Difetti[0].Correzioni[1].Giusta);
            Assert.True(v1.Eventi[0].Espone);
            Assert.False(v1.Eventi[1].Espone);

            // v2 assente nella traduzione -> resta in italiano
            Assert.Equal("Spiegazione percorso v2 IT", s.Varianti[1].SpiegazionePercorso);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CaricaSchede_SenzaTraduzione_RestaItaliano()
    {
        string dir = CreaDirTemporaneaConScheda();
        try
        {
            var schede = ArchitetturaService.CaricaSchede(new FileSystemFonteDati(dir), "en");
            var s = Assert.Single(schede);

            Assert.Equal("Titolo IT", s.Titolo);
            Assert.Equal("Scenario IT", s.Scenario);
            Assert.Equal("Operazione IT", s.Operazione);
            Assert.Equal("Spiegazione percorso v1 IT", s.Varianti[0].SpiegazionePercorso);
            Assert.Equal("Indizio v1 IT", s.Varianti[0].Difetti[0].Indizio);
            Assert.Equal("Evento 1 IT", s.Varianti[0].Eventi[0].Testo);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void PreparaEConteggi_UsanoChiaveArchESeparanoDaCodice()
    {
        var s1 = CreaScheda("s1", numVarianti: 2);
        var s2 = CreaScheda("s2", numVarianti: 2);
        var t0 = new DateTime(2026, 12, 3, 10, 0, 0);

        var cronologia = new[]
        {
            // Una sessione di codice con lo stesso id scheda s1 non deve sporcare lo storico arch
            new RisultatoQuiz
            {
                DataOra = t0,
                Modalita = LaboratorioService.Modalita,
                Dettagli =
                [
                    new() { IdDomanda = "lab:cs:s1:v1:output", Corretta = false, Tentativi = 1 },
                    new() { IdDomanda = "lab:cs:s1:v2:output", Corretta = true, Tentativi = 1 },
                ]
            },
            // Sessione arch: s2/v1 sbagliata
            CreaSessioneArch(t0.AddHours(1), "s2", "v1", ("percorso", false, false)),
        };

        var (nuove, totale, daRipassare) = ArchitetturaService.Conteggi(
            [s1, s2], LivelliLab.Base, cronologia);
        Assert.Equal(2, nuove);
        Assert.Equal(2, totale);
        Assert.Equal(1, daRipassare);

        var ripasso = ArchitetturaService.Prepara(
            [s1, s2], LivelliLab.Base, ripassa: true, quante: 10, cronologia, new Random(1));
        var unica = Assert.Single(ripasso);
        Assert.Equal(("s2", "v1"), (unica.Scheda.Id, unica.Variante.Id));
    }

    [Fact]
    public void CoppieDaId_IgnoraIdDiCodice()
    {
        var s1 = CreaScheda("s1", LivelliLab.Base, numVarianti: 2);
        var s2 = CreaScheda("s2", LivelliLab.Media, numVarianti: 2);
        var schede = new[] { s1, s2 };

        var idSbagliati = new[]
        {
            "lab:cs:s1:v1:output",        // id di codice con stesso id scheda -> ignorato
            "lab:py:s2:v1:bug",           // id di codice -> ignorato
            "lab:arch:sparita:v1:evento", // scheda sparita -> ignorata
            "lab:arch:s1:v99:difetto",    // variante sparita -> ignorata
            "non-valido",                 // formato non lab -> ignorato
            "lab:arch:s1:v2:percorso",    // prima coppia arch valida per s1
            "lab:arch:s1:v1:evento",      // altra variante della stessa scheda -> deduplicato
            "lab:arch:s2:v1:difetto",     // prima coppia arch valida per s2
        };

        var coppie = ArchitetturaService.CoppieDaId(schede, idSbagliati);

        Assert.Equal(2, coppie.Count);
        Assert.Equal(("s1", "v2"), (coppie[0].Scheda.Id, coppie[0].Variante.Id));
        Assert.Equal(("s2", "v1"), (coppie[1].Scheda.Id, coppie[1].Variante.Id));
    }

    private static PausaLaboratorio CreaPausaArch(
        List<string>? coppie = null,
        int indiceScheda = 2,
        string linguaggio = ArchitetturaService.IdTema) =>
        new()
        {
            Linguaggio = linguaggio,
            Livello = LivelliLab.Base,
            Coppie = coppie ?? ["a/v1", "b/v1", "c/v1", "d/v1"],
            IndiceScheda = indiceScheda
        };

    private static List<SchedaArch> SchedeArch(params string[] ids) =>
        ids.Select(id => CreaScheda(id, numVarianti: 1)).ToList();

    [Fact]
    public void RicostruisciPausa_Arch_RiprendeDallIndice()
    {
        var pausa = CreaPausaArch();

        var (coppie, indice) = ArchitetturaService.RicostruisciPausa(pausa, SchedeArch("a", "b", "c", "d"));

        Assert.Equal(4, coppie.Count);
        Assert.Equal(2, indice);
        Assert.Equal("c", coppie[indice].Scheda.Id);
    }

    [Fact]
    public void RicostruisciPausa_SchedaSparita_ScalaIndice()
    {
        var pausa = CreaPausaArch();

        var (coppie, indice) = ArchitetturaService.RicostruisciPausa(pausa, SchedeArch("b", "c", "d"));

        Assert.Equal(3, coppie.Count);
        Assert.Equal(1, indice);
        Assert.Equal("c", coppie[indice].Scheda.Id);

        // Se manca la scheda corrente, riprende dalla successiva
        var (coppieSucc, indiceSucc) = ArchitetturaService.RicostruisciPausa(pausa, SchedeArch("a", "b", "d"));
        Assert.Equal(3, coppieSucc.Count);
        Assert.Equal(2, indiceSucc);
        Assert.Equal("d", coppieSucc[indiceSucc].Scheda.Id);

        // Se mancano tutte le schede da svolgere o la pausa è di codice -> orfana
        Assert.Throws<InvalidOperationException>(() =>
            ArchitetturaService.RicostruisciPausa(pausa, SchedeArch("a", "b")));
        Assert.Throws<InvalidOperationException>(() =>
            ArchitetturaService.RicostruisciPausa(CreaPausaArch(linguaggio: "cs"), SchedeArch("a", "b", "c", "d")));
    }
}
