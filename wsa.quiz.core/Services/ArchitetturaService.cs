using System.Text.Json;
using Wsa.Quiz.Core.Models;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.Core.Services;

/// <summary>
/// Caricamento, identificazione, correzione e selezione delle schede del Laboratorio di architettura.
/// </summary>
public static class ArchitetturaService
{
    /// <summary>Identificativo del tema negli id delle domande e nelle pause.</summary>
    public const string IdTema = "arch";

    /// <summary>Nome canonico in italiano usato come prefisso di <see cref="MateriaNome"/>.</summary>
    public const string NomeCanonico = "Architettura";

    /// <summary>Nome canonico di materia salvato in cronologia e statistiche.</summary>
    public static string MateriaNome => NomeCanonico + LaboratorioService.SuffissoMateria;

    public const string PassoPercorso = "percorso";
    public const string PassoDifetto = "difetto";
    public const string PassoEvento = "evento";

    /// <summary>
    /// Carica tutte le schede valide dalla cartella <c>laboratorio/arch/</c>,
    /// scartando senza eccezioni i file illeggibili o respinti da <see cref="ValidatoreSchedeArch.Verifica"/>,
    /// e sovrapponendo l'eventuale traduzione per <paramref name="lingua"/>.
    /// </summary>
    public static List<SchedaArch> CaricaSchede(IFonteDati fonte, string lingua = Lingue.Base)
    {
        var risultato = new List<SchedaArch>();
        foreach (var file in fonte.ElencaJson($"laboratorio/{IdTema}").OrderBy(f => f, StringComparer.Ordinal))
        {
            try
            {
                string json = fonte.LeggiTesto(file);
                var scheda = JsonSerializer.Deserialize<SchedaArch>(json, StorageService.OpzioniLettura);
                if (scheda == null || ValidatoreSchedeArch.Verifica(scheda).Count > 0)
                {
                    Console.Error.WriteLine($"[ATTENZIONE] Scheda architettura non valida in '{file}', scartata.");
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(lingua) && lingua != Lingue.Base)
                    ApplicaTraduzione(fonte, scheda, lingua);

                risultato.Add(scheda);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[ATTENZIONE] Impossibile leggere '{file}': {ex.Message}");
            }
        }
        return risultato;
    }

