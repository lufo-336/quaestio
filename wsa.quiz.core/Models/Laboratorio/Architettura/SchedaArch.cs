using System.Text.Json.Serialization;

namespace Wsa.Quiz.Core.Models.Laboratorio.Architettura;

/// <summary>
/// Scheda del Laboratorio di architettura: uno scenario applicativo con numeri e requisiti,
/// l'operazione normale da tracciare al passo 1 e 2–4 varianti architetturali.
/// </summary>
public class SchedaArch
{
    /// <summary>Identificativo kebab-case, unico fra le schede di architettura (es. "checkout-sincrono").</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Titolo breve mostrato in testa alla scheda.</summary>
    [JsonPropertyName("titolo")]
    public string Titolo { get; set; } = string.Empty;

    /// <summary>Livello di difficoltà: "base", "media" o "alta" (vedi <see cref="LivelliLab"/>).</summary>
    [JsonPropertyName("livello")]
    public string Livello { get; set; } = string.Empty;

    /// <summary>Descrizione del sistema reale con volumi, traffico e requisiti di qualità.</summary>
    [JsonPropertyName("scenario")]
    public string Scenario { get; set; } = string.Empty;

    /// <summary>Operazione normale dello scenario da tracciare nel passo 1 "Prevedi".</summary>
    [JsonPropertyName("operazione")]
    public string Operazione { get; set; } = string.Empty;

    /// <summary>Varianti architetturali difettose della scheda (2–4).</summary>
    [JsonPropertyName("varianti")]
    public List<VarianteArch> Varianti { get; set; } = new();
}

/// <summary>
/// Singola variante architetturale di una <see cref="SchedaArch"/>, usata su tutti e tre i passaggi.
/// </summary>
public class VarianteArch
{
    /// <summary>Identificativo della variante nella scheda (es. "v1", "v2").</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Componenti disposti sulla griglia a 3 colonne.</summary>
    [JsonPropertyName("componenti")]
    public List<ComponenteArch> Componenti { get; set; } = new();

    /// <summary>Collegamenti orientati fra i componenti dello schema.</summary>
    [JsonPropertyName("collegamenti")]
    public List<CollegamentoArch> Collegamenti { get; set; } = new();

    /// <summary>Id dei componenti attraversati nell'ordine dall'operazione normale del passo 1.</summary>
    [JsonPropertyName("percorso")]
    public List<string> Percorso { get; set; } = new();

    /// <summary>Spiegazione breve mostrata dopo la risposta al passo 1.</summary>
    [JsonPropertyName("spiegazionePercorso")]
    public string SpiegazionePercorso { get; set; } = string.Empty;

    /// <summary>
    /// Difetti architetturali presenti nella variante, elencati dal più grave al meno grave
    /// (il primo fornisce la categoria canonica quando nessun difetto è mancato o sbagliato).
    /// </summary>
    [JsonPropertyName("difetti")]
    public List<DifettoArch> Difetti { get; set; } = new();

    /// <summary>Eventi candidati per il passo 3 "Rompilo" (3–4).</summary>
    [JsonPropertyName("eventi")]
    public List<EventoArch> Eventi { get; set; } = new();
}

/// <summary>
/// Singolo componente disegnato come riquadro nello schema a 3 colonne.
/// </summary>
public class ComponenteArch
{
    /// <summary>Identificativo del componente nella variante, unico anche rispetto ai collegamenti.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Nome breve mostrato nel riquadro (es. "Ordini", "DB principale").</summary>
    [JsonPropertyName("nome")]
    public string Nome { get; set; } = string.Empty;

    /// <summary>Riga di dettaglio libero sotto il nome (es. "in memoria", "Redis").</summary>
    [JsonPropertyName("dettaglio")]
    public string Dettaglio { get; set; } = string.Empty;

    /// <summary>Ruolo architetturale del componente (vedi <see cref="RuoliArch"/>).</summary>
    [JsonPropertyName("ruolo")]
    public string Ruolo { get; set; } = string.Empty;

    /// <summary>Indice 0-based della riga sulla griglia.</summary>
    [JsonPropertyName("riga")]
    public int Riga { get; set; }

