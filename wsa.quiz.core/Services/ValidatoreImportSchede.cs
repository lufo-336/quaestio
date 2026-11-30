using System.Text.Json;
using System.Text.RegularExpressions;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.Core.Services;

/// <summary>
/// Risultato della validazione di un singolo file di scheda nel lotto di import.
/// </summary>
/// <param name="NomeFile">Nome del file selezionato.</param>
/// <param name="Json">Contenuto letto (senza BOM), pronto per la scrittura su disco.</param>
/// <param name="Scheda">Scheda deserializzata e validata, oppure <c>null</c> se ci sono errori.</param>
/// <param name="Errori">Elenco dei messaggi di errore rilevati.</param>
/// <param name="Sostituisce"><c>true</c> se la scheda sostituisce una scheda propria già presente.</param>
public sealed record EsitoFileScheda(
    string NomeFile,
    string Json,
    SchedaLab? Scheda,
    List<string> Errori,
    bool Sostituisce);

/// <summary>
/// Validazione strutturale delle schede JSON del Laboratorio di codice,
/// usata sia all'import dell'utente sia dai test di coerenza sulle schede incluse.
/// </summary>
public static partial class ValidatoreImportSchede
{
    [GeneratedRegex(@"\A[a-z0-9]+(-[a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex RegexIdKebab();

    /// <summary>True se <paramref name="id"/> rispetta il formato kebab-case ASCII ammesso per schede e varianti.</summary>
    public static bool IdValido(string? id) =>
        !string.IsNullOrEmpty(id) && RegexIdKebab().IsMatch(id);

    /// <summary>
    /// Valida il JSON di una singola scheda. Restituisce <c>Scheda = null</c> se <c>Errori.Count &gt; 0</c>.
    /// Con <paramref name="linguaggioCartella"/> valorizzato il campo <c>linguaggio</c> nel JSON può mancare.
    /// </summary>
    public static (SchedaLab? Scheda, List<string> Errori) Valida(
        string json,
        IEnumerable<(string Linguaggio, string Id)> idInclusi,
        string? linguaggioCartella = null)
    {
        var errori = new List<string>();
        string pulito = (json ?? string.Empty).TrimStart('\uFEFF');

        SchedaLab? scheda;
        try
        {
            scheda = JsonSerializer.Deserialize<SchedaLab>(pulito, StorageService.OpzioniLettura);
        }
        catch (JsonException ex)
        {
            errori.Add(string.Format(Strings.ImportLab_JsonNonValido, ex.Message));
            return (null, errori);
        }

        if (scheda == null)
        {
            errori.Add(Strings.ImportLab_SchedaVuota);
            return (null, errori);
        }

        string idRaw = scheda.Id ?? string.Empty;
        string idLabel = string.IsNullOrWhiteSpace(idRaw) ? Strings.ImportLab_SenzaId : idRaw.Trim();

        if (string.IsNullOrWhiteSpace(idRaw))
            errori.Add(string.Format(Strings.ImportLab_IdMancante, idLabel));
        else if (!IdValido(idRaw))
            errori.Add(string.Format(Strings.ImportLab_IdNonValido, idLabel));

        string? lingRaw = string.IsNullOrWhiteSpace(scheda.Linguaggio) ? linguaggioCartella : scheda.Linguaggio;
        string ling = (lingRaw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(ling))
        {
            errori.Add(string.Format(Strings.ImportLab_LinguaggioMancante, idLabel));
        }
        else if (!LinguaggioSupportato(ling))
        {
            string ammessi = string.Join(", ", LaboratorioService.Linguaggi.Select(l => l.Id));
            errori.Add(string.Format(Strings.ImportLab_LinguaggioNonValido, idLabel, ling, ammessi));
        }
        else if (!string.IsNullOrWhiteSpace(linguaggioCartella) &&
                 !string.Equals(ling, linguaggioCartella.Trim(), StringComparison.Ordinal))
        {
            // Un file in laboratorio/cs/ che dichiara "py" finirebbe sotto Python e non si potrebbe più eliminare.
            errori.Add(string.Format(Strings.ImportLab_LinguaggioDiversoDaCartella, idLabel, ling, linguaggioCartella.Trim()));
        }
        else
        {
            scheda.Linguaggio = ling;
        }

        if (idInclusi != null && !string.IsNullOrEmpty(ling) && !string.IsNullOrWhiteSpace(idRaw))
        {
            foreach (var (lingInc, idInc) in idInclusi)
            {
                if (string.Equals(lingInc, ling, StringComparison.Ordinal) &&
                    string.Equals(idInc, idRaw, StringComparison.Ordinal))
                {
                    errori.Add(string.Format(Strings.ImportLab_IdGiaInclusa, idLabel, ling));
                    break;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(scheda.Titolo))
            errori.Add(string.Format(Strings.ImportLab_TitoloMancante, idLabel));
        if (string.IsNullOrWhiteSpace(scheda.Requisito))
            errori.Add(string.Format(Strings.ImportLab_RequisitoMancante, idLabel));
        if (string.IsNullOrWhiteSpace(scheda.Chiamata))
            errori.Add(string.Format(Strings.ImportLab_ChiamataMancante, idLabel));
        if (scheda.CodiceSano == null || scheda.CodiceSano.Count == 0)
            errori.Add(string.Format(Strings.ImportLab_CodiceSanoMancante, idLabel));

        string livello = scheda.Livello ?? string.Empty;
        bool livelloValido = !string.IsNullOrEmpty(livello)
            && LivelliLab.Tutti.Contains(livello, StringComparer.Ordinal);
        if (!livelloValido)
        {
            errori.Add(string.Format(
                Strings.ImportLab_LivelloNonValido,
                idLabel,
                livello,
                string.Join(", ", LivelliLab.Tutti)));
        }

        if (scheda.Varianti == null || scheda.Varianti.Count is < 2 or > 4)
            errori.Add(string.Format(Strings.ImportLab_VariantiConteggio, idLabel));

        if (scheda.Varianti != null)
        {
            var righeSaneTrim = (scheda.CodiceSano ?? [])
                .Where(r => r != null)
                .Select(r => r.Trim())
                .ToHashSet(StringComparer.Ordinal);
            var idVarianti = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < scheda.Varianti.Count; i++)
                ValidaVariante(scheda.Varianti[i], i, idLabel, livello, livelloValido, righeSaneTrim, idVarianti, errori);
        }

        return errori.Count > 0 ? (null, errori) : (scheda, errori);
    }

    /// <summary>
    /// Valida un lotto di file selezionati insieme: il campo <c>linguaggio</c> è obbligatorio,
    /// rileva le sostituzioni di schede proprie esistenti e rifiuta eventuali duplicati nello stesso lotto.
    /// </summary>
    public static List<EsitoFileScheda> ValidaLotto(
        IReadOnlyList<(string NomeFile, string Json)> file,
        IEnumerable<(string Linguaggio, string Id)> idInclusi,
        IEnumerable<(string Linguaggio, string Id)> idPropri)
    {
        var inclusi = idInclusi as IReadOnlyCollection<(string Linguaggio, string Id)> ?? idInclusi.ToList();
        var propri = idPropri.ToHashSet();
        var vistiNelLotto = new HashSet<(string Linguaggio, string Id)>();
        var esiti = new List<EsitoFileScheda>(file.Count);

        foreach (var (nomeFile, json) in file)
        {
            string jsonPulito = (json ?? string.Empty).TrimStart('\uFEFF');
            var (scheda, errori) = Valida(jsonPulito, inclusi);
            bool sostituisce = false;

            if (scheda != null)
            {
                var chiave = (scheda.Linguaggio, scheda.Id);
                if (!vistiNelLotto.Add(chiave))
                {
                    errori.Add(string.Format(Strings.ImportLab_DuplicatoNelLotto, scheda.Id, scheda.Linguaggio));
                    scheda = null;
                }
                else
                {
                    sostituisce = propri.Contains(chiave);
                }
            }

            esiti.Add(new EsitoFileScheda(nomeFile, jsonPulito, scheda, errori, sostituisce));
        }

        return esiti;
    }

    private static bool LinguaggioSupportato(string linguaggio) =>
        LaboratorioService.Linguaggi.Any(l => string.Equals(l.Id, linguaggio, StringComparison.Ordinal));

    private static void ValidaVariante(
        VarianteLab? v,
        int index,
        string idLabel,
        string livello,
        bool livelloValido,
        HashSet<string> righeSaneTrim,
        HashSet<string> idVarianti,
        List<string> errori)
    {
        if (v == null)
        {
            errori.Add(string.Format(Strings.ImportLab_VarianteNulla, idLabel, index + 1));
            return;
        }

        string vIdRaw = v.Id ?? string.Empty;
        string vLabel = string.IsNullOrWhiteSpace(vIdRaw) ? $"#{index + 1}" : vIdRaw.Trim();

        if (string.IsNullOrWhiteSpace(vIdRaw))
            errori.Add(string.Format(Strings.ImportLab_VarianteIdMancante, idLabel, vLabel));
        else if (!IdValido(vIdRaw))
            errori.Add(string.Format(Strings.ImportLab_VarianteIdNonValido, idLabel, vLabel));
        else if (!idVarianti.Add(vIdRaw))
            errori.Add(string.Format(Strings.ImportLab_VarianteDuplicata, idLabel, vLabel));

        if (v.Righe == null || v.Righe.Count == 0)
            errori.Add(string.Format(Strings.ImportLab_RigheMancanti, idLabel, vLabel));
        if (v.Output == null || v.Output.Count == 0)
            errori.Add(string.Format(Strings.ImportLab_OutputMancante, idLabel, vLabel));

        ValidaEsche(v, idLabel, vLabel, errori);
        ValidaDifetti(v, idLabel, vLabel, livello, livelloValido, righeSaneTrim, errori);
        ValidaInput(v, idLabel, vLabel, errori);
    }

    private static void ValidaEsche(VarianteLab v, string idLabel, string vLabel, List<string> errori)
    {
        if (v.Esche == null || v.Esche.Count < 2)
            errori.Add(string.Format(Strings.ImportLab_EschePoche, idLabel, vLabel));

        if (v.Esche == null)
            return;

        var escheViste = new HashSet<string>(StringComparer.Ordinal);
        foreach (var esca in v.Esche)
        {
            if (string.IsNullOrWhiteSpace(esca))
            {
                errori.Add(string.Format(Strings.ImportLab_EscaVuota, idLabel, vLabel));
                continue;
            }
            if (v.Output != null && v.Output.Contains(esca, StringComparer.Ordinal))
                errori.Add(string.Format(Strings.ImportLab_EscaNellOutput, idLabel, vLabel, esca));
            if (!escheViste.Add(esca))
                errori.Add(string.Format(Strings.ImportLab_EscaDuplicata, idLabel, vLabel, esca));
        }
    }

    private static void ValidaDifetti(
        VarianteLab v,
        string idLabel,
        string vLabel,
        string livello,
        bool livelloValido,
        HashSet<string> righeSaneTrim,
        List<string> errori)
    {
        var difetti = v.Difetti;
        if (livelloValido)
        {
            if (livello is LivelliLab.Base or LivelliLab.Media)
            {
                if (difetti == null || difetti.Count != 1)
                    errori.Add(string.Format(Strings.ImportLab_DifettiUno, idLabel, vLabel, livello));
            }
            else if (difetti == null || difetti.Count is < 2 or > 3)
            {
                errori.Add(string.Format(Strings.ImportLab_DifettiAlta, idLabel, vLabel));
            }
        }

        if (difetti == null)
            return;

        var righeDifetti = new HashSet<int>();
        int numRighe = v.Righe?.Count ?? 0;

        foreach (var d in difetti)
        {
            if (d == null)
            {
                errori.Add(string.Format(Strings.ImportLab_DifettoNullo, idLabel, vLabel));
                continue;
            }

            string? rigaDifetto = null;
            if (numRighe > 0)
            {
                if (d.Riga < 1 || d.Riga > numRighe)
                {
                    errori.Add(string.Format(Strings.ImportLab_RigaFuoriRange, idLabel, vLabel, d.Riga, numRighe));
                }
                else
                {
                    if (!righeDifetti.Add(d.Riga))
                        errori.Add(string.Format(Strings.ImportLab_RigaDifettoDuplicata, idLabel, vLabel, d.Riga));

                    rigaDifetto = (v.Righe![d.Riga - 1] ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(rigaDifetto) || rigaDifetto is "{" or "}")
                        errori.Add(string.Format(Strings.ImportLab_RigaDifettoVuotaOParentesi, idLabel, vLabel, d.Riga));
                    else if (righeSaneTrim.Contains(rigaDifetto))
                        errori.Add(string.Format(Strings.ImportLab_RigaDifettoInCodiceSano, idLabel, vLabel, d.Riga));
                }
            }

            if (!TipiDifetto.Valido(d.Tipo ?? string.Empty))
                errori.Add(string.Format(Strings.ImportLab_TipoDifettoNonValido, idLabel, vLabel, d.Tipo ?? string.Empty));
            if (string.IsNullOrWhiteSpace(d.Indizio))
                errori.Add(string.Format(Strings.ImportLab_IndizioMancante, idLabel, vLabel));
            if (string.IsNullOrWhiteSpace(d.Spiegazione))
                errori.Add(string.Format(Strings.ImportLab_SpiegazioneMancante, idLabel, vLabel));

            if (livelloValido && livello == LivelliLab.Media)
                ValidaMedia(d, rigaDifetto, idLabel, vLabel, errori);
        }
    }

    private static void ValidaMedia(
        DifettoLab d,
        string? rigaDifetto,
        string idLabel,
        string vLabel,
        List<string> errori)
    {
        string correzione = (d.Correzione ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(correzione))
            errori.Add(string.Format(Strings.ImportLab_CorrezioneMancante, idLabel, vLabel));
        else if (rigaDifetto != null && string.Equals(rigaDifetto, correzione, StringComparison.Ordinal))
            errori.Add(string.Format(Strings.ImportLab_CorrezioneUgualeRiga, idLabel, vLabel));

        if (d.Trappole == null || d.Trappole.Count != 2)
        {
            errori.Add(string.Format(Strings.ImportLab_TrappoleConteggio, idLabel, vLabel));
            return;
        }

        string t1 = (d.Trappole[0] ?? string.Empty).Trim();
        string t2 = (d.Trappole[1] ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(t1))
            errori.Add(string.Format(Strings.ImportLab_TrappolaVuota, idLabel, vLabel, 1));
        if (string.IsNullOrWhiteSpace(t2))
            errori.Add(string.Format(Strings.ImportLab_TrappolaVuota, idLabel, vLabel, 2));

        if (!string.IsNullOrWhiteSpace(t1) && !string.IsNullOrWhiteSpace(t2) &&
            string.Equals(t1, t2, StringComparison.Ordinal))
        {
            errori.Add(string.Format(Strings.ImportLab_TrappoleDuplicate, idLabel, vLabel));
        }

        if (!string.IsNullOrWhiteSpace(correzione) &&
            ((!string.IsNullOrWhiteSpace(t1) && string.Equals(correzione, t1, StringComparison.Ordinal)) ||
             (!string.IsNullOrWhiteSpace(t2) && string.Equals(correzione, t2, StringComparison.Ordinal))))
        {
            errori.Add(string.Format(Strings.ImportLab_TrappolaUgualeCorrezione, idLabel, vLabel));
        }

        if (rigaDifetto != null &&
            ((!string.IsNullOrWhiteSpace(t1) && string.Equals(rigaDifetto, t1, StringComparison.Ordinal)) ||
             (!string.IsNullOrWhiteSpace(t2) && string.Equals(rigaDifetto, t2, StringComparison.Ordinal))))
        {
            errori.Add(string.Format(Strings.ImportLab_TrappolaUgualeRiga, idLabel, vLabel));
        }
    }

    private static void ValidaInput(VarianteLab v, string idLabel, string vLabel, List<string> errori)
    {
        var inputs = v.Input;
        if (inputs == null || inputs.Count is < 3 or > 4)
            errori.Add(string.Format(Strings.ImportLab_InputConteggio, idLabel, vLabel));

        if (inputs == null || inputs.Count == 0)
            return;

        var chiamateViste = new HashSet<string>(StringComparer.Ordinal);
        bool almenoUnoEspone = false;
        bool almenoUnoSano = false;

        foreach (var inp in inputs)
        {
            if (inp == null)
            {
                errori.Add(string.Format(Strings.ImportLab_InputNullo, idLabel, vLabel));
                continue;
            }

            if (string.IsNullOrWhiteSpace(inp.Chiamata))
            {
                errori.Add(string.Format(Strings.ImportLab_InputChiamataMancante, idLabel, vLabel));
            }
            else
            {
                string chiamataTrim = inp.Chiamata.Trim();
                if (!chiamateViste.Add(chiamataTrim))
                    errori.Add(string.Format(Strings.ImportLab_InputDuplicato, idLabel, vLabel, chiamataTrim));
            }

            if (inp.Espone)
                almenoUnoEspone = true;
            else
                almenoUnoSano = true;
        }

        if (!almenoUnoEspone)
            errori.Add(string.Format(Strings.ImportLab_NessunInputEspone, idLabel, vLabel));
        if (!almenoUnoSano)
            errori.Add(string.Format(Strings.ImportLab_NessunInputSano, idLabel, vLabel));
    }
}
