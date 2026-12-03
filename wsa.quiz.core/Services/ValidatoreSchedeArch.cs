using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;

namespace Wsa.Quiz.Core.Services;

/// <summary>
/// Validazione strutturale e di plausibilità delle schede JSON del Laboratorio di architettura
/// (spec §6.2 punti 1 e 2).
/// </summary>
public static class ValidatoreSchedeArch
{
    /// <summary>
    /// Verifica coerenza strutturale e plausibilità di <paramref name="s"/>.
    /// Restituisce una lista vuota se la scheda è valida; ogni errore nomina scheda, variante ed elemento coinvolto.
    /// </summary>
    public static List<string> Verifica(SchedaArch? s)
    {
        var errori = new List<string>();
        if (s == null)
        {
            errori.Add("scheda nulla");
            return errori;
        }

        string idLabel = string.IsNullOrWhiteSpace(s.Id) ? "(senza id)" : s.Id.Trim();

        if (string.IsNullOrWhiteSpace(s.Id))
            errori.Add($"scheda '{idLabel}': id mancante");
        else if (!ValidatoreImportSchede.IdValido(s.Id))
            errori.Add($"scheda '{idLabel}': id non valido (usa solo lettere minuscole a-z, cifre 0-9 e trattini)");

        string livello = s.Livello ?? string.Empty;
        bool livelloValido = !string.IsNullOrEmpty(livello)
            && LivelliLab.Tutti.Contains(livello, StringComparer.Ordinal);
        if (!livelloValido)
            errori.Add($"scheda '{idLabel}': livello '{livello}' non valido (ammessi: {string.Join(", ", LivelliLab.Tutti)})");

        if (string.IsNullOrWhiteSpace(s.Titolo))
            errori.Add($"scheda '{idLabel}': titolo mancante");
        if (string.IsNullOrWhiteSpace(s.Scenario))
            errori.Add($"scheda '{idLabel}': scenario mancante");
        if (string.IsNullOrWhiteSpace(s.Operazione))
            errori.Add($"scheda '{idLabel}': operazione mancante");

        if (s.Varianti == null || s.Varianti.Count is < 2 or > 4)
            errori.Add($"scheda '{idLabel}': servono da 2 a 4 varianti (trovate {s.Varianti?.Count ?? 0})");

        if (s.Varianti != null)
        {
            var idVarianti = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < s.Varianti.Count; i++)
                VerificaVariante(s.Varianti[i], i, idLabel, livello, livelloValido, idVarianti, errori);
        }