    /// <summary>
    /// Sovrappone i testi tradotti da <c>traduzioni/&lt;lingua&gt;/laboratorio/arch/&lt;schedaId&gt;.json</c>.
    /// Mai bloccante: file assente o rotto lascia la scheda in italiano;
    /// campi nulli o vuoti e collezioni posizionali con conteggio diverso restano in italiano.
    /// </summary>
    private static void ApplicaTraduzione(IFonteDati fonte, SchedaArch scheda, string lingua)
    {
        string percorso = $"traduzioni/{lingua}/laboratorio/{IdTema}/{scheda.Id}.json";
        if (!fonte.Esiste(percorso)) return;

        TraduzioneSchedaArch? t;
        try
        {
            t = JsonSerializer.Deserialize<TraduzioneSchedaArch>(fonte.LeggiTesto(percorso), StorageService.OpzioniLettura);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[ATTENZIONE] Traduzione '{percorso}' illeggibile: {ex.Message}");
            return;
        }
        if (t == null) return;

        if (!string.IsNullOrWhiteSpace(t.Titolo)) scheda.Titolo = t.Titolo;
        if (!string.IsNullOrWhiteSpace(t.Scenario)) scheda.Scenario = t.Scenario;
        if (!string.IsNullOrWhiteSpace(t.Operazione)) scheda.Operazione = t.Operazione;
        if (t.Varianti == null) return;

        var perId = new Dictionary<string, VarianteArch>(StringComparer.Ordinal);
        foreach (var v in scheda.Varianti)
            perId.TryAdd(v.Id, v);

        foreach (var (varId, tv) in t.Varianti)
        {
            if (tv == null) continue;
            if (!perId.TryGetValue(varId, out var variante))
            {
                Console.Error.WriteLine($"[ATTENZIONE] {percorso}: variante '{varId}' senza corrispondenza.");
                continue;
            }

            if (!string.IsNullOrWhiteSpace(tv.SpiegazionePercorso))
                variante.SpiegazionePercorso = tv.SpiegazionePercorso;

            if (tv.Componenti != null)
            {
                foreach (var c in variante.Componenti)
                {
                    if (!tv.Componenti.TryGetValue(c.Id, out var tc) || tc == null) continue;
                    if (!string.IsNullOrWhiteSpace(tc.Nome)) c.Nome = tc.Nome;
                    if (!string.IsNullOrWhiteSpace(tc.Dettaglio)) c.Dettaglio = tc.Dettaglio;
                }
            }

            if (tv.Collegamenti != null)
            {
                foreach (var k in variante.Collegamenti)
                {
                    if (tv.Collegamenti.TryGetValue(k.Id, out var etichetta) && !string.IsNullOrWhiteSpace(etichetta))
                        k.Etichetta = etichetta;
                }
            }

            if (tv.Difetti != null)
            {
                if (tv.Difetti.Count != variante.Difetti.Count)
                {
                    Console.Error.WriteLine($"[ATTENZIONE] {percorso}: variante '{varId}' ha {tv.Difetti.Count} difetti invece di {variante.Difetti.Count}.");
                }
                else
                {
                    for (int i = 0; i < variante.Difetti.Count; i++)
                    {
                        var td = tv.Difetti[i];
                        if (td == null) continue;
                        var difetto = variante.Difetti[i];
                        if (!string.IsNullOrWhiteSpace(td.Indizio)) difetto.Indizio = td.Indizio;
                        if (!string.IsNullOrWhiteSpace(td.Spiegazione)) difetto.Spiegazione = td.Spiegazione;

                        if (td.Correzioni != null)
                        {
                            if (td.Correzioni.Count != difetto.Correzioni.Count)
                            {
                                Console.Error.WriteLine($"[ATTENZIONE] {percorso}: variante '{varId}' difetto #{i + 1} ha {td.Correzioni.Count} correzioni invece di {difetto.Correzioni.Count}.");
                            }
                            else
                            {
                                for (int j = 0; j < difetto.Correzioni.Count; j++)
                                {
                                    if (!string.IsNullOrWhiteSpace(td.Correzioni[j]))
                                        difetto.Correzioni[j].Testo = td.Correzioni[j];
                                }
                            }
                        }
                    }
                }
            }

            if (tv.Eventi != null)
            {
                if (tv.Eventi.Count != variante.Eventi.Count)
                {
                    Console.Error.WriteLine($"[ATTENZIONE] {percorso}: variante '{varId}' ha {tv.Eventi.Count} eventi invece di {variante.Eventi.Count}.");
                }
                else
                {
                    for (int i = 0; i < variante.Eventi.Count; i++)
                    {
                        var te = tv.Eventi[i];
                        if (te == null) continue;
                        if (!string.IsNullOrWhiteSpace(te.Testo)) variante.Eventi[i].Testo = te.Testo;
                        if (!string.IsNullOrWhiteSpace(te.Esito)) variante.Eventi[i].Esito = te.Esito;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Costruisce l'id stabile di un passo per la cronologia:
    /// <c>lab:arch:&lt;scheda&gt;:&lt;variante&gt;:&lt;passo&gt;</c>.
    /// </summary>
    public static string IdPasso(SchedaArch s, VarianteArch v, string passo) =>
        $"lab:{IdTema}:{s.Id}:{v.Id}:{passo}";

    // ------------------------------------------------------------------ REGOLE DI CORREZIONE

    /// <summary>
    /// Verifica la risposta al passo 1 "Prevedi" in base al livello:
    /// base = ultimo componente di <see cref="VarianteArch.Percorso"/> con un collegamento in ingresso
    /// di operazione <c>scrittura</c> (o l'ultimo del percorso se nessuno);
    /// media = stesso insieme di componenti (ordine libero);
    /// alta = sequenza esatta nell'ordine di <see cref="VarianteArch.Percorso"/>.
    /// </summary>
    public static bool PercorsoCorretto(VarianteArch? v, string? livello, IReadOnlyList<string>? tocchi)
    {
        if (v?.Percorso == null || v.Percorso.Count == 0 || tocchi == null || string.IsNullOrEmpty(livello))
            return false;

        if (string.Equals(livello, LivelliLab.Base, StringComparison.OrdinalIgnoreCase))
        {
            string bersaglio = BersaglioPercorsoBase(v);
            return tocchi.Count == 1 && string.Equals(tocchi[0], bersaglio, StringComparison.Ordinal);
        }

        if (string.Equals(livello, LivelliLab.Media, StringComparison.OrdinalIgnoreCase))
        {
            var atteso = new HashSet<string>(v.Percorso, StringComparer.Ordinal);
            return atteso.SetEquals(tocchi);
        }

        if (string.Equals(livello, LivelliLab.Alta, StringComparison.OrdinalIgnoreCase))
        {
            return tocchi.Count == v.Percorso.Count
                && tocchi.SequenceEqual(v.Percorso, StringComparer.Ordinal);
        }

        return false;
    }

    private static string BersaglioPercorsoBase(VarianteArch v)
    {
        var collegamenti = v.Collegamenti;
        if (collegamenti != null)
        {
            for (int i = v.Percorso.Count - 1; i >= 0; i--)
            {
                string compId = v.Percorso[i];
                bool haScritturaInIngresso = collegamenti.Any(k =>
                    k != null &&
                    string.Equals(k.A, compId, StringComparison.Ordinal) &&
                    string.Equals(k.Operazione, OperazioniArch.Scrittura, StringComparison.Ordinal));
                if (haScritturaInIngresso)
                    return compId;
            }
        }

        return v.Percorso[^1];
    }

    /// <summary>Restituisce il difetto che contiene <paramref name="elementoId"/>, oppure null.</summary>
    public static DifettoArch? DifettoDi(VarianteArch? v, string? elementoId)
    {
        if (v?.Difetti == null || string.IsNullOrEmpty(elementoId))
            return null;

        return v.Difetti.FirstOrDefault(d =>
            d?.Elementi != null && d.Elementi.Contains(elementoId, StringComparer.Ordinal));
    }

    /// <summary>True se <paramref name="elementoId"/> appartiene a un difetto con <paramref name="tipo"/>.</summary>
    public static bool TipoCorretto(VarianteArch? v, string? elementoId, string? tipo)
    {
        var difetto = DifettoDi(v, elementoId);
        return difetto != null && string.Equals(difetto.Tipo, tipo, StringComparison.Ordinal);
    }

    /// <summary>True se <paramref name="indiceCorrezione"/> indica la correzione giusta per il difetto di <paramref name="elementoId"/>.</summary>
    public static bool CorrezioneCorretta(VarianteArch? v, string? elementoId, int indiceCorrezione)
    {
        var difetto = DifettoDi(v, elementoId);
        if (difetto?.Correzioni == null || indiceCorrezione < 0 || indiceCorrezione >= difetto.Correzioni.Count)
            return false;

        return difetto.Correzioni[indiceCorrezione].Giusta;
    }

    /// <summary>True se l'evento candidato all'indice indicato espone un difetto.</summary>
    public static bool EventoCorretto(VarianteArch? v, int indice)
    {
        if (v?.Eventi == null || indice < 0 || indice >= v.Eventi.Count)
            return false;

        return v.Eventi[indice].Espone;
    }

    /// <summary>
    /// Calcola il punteggio normalizzato (0..1) della review completa (livello alta):
    /// per ogni difetto con segni M sul suo insieme: se esiste almeno un segno col tipo giusto → +1
    /// e −1 per ogni segno con tipo diverso; altrimenti (M non vuoto) → +0,5 e −1 per ogni segno
    /// oltre il primo; inoltre −1 per ogni segno su elementi fuori da tutti gli insiemi.
    /// </summary>
    public static double PunteggioReview(VarianteArch? v, IReadOnlyDictionary<string, string>? segni)
    {
        if (v?.Difetti == null || v.Difetti.Count == 0 || segni == null || segni.Count == 0)
            return 0.0;

        double totale = 0.0;
        var elementiDifetti = new HashSet<string>(StringComparer.Ordinal);

        foreach (var d in v.Difetti)
        {
            if (d?.Elementi == null) continue;
            foreach (var el in d.Elementi)
                elementiDifetti.Add(el);

            var marcati = new List<string>();
            foreach (var el in d.Elementi)
            {
                if (segni.TryGetValue(el, out var tipoSegnato))
                    marcati.Add(tipoSegnato);
            }

            if (marcati.Count == 0) continue;

            if (marcati.Any(t => string.Equals(t, d.Tipo, StringComparison.Ordinal)))
            {
                totale += 1.0;
                foreach (var t in marcati)
                {
                    if (!string.Equals(t, d.Tipo, StringComparison.Ordinal))
                        totale -= 1.0;
                }
            }
            else
            {
                totale += 0.5 - (marcati.Count - 1);
            }
        }

        foreach (var (el, _) in segni)
        {
            if (!elementiDifetti.Contains(el))
                totale -= 1.0;
        }

        return Math.Clamp(totale / v.Difetti.Count, 0.0, 1.0);
    }

    /// <summary>
    /// Etichetta canonica (italiana) del primo difetto mancato o segnato con tipo sbagliato;
    /// se tutti i difetti sono stati individuati correttamente, restituisce la categoria di <c>Difetti[0]</c>.
    /// </summary>
    public static string CategoriaPassoDifetto(VarianteArch? v, IReadOnlyDictionary<string, string>? segni)
    {
        if (v?.Difetti == null || v.Difetti.Count == 0)
            return string.Empty;

        if (segni != null && segni.Count > 0)
        {
            foreach (var d in v.Difetti)
            {
                if (d?.Elementi == null) continue;
                bool trovatoGiusto = false;
                bool tipoSbagliato = false;
                foreach (var el in d.Elementi)
                {
                    if (!segni.TryGetValue(el, out var tipo)) continue;
                    if (string.Equals(tipo, d.Tipo, StringComparison.Ordinal))
                        trovatoGiusto = true;
                    else
                        tipoSbagliato = true;
                }

                if (!trovatoGiusto || tipoSbagliato)
                    return TipiDifettoArch.EtichettaCanonica(d.Tipo);
            }
        }

        return TipiDifettoArch.EtichettaCanonica(v.Difetti[0].Tipo);
    }

    // ------------------------------------------------------------------ SELEZIONE E SESSIONI

    /// <summary>
    /// Seleziona al massimo <paramref name="quante"/> coppie (scheda, variante) del livello richiesto,
    /// garantendo al più un elemento per scheda (stesse regole di <see cref="LaboratorioService.Prepara"/>).
    /// </summary>
    public static List<(SchedaArch Scheda, VarianteArch Variante)> Prepara(
        IEnumerable<SchedaArch> schede,
        string livello,
        bool ripassa,
        int quante,
        IEnumerable<RisultatoQuiz> cronologia,
        Random rnd)
    {
        if (schede == null || quante <= 0) return new();

        var filtrate = schede
            .Where(s => s.Varianti.Count > 0 && string.Equals(s.Livello, livello, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (filtrate.Count == 0) return new();

        var storico = LaboratorioService.EstraiStoricoVarianti(cronologia);

        if (ripassa)
        {
            var daRipassare = new List<(SchedaArch Scheda, VarianteArch Variante, DateTime DataOra)>();
            foreach (var scheda in filtrate)
            {
                (VarianteArch Variante, DateTime DataOra)? scelta = null;
                foreach (var v in scheda.Varianti)
                {
                    if (!storico.TryGetValue((IdTema, scheda.Id, v.Id), out var stato) || !stato.Sbagliata)
                        continue;
                    if (scelta == null || stato.DataOra < scelta.Value.DataOra)
                        scelta = (v, stato.DataOra);
                }
                if (scelta != null)
                    daRipassare.Add((scheda, scelta.Value.Variante, scelta.Value.DataOra));
            }

            return daRipassare
                .OrderBy(x => x.DataOra)
                .Take(quante)
                .Select(x => (x.Scheda, x.Variante))
                .ToList();
        }

        var conNuove = new List<(SchedaArch Scheda, VarianteArch Variante)>();
        var tutteViste = new List<(SchedaArch Scheda, VarianteArch Variante, DateTime DataOra)>();

        foreach (var scheda in filtrate)
        {
            var nuove = new List<VarianteArch>();
            VarianteArch? menoRecente = null;
            DateTime dataMinima = DateTime.MaxValue;

            foreach (var v in scheda.Varianti)
            {
                if (!storico.TryGetValue((IdTema, scheda.Id, v.Id), out var stato))
                {
                    nuove.Add(v);
                }
                else if (menoRecente == null || stato.DataOra < dataMinima)
                {
                    menoRecente = v;
                    dataMinima = stato.DataOra;
                }
            }

            if (nuove.Count > 0)
                conNuove.Add((scheda, nuove[rnd.Next(nuove.Count)]));
            else if (menoRecente != null)
                tutteViste.Add((scheda, menoRecente, dataMinima));
        }

        // Fisher-Yates sulle schede con almeno una variante mai vista
        for (int i = conNuove.Count - 1; i > 0; i--)
        {
            int j = rnd.Next(i + 1);
            (conNuove[i], conNuove[j]) = (conNuove[j], conNuove[i]);
        }

        return conNuove
            .Concat(tutteViste.OrderBy(x => x.DataOra).Select(x => (x.Scheda, x.Variante)))
            .Take(quante)
            .ToList();
    }

    /// <summary>
    /// Restituisce per il livello indicato: numero di schede con almeno una variante mai vista,
    /// totale schede disponibili e numero di schede con almeno una variante da ripassare.
    /// </summary>
    public static (int Nuove, int Totale, int DaRipassare) Conteggi(
        IEnumerable<SchedaArch> schede,
        string livello,
        IEnumerable<RisultatoQuiz> cronologia)
    {
        if (schede == null) return (0, 0, 0);

        var filtrate = schede
            .Where(s => s.Varianti.Count > 0 && string.Equals(s.Livello, livello, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (filtrate.Count == 0) return (0, 0, 0);

        var storico = LaboratorioService.EstraiStoricoVarianti(cronologia);
        int nuove = 0;
        int daRipassare = 0;

        foreach (var s in filtrate)
        {
            if (s.Varianti.Any(v => !storico.ContainsKey((IdTema, s.Id, v.Id))))
                nuove++;
            if (s.Varianti.Any(v => storico.TryGetValue((IdTema, s.Id, v.Id), out var st) && st.Sbagliata))
                daRipassare++;
        }

        return (nuove, filtrate.Count, daRipassare);
    }

    /// <summary>
    /// Dagli id sbagliati (<c>lab:arch:&lt;scheda&gt;:&lt;variante&gt;:&lt;passo&gt;</c>)
    /// ricava le coppie (scheda, variante) ancora esistenti in <paramref name="schede"/>,
    /// mantenendo al più una coppia per scheda (la prima incontrata) e ignorando gli id di codice.
    /// </summary>
    public static List<(SchedaArch Scheda, VarianteArch Variante)> CoppieDaId(
        IEnumerable<SchedaArch>? schede,
        IEnumerable<string>? idSbagliati)
    {
        var risultato = new List<(SchedaArch Scheda, VarianteArch Variante)>();
        if (schede == null || idSbagliati == null) return risultato;

        var perChiave = new Dictionary<(string SchedaId, string VarianteId), (SchedaArch Scheda, VarianteArch Variante)>();
        foreach (var s in schede)
        {
            foreach (var v in s.Varianti)
                perChiave.TryAdd((s.Id, v.Id), (s, v));
        }

        if (perChiave.Count == 0) return risultato;

        var schedeViste = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in idSbagliati)
        {
            if (string.IsNullOrEmpty(id)) continue;
            var parti = id.Split(':');
            if (parti.Length != 5 ||
                !string.Equals(parti[0], "lab", StringComparison.Ordinal) ||
                !string.Equals(parti[1], IdTema, StringComparison.Ordinal))
            {
                continue;
            }

            if (!perChiave.TryGetValue((parti[2], parti[3]), out var coppia)) continue;
            if (!schedeViste.Add(parti[2])) continue;
            risultato.Add(coppia);
        }

        return risultato;
    }

    /// <summary>
    /// Ricostruisce le coppie e l'indice corrente di una <see cref="PausaLaboratorio"/>
    /// rispetto alle <paramref name="schede"/> disponibili, saltando le schede non più presenti.
    /// Ogni voce mancante prima di <see cref="PausaLaboratorio.IndiceScheda"/> fa scalare l'indice di 1.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Se la pausa non appartiene all'architettura, non è valida, ha una voce malformata,
    /// oppure non resta alcuna coppia da svolgere.
    /// </exception>
    public static (List<(SchedaArch Scheda, VarianteArch Variante)> Coppie, int Indice)
        RicostruisciPausa(PausaLaboratorio pausa, IReadOnlyList<SchedaArch> schede)
    {
        if (pausa == null || pausa.Coppie == null || pausa.Coppie.Count == 0)
            throw new InvalidOperationException(Strings.Lab_PausaOrfana);

        if (pausa.IndiceScheda < 0 || pausa.IndiceScheda >= pausa.Coppie.Count)
            throw new InvalidOperationException(Strings.Lab_PausaOrfana);

        if (!string.Equals(pausa.Linguaggio, IdTema, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(pausa.Linguaggio, NomeCanonico, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(Strings.Lab_PausaOrfana);
        }

        var perChiave = new Dictionary<(string SchedaId, string VarianteId), (SchedaArch Scheda, VarianteArch Variante)>();
        if (schede != null)
        {
            foreach (var s in schede)
            {
                if (s == null || s.Varianti == null) continue;
                foreach (var v in s.Varianti)
                    perChiave.TryAdd((s.Id, v.Id), (s, v));
            }
        }

        var coppie = new List<(SchedaArch Scheda, VarianteArch Variante)>(pausa.Coppie.Count);
        int indice = pausa.IndiceScheda;

        for (int i = 0; i < pausa.Coppie.Count; i++)
        {
            var voce = pausa.Coppie[i];
            if (string.IsNullOrEmpty(voce))
                throw new InvalidOperationException(Strings.Lab_PausaOrfana);

            int sep = voce.IndexOf('/');
            if (sep <= 0 || sep >= voce.Length - 1)
                throw new InvalidOperationException(Strings.Lab_PausaOrfana);

            string schedaId = voce[..sep];
            string varianteId = voce[(sep + 1)..];
            if (!perChiave.TryGetValue((schedaId, varianteId), out var coppia))
            {
                if (i < pausa.IndiceScheda)
                    indice--;
                continue;
            }

            coppie.Add(coppia);
        }

        if (coppie.Count == 0 || indice < 0 || indice >= coppie.Count)
            throw new InvalidOperationException(Strings.Lab_PausaOrfana);

        return (coppie, indice);
    }
}
