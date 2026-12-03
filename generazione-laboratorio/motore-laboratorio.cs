#:package Microsoft.CodeAnalysis.CSharp.Scripting@5.12.0
#:property PublishAot=false

// Motore delle schede del Laboratorio di codice (app file-based .NET 10, indipendente dal repo).
//
// A cosa serve:
//   Esegue il codice delle schede (C# via Roslyn Scripting, Python 3 via interprete di sistema,
//   C/C++ compilato con g++),
//   verifica tutti i vincoli strutturali e di esecuzione, ricalcola output / atteso / effettivo
//   e controlla correzioni e trappole del livello media.
//
// Modi d'uso:
//   1. Bozza (dry run o scrittura):
//        dotnet run motore-laboratorio.cs -- <bozza.json> <cs|py|cpp> [--write]
//      Con --write: dentro il repo scrive laboratorio/<ling>/<id>.json; fuori dal repo
//      scrive <id>.json accanto alla bozza (rifiuta di sovrascrivere la bozza stessa).
//   2. Verifica rigorosa (solo controllo, nessuna scrittura):
//        dotnet run motore-laboratorio.cs -- --verifica <file.json>...
//      Stampa `OK <nome file>` oppure `ERRORE <nome file>: <messaggio>` ed esce con 1 se c'è almeno un errore.
//
// Requisiti:
//   - SDK .NET 10 (per eseguire questo file e le schede C#)
//   - Python 3 (`python3` su Linux/macOS, `py -3` su Windows) per le schede `py`
//   - `g++` con supporto C++17 nel PATH, per le schede `cpp` (su Fedora `sudo dnf install gcc-c++`,
//     su macOS gli strumenti da riga di comando di Xcode)
//
// Nota di manutenzione:
//   Modello scheda, elenco dei linguaggi e vocabolario dei tipi di difetto qui sotto sono copie
//   di wsa.quiz.core da tenere allineate (protette dal test SchedeRotte_RifiutateDaValidatoreEMotore).

using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;

var opzioniLettura = new JsonSerializerOptions
{
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    MaxDepth = 64,
};

var opzioniScrittura = new JsonSerializerOptions
{
    WriteIndented = true,
    IndentSize = 2,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    // Niente "correzione": "" o "trappole": [] nelle schede base/alta.
    TypeInfoResolver = new DefaultJsonTypeInfoResolver
    {
        Modifiers =
        {
            ti =>
            {
                foreach (var p in ti.Properties)
                    p.ShouldSerialize = (_, v) => v is not (string { Length: 0 } or ICollection { Count: 0 });
            },
        },
    },
};

if (args.Length == 0)
{
    StampaUso();
    return 2;
}

if (args[0] == "--verifica")
{
    if (args.Length < 2)
    {
        StampaUso();
        return 2;
    }

    bool tuttiOk = true;
    foreach (string percorso in args[1..])
    {
        string nomeFile = Path.GetFileName(percorso);
        var (ok, errori) = VerificaFile(percorso, opzioniLettura);
        if (ok)
        {
            Console.WriteLine($"OK {nomeFile}");
        }
        else
        {
            tuttiOk = false;
            foreach (string err in errori)
                Console.WriteLine($"ERRORE {nomeFile}: {err}");
        }
    }

    return tuttiOk ? 0 : 1;
}

if (args.Length is < 2 or > 3 ||
    !MotoreConfig.LinguaggioSupportato(args[1]) ||
    (args.Length == 3 && args[2] != "--write"))
{
    StampaUso();
    return 2;
}

return EseguiBozza(args[0], args[1], args.Length == 3, opzioniLettura, opzioniScrittura);

static void StampaUso()
{
    string lingList = string.Join("|", MotoreConfig.Linguaggi);
    Console.Error.WriteLine($"Uso: motore-laboratorio.cs <bozza.json> <{lingList}> [--write]");
    Console.Error.WriteLine("     motore-laboratorio.cs --verifica <file.json>...");
}