        return errori;
    }

    private static void VerificaVariante(
        VarianteArch? v,
        int index,
        string idLabel,
        string livello,
        bool livelloValido,
        HashSet<string> idVarianti,
        List<string> errori)
    {
        if (v == null)
        {
            errori.Add($"scheda '{idLabel}', variante #{index + 1}: variante nulla");
            return;
        }

        string vLabel = string.IsNullOrWhiteSpace(v.Id) ? $"#{index + 1}" : v.Id.Trim();

        if (string.IsNullOrWhiteSpace(v.Id))
            errori.Add($"scheda '{idLabel}', variante '{vLabel}': id variante mancante");
        else if (!idVarianti.Add(v.Id))
            errori.Add($"scheda '{idLabel}', variante '{vLabel}': id variante duplicato");

        if (string.IsNullOrWhiteSpace(v.SpiegazionePercorso))
            errori.Add($"scheda '{idLabel}', variante '{vLabel}': spiegazionePercorso mancante");

        var componentiPerId = VerificaComponenti(v, idLabel, vLabel, errori);
        var collegamentiPerId = VerificaCollegamenti(v, idLabel, vLabel, componentiPerId, errori);
        VerificaPercorso(v, idLabel, vLabel, componentiPerId, errori);
        VerificaDifetti(v, idLabel, vLabel, livello, livelloValido, componentiPerId, collegamentiPerId, errori);
        VerificaEventi(v, idLabel, vLabel, errori);
    }

    private static Dictionary<string, ComponenteArch> VerificaComponenti(
        VarianteArch v,
        string idLabel,
        string vLabel,
        List<string> errori)
    {
        var componentiPerId = new Dictionary<string, ComponenteArch>(StringComparer.Ordinal);
        if (v.Componenti == null || v.Componenti.Count == 0)
        {
            errori.Add($"scheda '{idLabel}', variante '{vLabel}': componenti mancanti o vuoti");
            return componentiPerId;
        }

        var caselleUsate = new Dictionary<(int Riga, int Colonna), string>();

        for (int i = 0; i < v.Componenti.Count; i++)
        {
            var c = v.Componenti[i];
            if (c == null)
            {
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', componente #{i + 1}: componente nullo");
                continue;
            }

            string cLabel = string.IsNullOrWhiteSpace(c.Id) ? $"#{i + 1}" : c.Id.Trim();

            if (string.IsNullOrWhiteSpace(c.Id))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', componente '{cLabel}': id mancante");
            else if (!componentiPerId.TryAdd(c.Id, c))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', componente '{cLabel}': id componente duplicato");

            if (string.IsNullOrWhiteSpace(c.Nome))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', componente '{cLabel}': nome mancante");

            if (!RuoliArch.Valido(c.Ruolo ?? string.Empty))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', componente '{cLabel}': ruolo '{c.Ruolo}' non valido");

            if (c.Colonna is < 0 or > 2)
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', componente '{cLabel}': colonna {c.Colonna} fuori griglia (ammessi 0..2)");

            if (c.Riga < 0)
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', componente '{cLabel}': riga {c.Riga} negativa");

            if (c.Riga >= 0 && c.Colonna is >= 0 and <= 2)
            {
                if (!caselleUsate.TryAdd((c.Riga, c.Colonna), cLabel))
                {
                    string altro = caselleUsate[(c.Riga, c.Colonna)];
                    errori.Add($"scheda '{idLabel}', variante '{vLabel}', componente '{cLabel}': casella ({c.Riga},{c.Colonna}) già occupata da '{altro}'");
                }
            }

            if (c.Istanze < 1)
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', componente '{cLabel}': istanze {c.Istanze} deve essere >= 1");
        }

        return componentiPerId;
    }

    private static Dictionary<string, CollegamentoArch> VerificaCollegamenti(
        VarianteArch v,
        string idLabel,
        string vLabel,
        Dictionary<string, ComponenteArch> componentiPerId,
        List<string> errori)
    {
        var collegamentiPerId = new Dictionary<string, CollegamentoArch>(StringComparer.Ordinal);
        if (v.Collegamenti == null)
        {
            errori.Add($"scheda '{idLabel}', variante '{vLabel}': collegamenti mancanti");
            return collegamentiPerId;
        }

        for (int i = 0; i < v.Collegamenti.Count; i++)
        {
            var k = v.Collegamenti[i];
            if (k == null)
            {
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', collegamento #{i + 1}: collegamento nullo");
                continue;
            }

            string kLabel = string.IsNullOrWhiteSpace(k.Id) ? $"#{i + 1}" : k.Id.Trim();

            if (string.IsNullOrWhiteSpace(k.Id))
            {
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', collegamento '{kLabel}': id mancante");
            }
            else
            {
                if (componentiPerId.ContainsKey(k.Id))
                    errori.Add($"scheda '{idLabel}', variante '{vLabel}', collegamento '{kLabel}': id già usato da un componente");
                if (!collegamentiPerId.TryAdd(k.Id, k))
                    errori.Add($"scheda '{idLabel}', variante '{vLabel}', collegamento '{kLabel}': id collegamento duplicato");
            }

            if (string.IsNullOrWhiteSpace(k.Etichetta))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', collegamento '{kLabel}': etichetta mancante");

            if (!OperazioniArch.Valido(k.Operazione ?? string.Empty))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', collegamento '{kLabel}': operazione '{k.Operazione}' non valida");

            if (string.IsNullOrWhiteSpace(k.Da) || !componentiPerId.ContainsKey(k.Da))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', collegamento '{kLabel}': sorgente '{k.Da}' inesistente");

            if (string.IsNullOrWhiteSpace(k.A) || !componentiPerId.ContainsKey(k.A))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', collegamento '{kLabel}': destinazione '{k.A}' inesistente");
        }

        return collegamentiPerId;
    }

    private static void VerificaPercorso(
        VarianteArch v,
        string idLabel,
        string vLabel,
        Dictionary<string, ComponenteArch> componentiPerId,
        List<string> errori)
    {
        if (v.Percorso == null || v.Percorso.Count < 2)
        {
            errori.Add($"scheda '{idLabel}', variante '{vLabel}', percorso: servono almeno 2 componenti");
            return;
        }

        foreach (string compId in v.Percorso)
        {
            if (string.IsNullOrWhiteSpace(compId) || !componentiPerId.ContainsKey(compId))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', percorso '{compId}': componente inesistente");
        }

        var collegamenti = v.Collegamenti ?? [];
        for (int i = 0; i < v.Percorso.Count - 1; i++)
        {
            string da = v.Percorso[i] ?? string.Empty;
            string a = v.Percorso[i + 1] ?? string.Empty;
            bool collegato = collegamenti.Any(c =>
                c != null
                && string.Equals(c.Da, da, StringComparison.Ordinal)
                && string.Equals(c.A, a, StringComparison.Ordinal));

            if (!collegato)
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', percorso '{da}->{a}': nessun collegamento diretto");
        }
    }

    private static void VerificaDifetti(
        VarianteArch v,
        string idLabel,
        string vLabel,
        string livello,
        bool livelloValido,
        Dictionary<string, ComponenteArch> componentiPerId,
        Dictionary<string, CollegamentoArch> collegamentiPerId,
        List<string> errori)
    {
        var difetti = v.Difetti;
        if (livelloValido)
        {
            if (livello is LivelliLab.Base or LivelliLab.Media)
            {
                if (difetti == null || difetti.Count != 1)
                    errori.Add($"scheda '{idLabel}', variante '{vLabel}': il livello {livello} richiede esattamente 1 difetto");
            }
            else if (difetti == null || difetti.Count is < 2 or > 3)
            {
                errori.Add($"scheda '{idLabel}', variante '{vLabel}': il livello alta richiede da 2 a 3 difetti");
            }
        }

        if (difetti == null)
            return;

        var elementiUsati = new Dictionary<string, int>(StringComparer.Ordinal);

        for (int i = 0; i < difetti.Count; i++)
        {
            var d = difetti[i];
            string dLabel = string.IsNullOrWhiteSpace(d?.Tipo)
                ? $"difetto #{i + 1}"
                : $"difetto #{i + 1} ({d.Tipo})";

            if (d == null)
            {
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}: difetto nullo");
                continue;
            }

            bool elementiTuttiValidi = true;
            if (d.Elementi == null || d.Elementi.Count == 0)
            {
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}: elementi mancanti o vuoti");
                elementiTuttiValidi = false;
            }
            else
            {
                var vistiNelDifetto = new HashSet<string>(StringComparer.Ordinal);
                foreach (string elId in d.Elementi)
                {
                    if (string.IsNullOrWhiteSpace(elId) ||
                        (!componentiPerId.ContainsKey(elId) && !collegamentiPerId.ContainsKey(elId)))
                    {
                        errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}, elemento '{elId}': elemento inesistente");
                        elementiTuttiValidi = false;
                        continue;
                    }

                    if (!vistiNelDifetto.Add(elId))
                        errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}, elemento '{elId}': duplicato nello stesso difetto");

                    if (elementiUsati.TryGetValue(elId, out int altro))
                        errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}, elemento '{elId}': già assegnato al difetto #{altro} (insiemi non disgiunti)");
                    else
                        elementiUsati[elId] = i + 1;
                }
            }

            bool tipoValido = TipiDifettoArch.Valido(d.Tipo ?? string.Empty);
            if (!tipoValido)
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}: tipo difetto '{d.Tipo}' non valido");

            if (string.IsNullOrWhiteSpace(d.Indizio))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}: indizio mancante");
            if (string.IsNullOrWhiteSpace(d.Spiegazione))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}: spiegazione mancante");

            if (livelloValido)
                VerificaCorrezioni(d, livello, idLabel, vLabel, dLabel, errori);

            if (tipoValido && elementiTuttiValidi)
                VerificaPlausibilita(v, d, idLabel, vLabel, dLabel, componentiPerId, collegamentiPerId, errori);
        }
    }

    private static void VerificaCorrezioni(
        DifettoArch d,
        string livello,
        string idLabel,
        string vLabel,
        string dLabel,
        List<string> errori)
    {
        if (livello == LivelliLab.Media)
        {
            if (d.Correzioni == null || d.Correzioni.Count != 3)
            {
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}: il livello media richiede esattamente 3 correzioni");
                return;
            }

            int giuste = 0;
            var testiVisti = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < d.Correzioni.Count; i++)
            {
                var c = d.Correzioni[i];
                if (c == null)
                {
                    errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}: correzione #{i + 1} nulla");
                    continue;
                }

                string testo = (c.Testo ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(testo))
                    errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}: testo della correzione #{i + 1} mancante");
                else if (!testiVisti.Add(testo))
                    errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}: correzione duplicata '{testo}'");

                if (c.Giusta)
                    giuste++;
            }

            if (giuste != 1)
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}: il livello media richiede esattamente 1 correzione giusta (trovate {giuste})");
        }
        else if (d.Correzioni != null && d.Correzioni.Count > 0)
        {
            errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}: le correzioni devono essere assenti a livello {livello}");
        }
    }

    private static void VerificaEventi(
        VarianteArch v,
        string idLabel,
        string vLabel,
        List<string> errori)
    {
        if (v.Eventi == null || v.Eventi.Count is < 3 or > 4)
        {
            errori.Add($"scheda '{idLabel}', variante '{vLabel}', eventi: servono da 3 a 4 eventi (trovati {v.Eventi?.Count ?? 0})");
            return;
        }

        bool almenoUnoEspone = false;
        bool almenoUnoSano = false;

        for (int i = 0; i < v.Eventi.Count; i++)
        {
            var e = v.Eventi[i];
            string eLabel = $"evento #{i + 1}";
            if (e == null)
            {
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', {eLabel}: evento nullo");
                continue;
            }

            if (string.IsNullOrWhiteSpace(e.Testo))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', {eLabel}: testo mancante");
            if (string.IsNullOrWhiteSpace(e.Esito))
                errori.Add($"scheda '{idLabel}', variante '{vLabel}', {eLabel}: esito mancante");

            if (e.Espone)
                almenoUnoEspone = true;
            else
                almenoUnoSano = true;
        }

        if (!almenoUnoEspone)
            errori.Add($"scheda '{idLabel}', variante '{vLabel}', eventi: almeno un evento deve esporre un difetto");
        if (!almenoUnoSano)
            errori.Add($"scheda '{idLabel}', variante '{vLabel}', eventi: almeno un evento non deve esporre alcun difetto");
    }

    private static void VerificaPlausibilita(
        VarianteArch v,
        DifettoArch d,
        string idLabel,
        string vLabel,
        string dLabel,
        Dictionary<string, ComponenteArch> componentiPerId,
        Dictionary<string, CollegamentoArch> collegamentiPerId,
        List<string> errori)
    {
        string? errore = d.Tipo switch
        {
            TipiDifettoArch.PuntoSingoloGuasto => VerificaPuntoSingoloGuasto(d, componentiPerId),
            TipiDifettoArch.ChiamateSincroneCatena => VerificaChiamateSincroneCatena(d, componentiPerId, collegamentiPerId),
            TipiDifettoArch.DatabaseCondiviso => VerificaDatabaseCondiviso(v, d, componentiPerId, collegamentiPerId),
            TipiDifettoArch.StatoSulNodo => VerificaStatoSulNodo(d, componentiPerId),
            TipiDifettoArch.InternoEsposto => VerificaInternoEsposto(v, d, componentiPerId),
            TipiDifettoArch.DoppiaScrittura => VerificaDoppiaScrittura(v, d, componentiPerId, collegamentiPerId),
            _ => null
        };

        if (errore != null)
            errori.Add($"scheda '{idLabel}', variante '{vLabel}', {dLabel}, elementi [{string.Join(", ", d.Elementi)}]: {errore}");
    }

    private static string? VerificaPuntoSingoloGuasto(
        DifettoArch d,
        Dictionary<string, ComponenteArch> componentiPerId)
    {
        foreach (string id in d.Elementi)
        {
            if (!componentiPerId.TryGetValue(id, out var c))
                return $"{TipiDifettoArch.PuntoSingoloGuasto} richiede componenti (elemento '{id}' non è un componente)";
            if (c.Istanze != 1 || string.Equals(c.Ruolo, RuoliArch.Client, StringComparison.Ordinal))
                return $"{TipiDifettoArch.PuntoSingoloGuasto} su '{id}' richiede istanze == 1 e ruolo diverso da 'client' (trovato istanze={c.Istanze}, ruolo='{c.Ruolo}')";
        }

        return null;
    }

    private static string? VerificaChiamateSincroneCatena(
        DifettoArch d,
        Dictionary<string, ComponenteArch> componentiPerId,
        Dictionary<string, CollegamentoArch> collegamentiPerId)
    {
        var frecceSincroneTraServizi = new List<CollegamentoArch>();
        foreach (string id in d.Elementi)
        {
            if (!collegamentiPerId.TryGetValue(id, out var k) || !k.Sincrono)
                continue;

            if (componentiPerId.TryGetValue(k.Da, out var da) &&
                componentiPerId.TryGetValue(k.A, out var a) &&
                string.Equals(da.Ruolo, RuoliArch.Servizio, StringComparison.Ordinal) &&
                string.Equals(a.Ruolo, RuoliArch.Servizio, StringComparison.Ordinal) &&
                !string.Equals(da.Id, a.Id, StringComparison.Ordinal))
            {
                frecceSincroneTraServizi.Add(k);
            }
        }

        bool trovataCatena = frecceSincroneTraServizi.Any(prima =>
            frecceSincroneTraServizi.Any(seconda =>
                !ReferenceEquals(prima, seconda) &&
                string.Equals(prima.A, seconda.Da, StringComparison.Ordinal) &&
                !string.Equals(prima.Da, seconda.A, StringComparison.Ordinal)));

        return trovataCatena
            ? null
            : $"{TipiDifettoArch.ChiamateSincroneCatena} richiede almeno 2 collegamenti sincroni consecutivi fra servizi distinti";
    }

    private static string? VerificaDatabaseCondiviso(
        VarianteArch v,
        DifettoArch d,
        Dictionary<string, ComponenteArch> componentiPerId,
        Dictionary<string, CollegamentoArch> collegamentiPerId)
    {
        var archivi = new HashSet<string>(StringComparer.Ordinal);
        bool haComponenti = false;

        foreach (string id in d.Elementi)
        {
            if (componentiPerId.TryGetValue(id, out var c))
            {
                haComponenti = true;
                if (string.Equals(c.Ruolo, RuoliArch.Archivio, StringComparison.Ordinal))
                    archivi.Add(c.Id);
            }
        }

        if (!haComponenti)
        {
            foreach (string id in d.Elementi)
            {
                if (collegamentiPerId.TryGetValue(id, out var k) &&
                    componentiPerId.TryGetValue(k.A, out var dest) &&
                    string.Equals(dest.Ruolo, RuoliArch.Archivio, StringComparison.Ordinal))
                {
                    archivi.Add(dest.Id);
                }
            }
        }

        var collegamenti = v.Collegamenti ?? [];
        foreach (string archId in archivi)
        {
            int serviziEntranti = collegamenti
                .Where(k => k != null &&
                            string.Equals(k.A, archId, StringComparison.Ordinal) &&
                            componentiPerId.TryGetValue(k.Da, out var src) &&
                            string.Equals(src.Ruolo, RuoliArch.Servizio, StringComparison.Ordinal))
                .Select(k => k!.Da)
                .Distinct(StringComparer.Ordinal)
                .Count();

            if (serviziEntranti >= 2)
                return null;
        }

        return $"{TipiDifettoArch.DatabaseCondiviso} richiede un componente 'archivio' con collegamenti entranti da almeno 2 componenti 'servizio' distinti";
    }

    private static string? VerificaStatoSulNodo(
        DifettoArch d,
        Dictionary<string, ComponenteArch> componentiPerId)
    {
        foreach (string id in d.Elementi)
        {
            if (!componentiPerId.TryGetValue(id, out var c))
                return $"{TipiDifettoArch.StatoSulNodo} richiede componenti (elemento '{id}' non è un componente)";
            if (!string.Equals(c.Ruolo, RuoliArch.Servizio, StringComparison.Ordinal) || !c.ConStato)
                return $"{TipiDifettoArch.StatoSulNodo} su '{id}' richiede ruolo 'servizio' e conStato=true (trovato ruolo='{c.Ruolo}', conStato={c.ConStato})";
        }

        return null;
    }

    private static string? VerificaInternoEsposto(
        VarianteArch v,
        DifettoArch d,
        Dictionary<string, ComponenteArch> componentiPerId)
    {
        var collegamenti = v.Collegamenti ?? [];
        foreach (string id in d.Elementi)
        {
            if (!componentiPerId.TryGetValue(id, out var c))
                return $"{TipiDifettoArch.InternoEsposto} richiede componenti (elemento '{id}' non è un componente)";

            if (!c.Esposto)
                return $"{TipiDifettoArch.InternoEsposto} su '{id}' richiede esposto=true";

            bool ruoloInterno = c.Ruolo is RuoliArch.Archivio or RuoliArch.Coda or RuoliArch.Cache;
            if (ruoloInterno)
                continue;

            if (string.Equals(c.Ruolo, RuoliArch.Servizio, StringComparison.Ordinal))
            {
                bool raggiuntoDaClient = collegamenti.Any(k =>
                    k != null &&
                    string.Equals(k.A, c.Id, StringComparison.Ordinal) &&
                    componentiPerId.TryGetValue(k.Da, out var src) &&
                    string.Equals(src.Ruolo, RuoliArch.Client, StringComparison.Ordinal));

                if (!raggiuntoDaClient)
                    continue;

                return $"{TipiDifettoArch.InternoEsposto} su '{id}' non è ammesso su un servizio di bordo raggiunto direttamente da un client";
            }

            return $"{TipiDifettoArch.InternoEsposto} su '{id}' non è ammesso sul ruolo '{c.Ruolo}'";
        }

        return null;
    }

    private static string? VerificaDoppiaScrittura(
        VarianteArch v,
        DifettoArch d,
        Dictionary<string, ComponenteArch> componentiPerId,
        Dictionary<string, CollegamentoArch> collegamentiPerId)
    {
        var serviziCandidati = new HashSet<string>(StringComparer.Ordinal);
        bool haComponenti = false;

        foreach (string id in d.Elementi)
        {
            if (componentiPerId.TryGetValue(id, out var c))
            {
                haComponenti = true;
                if (string.Equals(c.Ruolo, RuoliArch.Servizio, StringComparison.Ordinal))
                    serviziCandidati.Add(c.Id);
            }
        }

        if (!haComponenti)
        {
            var frecceScrittura = d.Elementi
                .Select(id => collegamentiPerId.TryGetValue(id, out var k) ? k : null)
                .Where(k => k != null &&
                            k.Operazione is OperazioniArch.Scrittura or OperazioniArch.Pubblicazione &&
                            componentiPerId.TryGetValue(k.Da, out var src) &&
                            string.Equals(src.Ruolo, RuoliArch.Servizio, StringComparison.Ordinal) &&
                            componentiPerId.TryGetValue(k.A, out var dst) &&
                            dst.Ruolo is RuoliArch.Archivio or RuoliArch.Coda)
                .ToList();

            foreach (var gruppo in frecceScrittura.GroupBy(k => k!.Da, StringComparer.Ordinal))
            {
                if (gruppo.Select(k => k!.A).Distinct(StringComparer.Ordinal).Count() >= 2)
                    serviziCandidati.Add(gruppo.Key);
            }
        }

        var collegamenti = v.Collegamenti ?? [];
        foreach (string srvId in serviziCandidati)
        {
            int destinazioni = collegamenti
                .Where(k => k != null &&
                            string.Equals(k.Da, srvId, StringComparison.Ordinal) &&
                            k.Operazione is OperazioniArch.Scrittura or OperazioniArch.Pubblicazione &&
                            componentiPerId.TryGetValue(k.A, out var dst) &&
                            dst.Ruolo is RuoliArch.Archivio or RuoliArch.Coda)
                .Select(k => k!.A)
                .Distinct(StringComparer.Ordinal)
                .Count();

            if (destinazioni >= 2)
                return null;
        }

        return $"{TipiDifettoArch.DoppiaScrittura} richiede un 'servizio' con almeno 2 collegamenti di scrittura/pubblicazione verso archivi o code distinti";
    }
}
