using System.Globalization;
using System.Text.Json;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;
using Wsa.Quiz.Core.Risorse;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.Core.Tests;

public class ArchitetturaModelliTests
{
    [Fact]
    public void TipiDifettoArch_DieciVoci_TutteConEtichettaItEn()
    {
        Assert.Equal(10, TipiDifettoArch.Tutti.Length);
        Assert.Equal(10, TipiDifettoArch.Tutti.Distinct(StringComparer.Ordinal).Count());

        foreach (var t in TipiDifettoArch.Tutti)
        {
            Assert.True(TipiDifettoArch.Valido(t));
            Assert.NotEqual(t, TipiDifettoArch.EtichettaCanonica(t));
            Assert.False(string.IsNullOrWhiteSpace(
                Strings.ResourceManager.GetString($"Lab_DifettoArch_{t}", new CultureInfo("en"))));
        }

        Assert.Equal(
            "Punto singolo di guasto",
            TipiDifettoArch.EtichettaCanonica(TipiDifettoArch.PuntoSingoloGuasto));
        Assert.False(TipiDifettoArch.Valido("Sconosciuto"));
        Assert.False(TipiDifettoArch.Valido(string.Empty));
    }

    [Fact]
    public void VocabolariArch_RuoliEOperazioni_ValoriFissi()
    {
        Assert.Equal(
            new[]
            {
                RuoliArch.Client,
                RuoliArch.Ingresso,
                RuoliArch.Servizio,
                RuoliArch.Archivio,
                RuoliArch.Coda,
                RuoliArch.Cache
            },
            RuoliArch.Tutti);
        Assert.All(RuoliArch.Tutti, r => Assert.True(RuoliArch.Valido(r)));
        Assert.False(RuoliArch.Valido("broker"));
        Assert.False(RuoliArch.Valido(string.Empty));

        Assert.Equal(
            new[]
            {
                OperazioniArch.Richiesta,
                OperazioniArch.Lettura,
                OperazioniArch.Scrittura,
                OperazioniArch.Pubblicazione
            },
            OperazioniArch.Tutti);
        Assert.All(OperazioniArch.Tutti, o => Assert.True(OperazioniArch.Valido(o)));
        Assert.False(OperazioniArch.Valido("eliminazione"));
        Assert.False(OperazioniArch.Valido(string.Empty));
    }