static (bool Ok, List<string> Errori) VerificaFile(string percorso, JsonSerializerOptions opzioniLettura)
{
    var errori = new List<string>();
    if (!File.Exists(percorso))
    {
        errori.Add($"file non trovato '{percorso}'");
        return (false, errori);
    }

    SchedaMotore? scheda;
    try
    {
        string json = File.ReadAllText(percorso).TrimStart('\uFEFF');
        scheda = JsonSerializer.Deserialize<SchedaMotore>(json, opzioniLettura);
    }
    catch (JsonException ex)
    {
        errori.Add($"JSON non valido: {ex.Message}");
        return (false, errori);
    }

    if (scheda == null)
    {
        errori.Add("scheda vuota");
        return (false, errori);
    }

    string? lingRaw = !string.IsNullOrWhiteSpace(scheda.Linguaggio)
        ? scheda.Linguaggio
        : NomeCartellaLinguaggio(percorso);
    string ling = (lingRaw ?? string.Empty).Trim();

    ValidatoreMotore.ValidaPrimaDellEsecuzione(scheda, ling, richiestaOutput: true, errori);
    if (errori.Count > 0)
        return (false, errori);

    foreach (var v in scheda.Varianti)
    {
        var outReale = EseguiConErrore(v.Righe, scheda.Chiamata, ling, $"{v.Id} output", errori);
        if (outReale != null && !v.Output.SequenceEqual(outReale))
        {
            errori.Add($"{v.Id} output: il file dice `{string.Join("\\n", v.Output)}`, il codice stampa `{string.Join("\\n", outReale)}`");
        }

        var attesiReali = new List<string?>(v.Input.Count);
        var effettiviReali = new List<string?>(v.Input.Count);

        for (int i = 0; i < v.Input.Count; i++)
        {
            var inp = v.Input[i];
            var resSano = EseguiConErrore(scheda.CodiceSano, inp.Chiamata, ling, $"{v.Id} input {i + 1} (codiceSano)", errori);
            var resEff = EseguiConErrore(v.Righe, inp.Chiamata, ling, $"{v.Id} input {i + 1} (righe)", errori);

            string? attStr = resSano != null ? string.Join("\n", resSano) : null;
            string? effStr = resEff != null ? string.Join("\n", resEff) : null;
            attesiReali.Add(attStr);
            effettiviReali.Add(effStr);

            if (attStr != null && inp.Atteso != attStr)
                errori.Add($"{v.Id} input {i + 1} (atteso): il file dice `{inp.Atteso}`, il codice stampa `{attStr}`");
            if (effStr != null && inp.Effettivo != effStr)
                errori.Add($"{v.Id} input {i + 1} (effettivo): il file dice `{inp.Effettivo}`, il codice stampa `{effStr}`");
        }

        ValidatoreMotore.ValidaDopoEsecuzione(v, outReale ?? v.Output, attesiReali, effettiviReali, errori);

        if (scheda.Livello == MotoreConfig.LivelloMedia && v.Difetti.Count == 1)
            VerificaMedia(v, ling, attesiReali, errori);
    }

    return (errori.Count == 0, errori);
}

static int EseguiBozza(
    string percorsoBozza,
    string ling,
    bool scrivi,
    JsonSerializerOptions opzioniLettura,
    JsonSerializerOptions opzioniScrittura)
{
    if (!File.Exists(percorsoBozza))
    {
        Console.WriteLine($"ERRORE  file non trovato '{percorsoBozza}'");
        return 1;
    }

    SchedaMotore? scheda;
    try
    {
        string json = File.ReadAllText(percorsoBozza).TrimStart('\uFEFF');
        scheda = JsonSerializer.Deserialize<SchedaMotore>(json, opzioniLettura);
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"ERRORE  JSON non valido: {ex.Message}");
        return 1;
    }

    if (scheda == null)
    {
        Console.WriteLine("ERRORE  bozza vuota");
        return 1;
    }

    scheda.Linguaggio = ling;

    var errori = new List<string>();
    var avvisi = new List<string>();

    ValidatoreMotore.ValidaPrimaDellEsecuzione(scheda, ling, richiestaOutput: false, errori);
    if (errori.Count > 0)
    {
        foreach (var e in errori) Console.WriteLine($"ERRORE  {e}");
        return 1;
    }

    foreach (var v in scheda.Varianti)
    {
        var output = EseguiConErrore(v.Righe, scheda.Chiamata, ling, $"{v.Id} output", errori);
        if (output != null)
        {
            if (v.Output != null && v.Output.Count > 0 && !v.Output.SequenceEqual(output))
                avvisi.Add($"{v.Id} output: la bozza diceva `{string.Join("\\n", v.Output)}`, corretto in `{string.Join("\\n", output)}`");
            v.Output = output;
            if (output.Count == 0)
                errori.Add($"{v.Id} output: l'esecuzione non stampa nulla (la chiamata deve produrre output)");
        }
        v.Output ??= [];

        var attesiReali = new List<string?>(v.Input.Count);
        var effettiviReali = new List<string?>(v.Input.Count);

        for (int i = 0; i < v.Input.Count; i++)
        {
            var inp = v.Input[i];
            var atteso = EseguiConErrore(scheda.CodiceSano, inp.Chiamata, ling, $"{v.Id} input {i + 1} (codiceSano)", errori);
            var effettivo = EseguiConErrore(v.Righe, inp.Chiamata, ling, $"{v.Id} input {i + 1} (righe)", errori);
            if (atteso != null) inp.Atteso = string.Join("\n", atteso);
            if (effettivo != null) inp.Effettivo = string.Join("\n", effettivo);
            attesiReali.Add(atteso != null ? inp.Atteso : null);
            effettiviReali.Add(effettivo != null ? inp.Effettivo : null);
        }

        ValidatoreMotore.ValidaDopoEsecuzione(v, v.Output, attesiReali, effettiviReali, errori);

        // Ogni riga cambiata rispetto a codiceSano dev'essere un difetto dichiarato, o segnarla costa un falso allarme.
        var dichiarate = v.Difetti.Select(d => d.Riga).ToHashSet();
        if (v.Righe.Count == scheda.CodiceSano.Count)
        {
            var diverse = Enumerable.Range(1, v.Righe.Count)
                .Where(r => v.Righe[r - 1] != scheda.CodiceSano[r - 1]).ToHashSet();
            foreach (var r in diverse.Except(dichiarate))
                avvisi.Add($"{v.Id} riga {r}: diversa da codiceSano ma non dichiarata come difetto");
        }
        else
        {
            avvisi.Add($"{v.Id}: {v.Righe.Count} righe contro {scheda.CodiceSano.Count} di codiceSano, " +
                       "controlla a mano che ogni differenza faccia parte di un difetto dichiarato");
        }

        if (scheda.Livello == MotoreConfig.LivelloMedia && v.Difetti.Count == 1)
            VerificaMedia(v, ling, attesiReali, errori);

        Console.WriteLine($"== {v.Id}  output: {string.Join(" | ", v.Output)}");
        foreach (var inp in v.Input)
            Console.WriteLine($"   {(inp.Espone ? "ESPONE " : "innocuo")}  {inp.Chiamata.Replace("\n", " ; ")}  →  atteso `{inp.Atteso}`, effettivo `{inp.Effettivo}`");
    }

    foreach (var a in avvisi) Console.WriteLine($"AVVISO  {a}");
    foreach (var e in errori) Console.WriteLine($"ERRORE  {e}");
    if (errori.Count > 0) return 1;

    if (!scrivi)
    {
        Console.WriteLine("Dry run: nessun file scritto. Aggiungi --write per scrivere la scheda.");
        return 0;
    }

    var radice = TrovaRadiceRepo(Directory.GetCurrentDirectory());
    string destinazione;
    if (radice != null)
    {
        destinazione = Path.Combine(radice.FullName, "laboratorio", ling, scheda.Id + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(destinazione)!);
    }
    else
    {
        string bozzaAssoluto = Path.GetFullPath(percorsoBozza);
        string dirBozza = Path.GetDirectoryName(bozzaAssoluto)!;
        destinazione = Path.GetFullPath(Path.Combine(dirBozza, scheda.Id + ".json"));
        var confronto = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (string.Equals(destinazione, bozzaAssoluto, confronto))
        {
            Console.WriteLine($"ERRORE  la destinazione '{Path.GetFileName(destinazione)}' coincide con la bozza; rinomina la bozza prima di usare --write.");
            return 1;
        }
    }

    File.WriteAllText(destinazione, JsonSerializer.Serialize(scheda, opzioniScrittura) + "\n", new UTF8Encoding(false));
    if (radice != null)
    {
        Console.WriteLine($"Scritta {Path.GetRelativePath(radice.FullName, destinazione)}");
        Console.WriteLine($"Ora: traduzioni/en/laboratorio/{ling}/{scheda.Id}.json e `dotnet test wsa.quiz.core.tests --filter Laboratorio`.");
    }
    else
    {
        Console.WriteLine($"Scritta {destinazione}");
        Console.WriteLine("Ora importala in Quaestio: Gestione contenuti -> Laboratorio.");
    }
    return 0;
}