    /// <summary>Indice della colonna sulla griglia (0..2).</summary>
    [JsonPropertyName("colonna")]
    public int Colonna { get; set; }

    /// <summary>Numero di istanze attive (&gt;= 1).</summary>
    [JsonPropertyName("istanze")]
    public int Istanze { get; set; }

    /// <summary>True se il componente mantiene stato locale sul nodo (sessioni, file, cache locale).</summary>
    [JsonPropertyName("conStato")]
    public bool ConStato { get; set; }

    /// <summary>True se il componente è raggiungibile direttamente da internet.</summary>
    [JsonPropertyName("esposto")]
    public bool Esposto { get; set; }
}

/// <summary>
/// Collegamento orientato fra due <see cref="ComponenteArch"/> dello schema.
/// </summary>
public class CollegamentoArch
{
    /// <summary>Identificativo del collegamento nella variante, unico anche rispetto ai componenti.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Id del componente sorgente.</summary>
    [JsonPropertyName("da")]
    public string Da { get; set; } = string.Empty;

    /// <summary>Id del componente destinazione.</summary>
    [JsonPropertyName("a")]
    public string A { get; set; } = string.Empty;

    /// <summary>Etichetta breve mostrata nella pillola sulla freccia (es. "sincrono", "coda").</summary>
    [JsonPropertyName("etichetta")]
    public string Etichetta { get; set; } = string.Empty;

    /// <summary>Tipo di operazione rappresentata dal collegamento (vedi <see cref="OperazioniArch"/>).</summary>
    [JsonPropertyName("operazione")]
    public string Operazione { get; set; } = string.Empty;

    /// <summary>True se la chiamata blocca il chiamante fino alla risposta; false se asincrona.</summary>
    [JsonPropertyName("sincrono")]
    public bool Sincrono { get; set; }
}

/// <summary>
/// Singolo difetto architetturale presente in una <see cref="VarianteArch"/>.
/// </summary>
public class DifettoArch
{
    /// <summary>
    /// Id dei componenti e/o collegamenti che appartengono al difetto:
    /// toccarne uno qualsiasi vale come trovato; gli insiemi di difetti diversi nella stessa variante sono disgiunti.
    /// </summary>
    [JsonPropertyName("elementi")]
    public List<string> Elementi { get; set; } = new();

    /// <summary>Identificativo del tipo di difetto (vedi <see cref="TipiDifettoArch"/>).</summary>
    [JsonPropertyName("tipo")]
    public string Tipo { get; set; } = string.Empty;

    /// <summary>Indizio per la seconda possibilità a base e media: orienta senza svelare la risposta.</summary>
    [JsonPropertyName("indizio")]
    public string Indizio { get; set; } = string.Empty;

    /// <summary>Spiegazione mostrata dopo la risposta e salvata in cronologia.</summary>
    [JsonPropertyName("spiegazione")]
    public string Spiegazione { get; set; } = string.Empty;

    /// <summary>Tre azioni candidate sullo schema per il livello media (esattamente una giusta).</summary>
    [JsonPropertyName("correzioni")]
    public List<CorrezioneArch> Correzioni { get; set; } = new();
}

/// <summary>
/// Opzione di correzione per un <see cref="DifettoArch"/> a livello media.
/// </summary>
public class CorrezioneArch
{
    /// <summary>Descrizione concreta dell'intervento sullo schema.</summary>
    [JsonPropertyName("testo")]
    public string Testo { get; set; } = string.Empty;

    /// <summary>True per l'unica correzione valida a livello media.</summary>
    [JsonPropertyName("giusta")]
    public bool Giusta { get; set; }
}

/// <summary>
/// Evento candidato per il passo 3 "Rompilo".
/// </summary>
public class EventoArch
{
    /// <summary>Situazione concreta legata allo scenario.</summary>
    [JsonPropertyName("testo")]
    public string Testo { get; set; } = string.Empty;

    /// <summary>Descrizione precalcolata di ciò che accade nello schema quando si verifica l'evento.</summary>
    [JsonPropertyName("esito")]
    public string Esito { get; set; } = string.Empty;

    /// <summary>True se questo evento fa emergere un difetto della variante.</summary>
    [JsonPropertyName("espone")]
    public bool Espone { get; set; }
}