    [Fact]
    public void SchedaArch_DeserializzaEsempioMinimo()
    {
        const string json = """
        {
          "id": "checkout-base",
          "titolo": "Checkout e-commerce",
          "livello": "base",
          "scenario": "Un negozio riceve 50 ordini al minuto e deve non perderne nessuno.",
          "operazione": "Un cliente conferma l'ordine",
          "varianti": [
            {
              "id": "v1",
              "componenti": [
                {
                  "id": "api",
                  "nome": "API Ordini",
                  "dettaglio": "ASP.NET",
                  "ruolo": "servizio",
                  "riga": 0,
                  "colonna": 0,
                  "istanze": 2,
                  "conStato": false,
                  "esposto": false
                },
                {
                  "id": "db",
                  "nome": "DB Ordini",
                  "dettaglio": "PostgreSQL",
                  "ruolo": "archivio",
                  "riga": 0,
                  "colonna": 1,
                  "istanze": 1,
                  "conStato": true,
                  "esposto": false
                }
              ],
              "collegamenti": [
                {
                  "id": "api-db",
                  "da": "api",
                  "a": "db",
                  "etichetta": "scrittura",
                  "operazione": "scrittura",
                  "sincrono": true
                }
              ],
              "percorso": ["api", "db"],
              "spiegazionePercorso": "L'API riceve la richiesta e salva sul database.",
              "difetti": [
                {
                  "elementi": ["db"],
                  "tipo": "PuntoSingoloGuasto",
                  "indizio": "Guarda la ridondanza del livello dati.",
                  "spiegazione": "Il database ha una sola istanza.",
                  "correzioni": [
                    { "testo": "Aggiungi una replica in standby", "giusta": true },
                    { "testo": "Metti una cache davanti all'API", "giusta": false },
                    { "testo": "Riduci le istanze dell'API", "giusta": false }
                  ]
                }
              ],
              "eventi": [
                {
                  "testo": "Il nodo DB si riavvia per manutenzione.",
                  "esito": "Gli ordini falliscono fino al riavvio.",
                  "espone": true
                },
                {
                  "testo": "Una delle due istanze API viene aggiornata.",
                  "esito": "L'altra istanza continua a servire il traffico.",
                  "espone": false
                }
              ]
            }
          ]
        }
        """;

        var scheda = JsonSerializer.Deserialize<SchedaArch>(json, StorageService.OpzioniLettura);

        Assert.NotNull(scheda);
        Assert.Equal("checkout-base", scheda.Id);
        Assert.Equal("Checkout e-commerce", scheda.Titolo);
        Assert.Equal(LivelliLab.Base, scheda.Livello);
        Assert.Equal("Un negozio riceve 50 ordini al minuto e deve non perderne nessuno.", scheda.Scenario);
        Assert.Equal("Un cliente conferma l'ordine", scheda.Operazione);

        var variante = Assert.Single(scheda.Varianti);
        Assert.Equal("v1", variante.Id);
        Assert.Equal(2, variante.Componenti.Count);
        Assert.Equal("api", variante.Componenti[0].Id);
        Assert.Equal(RuoliArch.Servizio, variante.Componenti[0].Ruolo);
        Assert.Equal(2, variante.Componenti[0].Istanze);
        Assert.Equal(1, variante.Componenti[1].Colonna);
        Assert.True(variante.Componenti[1].ConStato);

        var collegamento = Assert.Single(variante.Collegamenti);
        Assert.Equal("api-db", collegamento.Id);
        Assert.Equal(OperazioniArch.Scrittura, collegamento.Operazione);
        Assert.True(collegamento.Sincrono);

        Assert.Equal(new[] { "api", "db" }, variante.Percorso);
        Assert.Equal("L'API riceve la richiesta e salva sul database.", variante.SpiegazionePercorso);

        var difetto = Assert.Single(variante.Difetti);
        Assert.Equal(new[] { "db" }, difetto.Elementi);
        Assert.Equal(TipiDifettoArch.PuntoSingoloGuasto, difetto.Tipo);
        Assert.Equal(3, difetto.Correzioni.Count);
        Assert.Single(difetto.Correzioni, c => c.Giusta);

        Assert.Equal(2, variante.Eventi.Count);
        Assert.True(variante.Eventi[0].Espone);
        Assert.False(variante.Eventi[1].Espone);
    }

    [Fact]
    public void TraduzioneSchedaArch_DeserializzaTuttiICampi()
    {
        const string json = """
        {
          "titolo": "E-commerce checkout",
          "scenario": "A shop handles 50 orders per minute.",
          "operazione": "A customer places an order",
          "varianti": {
            "v1": {
              "spiegazionePercorso": "The API writes to the database.",
              "componenti": {
                "api": { "nome": "Orders API", "dettaglio": "ASP.NET" }
              },
              "collegamenti": {
                "api-db": "write"
              },
              "difetti": [
                {
                  "indizio": "Check data tier redundancy.",
                  "spiegazione": "The database runs as a single instance.",
                  "correzioni": [
                    "Add a standby replica",
                    "Put a cache in front of the API",
                    "Scale down API instances"
                  ]
                }
              ],
              "eventi": [
                {
                  "testo": "The DB node restarts.",
                  "esito": "Orders fail until restart completes."
                }
              ]
            }
          }
        }
        """;

        var tr = JsonSerializer.Deserialize<TraduzioneSchedaArch>(json, StorageService.OpzioniLettura);

        Assert.NotNull(tr);
        Assert.Equal("E-commerce checkout", tr.Titolo);
        Assert.Equal("A shop handles 50 orders per minute.", tr.Scenario);
        Assert.Equal("A customer places an order", tr.Operazione);
        Assert.True(tr.Varianti.TryGetValue("v1", out var tv));
        Assert.NotNull(tv);
        Assert.Equal("The API writes to the database.", tv.SpiegazionePercorso);
        Assert.Equal("Orders API", tv.Componenti?["api"].Nome);
        Assert.Equal("write", tv.Collegamenti?["api-db"]);
        Assert.Equal("Check data tier redundancy.", tv.Difetti?[0].Indizio);
        Assert.Equal(3, tv.Difetti?[0].Correzioni?.Count);
        Assert.Equal("The DB node restarts.", tv.Eventi?[0].Testo);
    }
}