static List<string>? EseguiConErrore(IEnumerable<string> righe, string chiamata, string ling, string dove, List<string> errori)
{
    bool ok; List<string> righeOut; string? err;
    try { (ok, righeOut, err) = EsecutoreLab.Esegui(righe, chiamata, ling); }
    catch (InvalidOperationException ex)
    {
        // timeout, interprete/compilatore mancante, uscita inattesa: errore della scheda, non crash
        errori.Add($"{dove}: {ex.Message}");
        return null;
    }
    if (ok) return righeOut;
    errori.Add($"{dove}: non compila: {err}");
    return null;
}

static void VerificaMedia(VarianteMotore v, string ling, List<string?> attesiReali, List<string> errori)
{
    var d = v.Difetti[0];
    var corrette = v.Righe.ToList();
    corrette[d.Riga - 1] = d.Correzione;

    for (int i = 0; i < v.Input.Count; i++)
    {
        var reale = EseguiConErrore(corrette, v.Input[i].Chiamata, ling, $"{v.Id} correzione, input {i + 1}", errori);
        string? atteso = attesiReali[i];
        if (reale != null && atteso != null && string.Join("\n", reale) != atteso)
            errori.Add($"{v.Id} correzione, input {i + 1}: stampa `{string.Join("\\n", reale)}` invece di `{atteso}`");
    }

    if (attesiReali.Any(a => a == null))
        return;

    for (int t = 0; t < d.Trappole.Count; t++)
    {
        var conTrappola = v.Righe.ToList();
        conTrappola[d.Riga - 1] = d.Trappole[t];
        bool sbaglia = false;
        for (int i = 0; i < v.Input.Count; i++)
        {
            var (ok, r, _) = EsecutoreLab.Esegui(conTrappola, v.Input[i].Chiamata, ling);
            if (!ok || string.Join("\n", r) != attesiReali[i])
            {
                sbaglia = true;
                break;
            }
        }
        if (!sbaglia)
            errori.Add($"{v.Id} trappola {t + 1}: dà il risultato giusto su tutti gli input");
    }
}

static string? NomeCartellaLinguaggio(string percorso)
{
    string? dir = Path.GetDirectoryName(Path.GetFullPath(percorso));
    if (string.IsNullOrEmpty(dir)) return null;
    string nome = Path.GetFileName(dir);
    return MotoreConfig.LinguaggioSupportato(nome) ? nome : null;
}

