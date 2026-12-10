using System.Text.Json.Serialization;

namespace Wsa.Quiz.Core.Models.Laboratorio.Git;

/// <summary>
/// Singolo livello giocabile del Laboratorio di git, caricato da <c>laboratorio/git/&lt;stage&gt;-&lt;nn&gt;-&lt;id&gt;.json</c>.
/// </summary>
public class LivelloGit
{
    /// <summary>Identificativo kebab-case univoco del livello.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Identificativo dello stage di appartenenza (<see cref="StageGit.Id"/>).</summary>
    [JsonPropertyName("stage")]
    public string Stage { get; set; } = string.Empty;

    /// <summary>Posizione ordinale del livello all'interno dello stage (1-based).</summary>
    [JsonPropertyName("ordine")]
    public int Ordine { get; set; }

    /// <summary>Titolo breve mostrato nel percorso e in testa al livello.</summary>
    [JsonPropertyName("titolo")]
    public string Titolo { get; set; } = string.Empty;

    /// <summary>Spiegazione introduttiva richiudibile (2–4 righe).</summary>
    [JsonPropertyName("spiegazione")]
    public string Spiegazione { get; set; } = string.Empty;

    /// <summary>Sequenza di comandi eseguiti sul repository vuoto per costruire lo stato iniziale.</summary>
    [JsonPropertyName("preparazione")]
    public List<string> Preparazione { get; set; } = new();

    /// <summary>Forme di comando ammesse nel livello (es. "commit -m", "switch -c", "crea").</summary>
    [JsonPropertyName("comandiAmmessi")]
    public List<string> ComandiAmmessi { get; set; } = new();

    /// <summary>Condizioni sullo stato del repository che devono risultare tutte vere per superare il livello.</summary>
    [JsonPropertyName("condizioni")]
    public List<CondizioneGit> Condizioni { get; set; } = new();

    /// <summary>Soluzione di riferimento (lista di comandi tutti compresi in <see cref="ComandiAmmessi"/>).</summary>
    [JsonPropertyName("soluzione")]
    public List<string> Soluzione { get; set; } = new();

    /// <summary>Indica se mostrare in modo permanente la barra delle zone (working directory / staging / HEAD).</summary>
    [JsonPropertyName("mostraZone")]
    public bool MostraZone { get; set; }
}

/// <summary>
/// Stage del percorso Git, caricato da <c>laboratorio/git/stage.json</c>.
/// </summary>
public class StageGit
{
    /// <summary>Identificativo dello stage (es. "1", "zone-commit").</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Ordine progressivo dello stage nel percorso (1..4).</summary>
    [JsonPropertyName("ordine")]
    public int Ordine { get; set; }

    /// <summary>Nome leggibile dello stage.</summary>
    [JsonPropertyName("nome")]
    public string Nome { get; set; } = string.Empty;

    /// <summary>Categorie di Version Control collegate alle "Domande dello stage".</summary>
    [JsonPropertyName("categorie")]
    public List<string> Categorie { get; set; } = new();

    /// <summary>Identificativi espliciti di domande collegate alle "Domande dello stage".</summary>
    [JsonPropertyName("idDomande")]
    public List<string> IdDomande { get; set; } = new();
}

/// <summary>
/// Singola condizione sullo stato di <see cref="RepoSimulato"/> da soddisfare in un <see cref="LivelloGit"/>.
/// </summary>
public class CondizioneGit
{
    /// <summary>Nome esatto del tipo di condizione (es. "SuBranch", "BranchContieneModifiche").</summary>
    [JsonPropertyName("tipo")]
    public string Tipo { get; set; } = string.Empty;

    /// <summary>Argomenti posizionali della condizione.</summary>
    [JsonPropertyName("argomenti")]
    public List<string> Argomenti { get; set; } = new();

    /// <summary>Eventuale testo personalizzato sovrapposto (es. da traduzione).</summary>
    [JsonPropertyName("testo")]
    public string? Testo { get; set; }
}

/// <summary>
/// File <c>traduzioni/&lt;lingua&gt;/laboratorio/git/&lt;livelloId&gt;.json</c>.
/// Ogni campo è opzionale: ciò che manca resta in italiano.
/// </summary>
public class TraduzioneLivelloGit
{
    [JsonPropertyName("titolo")]
    public string? Titolo { get; set; }

    [JsonPropertyName("spiegazione")]
    public string? Spiegazione { get; set; }

    /// <summary>Testi tradotti opzionali per <see cref="LivelloGit.Condizioni"/>, nello stesso ordine.</summary>
    [JsonPropertyName("condizioni")]
    public List<string>? Condizioni { get; set; }
}

/// <summary>
/// Voce opzionale di traduzione per uno <see cref="StageGit"/> in <c>traduzioni/&lt;lingua&gt;/laboratorio/git/stage.json</c>.
/// </summary>
public class TraduzioneStageGit
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("nome")]
    public string? Nome { get; set; }
}