static DirectoryInfo? TrovaRadiceRepo(string partenza)
{
    var dir = new DirectoryInfo(partenza);
    while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Wsa.Quiz.sln")))
        dir = dir.Parent;
    return dir;
}

// --- Classi di supporto e modello (allineate con wsa.quiz.core) ---

static class MotoreConfig
{
    public const string LivelloBase = "base";
    public const string LivelloMedia = "media";
    public const string LivelloAlta = "alta";

    public static readonly string[] Linguaggi = ["cs", "py", "cpp"];

    public static readonly string[] Livelli = [LivelloBase, LivelloMedia, LivelloAlta];

    public static readonly string[] TipiDifetto =
    [
        "Confine",
        "DivisioneIntera",
        "NullVuoto",
        "CondizioneInvertita",
        "Overflow",
        "OperandoSbagliato",
        "ConfrontoStringhe",
        "MutazioneIterazione",
        "EccezioneInghiottita",
        "RisorsaNonChiusa",
    ];

    public static bool LinguaggioSupportato(string? id) =>
        !string.IsNullOrEmpty(id) && Linguaggi.Contains(id, StringComparer.Ordinal);

    public static bool LivelloValido(string? livello) =>
        !string.IsNullOrEmpty(livello) && Livelli.Contains(livello, StringComparer.Ordinal);

    public static bool TipoDifettoValido(string? tipo) =>
        !string.IsNullOrEmpty(tipo) && TipiDifetto.Contains(tipo, StringComparer.Ordinal);
}

sealed class SchedaMotore
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("titolo")]
    public string Titolo { get; set; } = string.Empty;

    [JsonPropertyName("livello")]
    public string Livello { get; set; } = string.Empty;

    [JsonPropertyName("requisito")]
    public string Requisito { get; set; } = string.Empty;

    [JsonPropertyName("chiamata")]
    public string Chiamata { get; set; } = string.Empty;

    [JsonPropertyName("codiceSano")]
    public List<string> CodiceSano { get; set; } = new();

    [JsonPropertyName("varianti")]
    public List<VarianteMotore> Varianti { get; set; } = new();

    [JsonPropertyName("linguaggio")]
    public string Linguaggio { get; set; } = string.Empty;
}

sealed class VarianteMotore
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("righe")]
    public List<string> Righe { get; set; } = new();

    [JsonPropertyName("output")]
    public List<string> Output { get; set; } = new();

    [JsonPropertyName("esche")]
    public List<string> Esche { get; set; } = new();

    [JsonPropertyName("difetti")]
    public List<DifettoMotore> Difetti { get; set; } = new();

    [JsonPropertyName("input")]
    public List<InputMotore> Input { get; set; } = new();
}

sealed class DifettoMotore
{
    [JsonPropertyName("riga")]
    public int Riga { get; set; }

    [JsonPropertyName("tipo")]
    public string Tipo { get; set; } = string.Empty;

    [JsonPropertyName("indizio")]
    public string Indizio { get; set; } = string.Empty;

    [JsonPropertyName("spiegazione")]
    public string Spiegazione { get; set; } = string.Empty;

    [JsonPropertyName("correzione")]
    public string Correzione { get; set; } = string.Empty;

    [JsonPropertyName("trappole")]
    public List<string> Trappole { get; set; } = new();
}

sealed class InputMotore
{
    [JsonPropertyName("chiamata")]
    public string Chiamata { get; set; } = string.Empty;

    [JsonPropertyName("atteso")]
    public string Atteso { get; set; } = string.Empty;

    [JsonPropertyName("effettivo")]
    public string Effettivo { get; set; } = string.Empty;

    [JsonIgnore]
    public bool Espone => Atteso != Effettivo;
}

static class ValidatoreMotore
{
    private static readonly Regex RegexIdKebab = new(@"\A[a-z0-9]+(-[a-z0-9]+)*\z", RegexOptions.CultureInvariant);

    public static bool IdValido(string? id) =>
        !string.IsNullOrEmpty(id) && RegexIdKebab.IsMatch(id);

    public static void ValidaPrimaDellEsecuzione(
        SchedaMotore scheda,
        string ling,
        bool richiestaOutput,
        List<string> errori)
    {
        string idRaw = scheda.Id ?? string.Empty;
        string idLabel = string.IsNullOrWhiteSpace(idRaw) ? "<senza id>" : idRaw.Trim();

        if (string.IsNullOrWhiteSpace(idRaw))
            errori.Add($"{idLabel}: id mancante");
        else if (!IdValido(idRaw))
            errori.Add($"{idLabel}: id non valido (ammesso solo kebab-case ASCII [a-z0-9-])");

        if (string.IsNullOrEmpty(ling))
            errori.Add($"{idLabel}: linguaggio mancante");
        else if (!MotoreConfig.LinguaggioSupportato(ling))
            errori.Add($"{idLabel}: linguaggio '{ling}' non supportato (ammessi: {string.Join(", ", MotoreConfig.Linguaggi)})");

        if (string.IsNullOrWhiteSpace(scheda.Titolo))
            errori.Add($"{idLabel}: titolo mancante");
        if (string.IsNullOrWhiteSpace(scheda.Requisito))
            errori.Add($"{idLabel}: requisito mancante");
        if (string.IsNullOrWhiteSpace(scheda.Chiamata))
            errori.Add($"{idLabel}: chiamata mancante");
        if (scheda.CodiceSano == null || scheda.CodiceSano.Count == 0)
            errori.Add($"{idLabel}: codiceSano mancante o vuoto");

        string livello = scheda.Livello ?? string.Empty;
        bool livelloValido = MotoreConfig.LivelloValido(livello);
        if (!livelloValido)
            errori.Add($"{idLabel}: livello '{livello}' non valido (ammessi: {string.Join(", ", MotoreConfig.Livelli)})");

        if (scheda.Varianti == null || scheda.Varianti.Count is < 2 or > 4)
            errori.Add($"{idLabel}: servono da 2 a 4 varianti");

        if (scheda.Varianti == null)
            return;

        var righeSaneTrim = (scheda.CodiceSano ?? [])
            .Where(r => r != null)
            .Select(r => r.Trim())
            .ToHashSet(StringComparer.Ordinal);
        var idVarianti = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < scheda.Varianti.Count; i++)
            ValidaVariante(scheda.Varianti[i], i, idLabel, livello, livelloValido, richiestaOutput, righeSaneTrim, idVarianti, errori);
    }

    public static void ValidaDopoEsecuzione(
        VarianteMotore v,
        List<string> outputEffettivo,
        List<string?> attesiReali,
        List<string?> effettiviReali,
        List<string> errori)
    {
        if (v.Esche != null)
        {
            foreach (var esca in v.Esche.Where(e => !string.IsNullOrWhiteSpace(e) && outputEffettivo.Contains(e, StringComparer.Ordinal)))
                errori.Add($"{v.Id}: l'esca `{esca}` è una riga vera dell'output");
        }

        if (v.Input == null || v.Input.Count == 0)
            return;

        if (attesiReali.Any(a => a == null) || effettiviReali.Any(e => e == null))
            return;

        bool almenoUnoEspone = false;
        bool almenoUnoSano = false;
        for (int i = 0; i < v.Input.Count; i++)
        {
            if (attesiReali[i] != effettiviReali[i])
                almenoUnoEspone = true;
            else
                almenoUnoSano = true;
        }

        if (!almenoUnoEspone)
            errori.Add($"{v.Id}: nessun input espone il difetto");
        if (!almenoUnoSano)
            errori.Add($"{v.Id}: tutti gli input espongono il difetto, ne serve uno innocuo");
    }

    private static void ValidaVariante(
        VarianteMotore? v,
        int index,
        string idLabel,
        string livello,
        bool livelloValido,
        bool richiestaOutput,
        HashSet<string> righeSaneTrim,
        HashSet<string> idVarianti,
        List<string> errori)
    {
        if (v == null)
        {
            errori.Add($"{idLabel} #{index + 1}: variante nulla");
            return;
        }

        string vIdRaw = v.Id ?? string.Empty;
        string vLabel = string.IsNullOrWhiteSpace(vIdRaw) ? $"#{index + 1}" : vIdRaw.Trim();

        if (string.IsNullOrWhiteSpace(vIdRaw))
            errori.Add($"{idLabel} {vLabel}: id variante mancante");
        else if (!IdValido(vIdRaw))
            errori.Add($"{idLabel} {vLabel}: id variante non valido");
        else if (!idVarianti.Add(vIdRaw))
            errori.Add($"{idLabel} {vLabel}: id variante duplicato");

        if (v.Righe == null || v.Righe.Count == 0)
            errori.Add($"{idLabel} {vLabel}: righe mancanti");
        if (richiestaOutput && (v.Output == null || v.Output.Count == 0))
            errori.Add($"{idLabel} {vLabel}: output mancante o vuoto");

        if (v.Esche == null || v.Esche.Count < 2)
        {
            errori.Add($"{idLabel} {vLabel}: servono almeno 2 esche");
        }
        if (v.Esche != null)
        {
            var escheViste = new HashSet<string>(StringComparer.Ordinal);
            foreach (var esca in v.Esche)
            {
                if (string.IsNullOrWhiteSpace(esca))
                {
                    errori.Add($"{idLabel} {vLabel}: esca vuota");
                    continue;
                }
                if (!escheViste.Add(esca))
                    errori.Add($"{idLabel} {vLabel}: esca duplicata `{esca}`");
            }
        }

        ValidaDifetti(v, idLabel, vLabel, livello, livelloValido, righeSaneTrim, errori);
        ValidaInput(v, idLabel, vLabel, errori);
    }

    private static void ValidaDifetti(
        VarianteMotore v,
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
            if (livello is MotoreConfig.LivelloBase or MotoreConfig.LivelloMedia)
            {
                if (difetti == null || difetti.Count != 1)
                    errori.Add($"{idLabel} {vLabel}: il livello '{livello}' richiede esattamente 1 difetto");
            }
            else if (difetti == null || difetti.Count is < 2 or > 3)
            {
                errori.Add($"{idLabel} {vLabel}: il livello 'alta' richiede da 2 a 3 difetti");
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
                errori.Add($"{idLabel} {vLabel}: difetto nullo");
                continue;
            }

            string? rigaDifetto = null;
            if (numRighe > 0)
            {
                if (d.Riga < 1 || d.Riga > numRighe)
                {
                    errori.Add($"{idLabel} {vLabel}: riga difetto {d.Riga} fuori intervallo 1..{numRighe}");
                }
                else
                {
                    if (!righeDifetti.Add(d.Riga))
                        errori.Add($"{idLabel} {vLabel}: riga difetto {d.Riga} duplicata");

                    rigaDifetto = (v.Righe![d.Riga - 1] ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(rigaDifetto) || rigaDifetto is "{" or "}")
                        errori.Add($"{idLabel} {vLabel}: riga difetto {d.Riga} vuota o di sole parentesi");
                    else if (righeSaneTrim.Contains(rigaDifetto))
                        errori.Add($"{idLabel} {vLabel}: riga difetto {d.Riga} identica a codiceSano");
                }
            }

            if (!MotoreConfig.TipoDifettoValido(d.Tipo))
                errori.Add($"{idLabel} {vLabel}: tipo difetto '{d.Tipo}' non valido");
            if (string.IsNullOrWhiteSpace(d.Indizio))
                errori.Add($"{idLabel} {vLabel}: indizio mancante");
            if (string.IsNullOrWhiteSpace(d.Spiegazione))
                errori.Add($"{idLabel} {vLabel}: spiegazione mancante");

            if (livelloValido && livello == MotoreConfig.LivelloMedia)
                ValidaMedia(d, rigaDifetto, idLabel, vLabel, errori);
        }
    }

    private static void ValidaMedia(
        DifettoMotore d,
        string? rigaDifetto,
        string idLabel,
        string vLabel,
        List<string> errori)
    {
        string correzione = (d.Correzione ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(correzione))
            errori.Add($"{idLabel} {vLabel}: correzione mancante");
        else if (rigaDifetto != null && string.Equals(rigaDifetto, correzione, StringComparison.Ordinal))
            errori.Add($"{idLabel} {vLabel}: correzione identica alla riga difettosa");

        if (d.Trappole == null || d.Trappole.Count != 2)
        {
            errori.Add($"{idLabel} {vLabel}: servono esattamente 2 trappole");
            return;
        }

        string t1 = (d.Trappole[0] ?? string.Empty).Trim();
        string t2 = (d.Trappole[1] ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(t1))
            errori.Add($"{idLabel} {vLabel}: trappola 1 vuota");
        if (string.IsNullOrWhiteSpace(t2))
            errori.Add($"{idLabel} {vLabel}: trappola 2 vuota");

        if (!string.IsNullOrWhiteSpace(t1) && !string.IsNullOrWhiteSpace(t2) &&
            string.Equals(t1, t2, StringComparison.Ordinal))
        {
            errori.Add($"{idLabel} {vLabel}: le due trappole sono identiche");
        }

        if (!string.IsNullOrWhiteSpace(correzione) &&
            ((!string.IsNullOrWhiteSpace(t1) && string.Equals(correzione, t1, StringComparison.Ordinal)) ||
             (!string.IsNullOrWhiteSpace(t2) && string.Equals(correzione, t2, StringComparison.Ordinal))))
        {
            errori.Add($"{idLabel} {vLabel}: una trappola coincide con la correzione");
        }

        if (rigaDifetto != null &&
            ((!string.IsNullOrWhiteSpace(t1) && string.Equals(rigaDifetto, t1, StringComparison.Ordinal)) ||
             (!string.IsNullOrWhiteSpace(t2) && string.Equals(rigaDifetto, t2, StringComparison.Ordinal))))
        {
            errori.Add($"{idLabel} {vLabel}: una trappola coincide con la riga difettosa");
        }
    }

    private static void ValidaInput(VarianteMotore v, string idLabel, string vLabel, List<string> errori)
    {
        var inputs = v.Input;
        if (inputs == null || inputs.Count is < 3 or > 4)
            errori.Add($"{idLabel} {vLabel}: servono da 3 a 4 input");

        if (inputs == null || inputs.Count == 0)
            return;

        var chiamateViste = new HashSet<string>(StringComparer.Ordinal);
        foreach (var inp in inputs)
        {
            if (inp == null)
            {
                errori.Add($"{idLabel} {vLabel}: input nullo");
                continue;
            }

            if (string.IsNullOrWhiteSpace(inp.Chiamata))
            {
                errori.Add($"{idLabel} {vLabel}: chiamata input mancante");
            }
            else
            {
                string chiamataTrim = inp.Chiamata.Trim();
                if (!chiamateViste.Add(chiamataTrim))
                    errori.Add($"{idLabel} {vLabel}: chiamata input duplicata `{chiamataTrim}`");
            }
        }
    }
}

/// <summary>
/// Esegue il codice di una scheda del Laboratorio (C# con Roslyn, Python con l'interprete di sistema,
/// C/C++ compilato con g++ -std=c++17).
/// </summary>
static class EsecutoreLab
{
    private static readonly ScriptOptions OpzioniScript = ScriptOptions.Default
        .AddReferences(
            typeof(object).Assembly,
            typeof(Console).Assembly,
            typeof(Enumerable).Assembly,
            typeof(StringBuilder).Assembly)
        .AddImports("System", "System.Linq", "System.Collections.Generic", "System.Text");

    // Esegue il sorgente letto da stdin: SyntaxError (anche di indentazione) = "non compila" (exit 3),
    // un'eccezione a runtime = riga "!NomeEccezione" dopo l'output già stampato, come per C#.
    private const string HarnessPython = """
        import sys
        src = sys.stdin.read()
        try:
            c = compile(src, '<scheda>', 'exec')
        except SyntaxError as e:
            sys.stderr.write('SyntaxError: ' + str(e))
            sys.exit(3)
        try:
            exec(c, {'__name__': '__main__'})
        except Exception as e:
            sys.stdout.flush()
            print('!' + type(e).__name__)
        """;

    private static (bool Compilato, List<string> Righe, string? ErroreCompilazione) EseguiPython(
        IEnumerable<string> righe,
        string chiamata)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(OperatingSystem.IsWindows() ? "py" : "python3")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
        };
        if (OperatingSystem.IsWindows()) psi.ArgumentList.Add("-3");
        foreach (var a in new[] { "-X", "utf8", "-c", HarnessPython }) psi.ArgumentList.Add(a);

        using var p = System.Diagnostics.Process.Start(psi)
            ?? throw new InvalidOperationException("Python non trovato (serve per le schede laboratorio/py)");
        p.StandardInput.Write(string.Join("\n", righe) + "\n" + chiamata + "\n");
        p.StandardInput.Close();
        var stderr = p.StandardError.ReadToEndAsync();
        string stdout = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode == 3) return (false, new List<string>(), stderr.Result);
        if (p.ExitCode != 0) throw new InvalidOperationException($"Python exit {p.ExitCode}: {stderr.Result}");
        return (true, EstraiRighe(stdout), null);
    }

    // Preambolo fisso delle schede C++: equivale agli using impliciti di C#.
    // __lab_nome restituisce il nome del tipo di un'eccezione senza il prefisso `std::`
    // (anche `std::__1::` di libc++ su macOS). __lab_segnale trasforma un segnale fatale
    // in `!LAB!SIGxxx` su stderr: così l'esito è lo stesso su Linux, macOS e Windows (MinGW),
    // dove i codici di uscita dei crash sono diversi.
    private const string PreamboloCpp = """
        #include <iostream>
        #include <iomanip>
        #include <sstream>
        #include <string>
        #include <vector>
        #include <map>
        #include <unordered_map>
        #include <set>
        #include <algorithm>
        #include <numeric>
        #include <stdexcept>
        #include <optional>
        #include <utility>
        #include <cstdio>
        #include <cstring>
        #include <cmath>
        #include <cstdint>
        #include <climits>
        #include <cstdlib>
        #include <csignal>
        #include <cxxabi.h>
        #include <typeinfo>
        using namespace std;
        static string __lab_nome(const type_info& t) {
            int status = 0;
            char* p = abi::__cxa_demangle(t.name(), nullptr, nullptr, &status);
            string nome = (status == 0 && p) ? string(p) : string(t.name());
            free(p);
            if (nome.rfind("std::__1::", 0) == 0) nome = nome.substr(10);
            else if (nome.rfind("std::", 0) == 0) nome = nome.substr(5);
            return nome;
        }
        extern "C" void __lab_segnale(int s) {
            const char* m = s == SIGSEGV ? "!LAB!SIGSEGV\n"
                : s == SIGFPE ? "!LAB!SIGFPE\n" : "!LAB!SIGABRT\n";
            fputs(m, stderr);
            _Exit(0);
        }
        """;

    // Compila la scheda con g++ in una cartella temporanea ed esegue il binario.
    // Errore di g++ = "non compila"; l'eccezione non gestita arriva su stderr come `!LAB!Nome`
    // (lo stdout può finire senza a-capo), un segnale fatale diventa `!SIGxxx`.
    private static (bool Compilato, List<string> Righe, string? ErroreCompilazione) EseguiCpp(
        IEnumerable<string> righe,
        string chiamata)
    {
        string dir = Path.Combine(Path.GetTempPath(), "quaestio-lab-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string sorgente = Path.Combine(dir, "scheda.cpp");
            string binario = Path.Combine(dir, OperatingSystem.IsWindows() ? "scheda.exe" : "scheda");
            string main = """

                int main() {
                    setvbuf(stdout, nullptr, _IONBF, 0);
                    cout << unitbuf;
                    signal(SIGSEGV, __lab_segnale);
                    signal(SIGFPE, __lab_segnale);
                    signal(SIGABRT, __lab_segnale);
                    try {
                        __CHIAMATA__
                    } catch (const exception& e) {
                        cerr << "!LAB!" << __lab_nome(typeid(e)) << endl;
                    } catch (...) {
                        cerr << "!LAB!eccezione" << endl;
                    }
                    return 0;
                }
                """.Replace("__CHIAMATA__", chiamata);
            File.WriteAllText(
                sorgente,
                PreamboloCpp + "\n" + string.Join("\n", righe) + "\n" + main,
                new UTF8Encoding(false));

            // Compilazione
            var psiCompila = new System.Diagnostics.ProcessStartInfo("g++")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var a in new[] { "-std=c++17", "-O0", "-w", "-o", binario, sorgente })
                psiCompila.ArgumentList.Add(a);

            System.Diagnostics.Process pc;
            try
            {
                pc = System.Diagnostics.Process.Start(psiCompila)
                    ?? throw new InvalidOperationException("g++ non trovato (serve per le schede laboratorio/cpp)");
            }
            catch (System.ComponentModel.Win32Exception)
            {
                throw new InvalidOperationException("g++ non trovato (serve per le schede laboratorio/cpp)");
            }
            using (pc)
            {
                var outCompila = pc.StandardOutput.ReadToEndAsync();
                var errCompila = pc.StandardError.ReadToEndAsync();
                if (!pc.WaitForExit(60_000))
                {
                    try { pc.Kill(entireProcessTree: true); pc.WaitForExit(2000); } catch { }
                    throw new InvalidOperationException("la compilazione C++ non termina entro 60 s");
                }
                pc.WaitForExit();
                if (pc.ExitCode != 0) return (false, new List<string>(), errCompila.Result);
            }

            // Esecuzione (stdin chiuso, timeout 10 s)
            var psiEsegui = new System.Diagnostics.ProcessStartInfo(binario)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            using var p = System.Diagnostics.Process.Start(psiEsegui)
                ?? throw new InvalidOperationException("impossibile avviare la scheda C++ compilata");
            p.StandardInput.Close();
            var stderrTask = p.StandardError.ReadToEndAsync();
            var stdoutTask = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(10_000))
            {
                try { p.Kill(entireProcessTree: true); p.WaitForExit(2000); } catch { }
                throw new InvalidOperationException("la scheda C++ non termina entro 10 s");
            }
            p.WaitForExit();
            string stdout = stdoutTask.Result;
            string stderr = stderrTask.Result;

            var risultato = EstraiRighe(stdout);
            string? rigaLab = stderr.Replace("\r\n", "\n").Split('\n')
                .FirstOrDefault(r => r.StartsWith("!LAB!", StringComparison.Ordinal));
            if (rigaLab != null)
                risultato.Add("!" + rigaLab["!LAB!".Length..].Trim());
            // ripiego se il gestore non è intervenuto: codici POSIX 128 + segnale
            else if (p.ExitCode == 136) risultato.Add("!SIGFPE");
            else if (p.ExitCode == 139) risultato.Add("!SIGSEGV");
            else if (p.ExitCode == 134) risultato.Add("!SIGABRT");
            else if (p.ExitCode != 0)
                throw new InvalidOperationException($"C++ exit {p.ExitCode}: {stderr}");
            return (true, risultato, null);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    public static (bool Compilato, List<string> Righe, string? ErroreCompilazione) Esegui(
        IEnumerable<string> righe,
        string chiamata,
        string linguaggio) => linguaggio switch
    {
        "cs" => EseguiCSharp(righe, chiamata),
        "py" => EseguiPython(righe, chiamata),
        "cpp" => EseguiCpp(righe, chiamata),
        _ => throw new NotSupportedException($"Nessun esecutore per il linguaggio '{linguaggio}' (vedi EsecutoreLab.Esegui)"),
    };

    private static (bool Compilato, List<string> Righe, string? ErroreCompilazione) EseguiCSharp(
        IEnumerable<string> righe,
        string chiamata)
    {
        string codice = string.Join("\n", righe) + "\n" + chiamata;
        var script = CSharpScript.Create(codice, OpzioniScript);
        var errori = script.Compile()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        if (errori.Count > 0)
            return (false, new List<string>(), string.Join("; ", errori.Select(e => e.GetMessage())));

        var vecchioOut = Console.Out;
        var vecchiaCultura = CultureInfo.CurrentCulture;
        // Il FormatProvider di Console.WriteLine è quello del writer, fissato alla creazione:
        // senza InvariantCulture qui, su un PC italiano 7.5 diventa "7,5".
        using var sw = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        try
        {
            Console.SetOut(sw);
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            script.RunAsync().GetAwaiter().GetResult();
            return (true, EstraiRighe(sw.ToString()), null);
        }
        catch (Exception ex)
        {
            var righeStampate = EstraiRighe(sw.ToString());
            righeStampate.Add($"!{ex.GetType().Name}");
            return (true, righeStampate, null);
        }
        finally
        {
            Console.SetOut(vecchioOut);
            CultureInfo.CurrentCulture = vecchiaCultura;
        }
    }

    private static List<string> EstraiRighe(string testo)
    {
        if (string.IsNullOrEmpty(testo)) return new List<string>();
        string normalizzato = testo.Replace("\r\n", "\n");
        if (normalizzato.EndsWith('\n'))
            normalizzato = normalizzato[..^1];
        return normalizzato.Split('\n').ToList();
    }
}
