using System.Text.Json.Serialization;

namespace Wsa.Quiz.Core.Models.Laboratorio.Architettura;

/// <summary>
/// File <c>traduzioni/&lt;lingua&gt;/laboratorio/arch/&lt;schedaId&gt;.json</c>.
/// Ogni campo è opzionale: ciò che manca resta in italiano.
/// </summary>
public class TraduzioneSchedaArch
{
    [JsonPropertyName("titolo")]
    public string? Titolo { get; set; }

    [JsonPropertyName("scenario")]
    public string? Scenario { get; set; }

    [JsonPropertyName("operazione")]
    public string? Operazione { get; set; }

    /// <summary>Traduzioni indicizzate per <see cref="VarianteArch.Id"/>.</summary>
    [JsonPropertyName("varianti")]
    public Dictionary<string, TraduzioneVarianteArch> Varianti { get; set; } = new();
}

/// <summary>
/// Traduzione dei testi di una singola <see cref="VarianteArch"/>.
/// </summary>
public class TraduzioneVarianteArch
{
    [JsonPropertyName("spiegazionePercorso")]
    public string? SpiegazionePercorso { get; set; }

    /// <summary>Traduzioni dei componenti indicizzate per <see cref="ComponenteArch.Id"/>.</summary>
    [JsonPropertyName("componenti")]
    public Dictionary<string, TraduzioneComponenteArch>? Componenti { get; set; }

    /// <summary>Etichette tradotte dei collegamenti indicizzate per <see cref="CollegamentoArch.Id"/>.</summary>
    [JsonPropertyName("collegamenti")]
    public Dictionary<string, string>? Collegamenti { get; set; }

    /// <summary>Stesso ordine e stesso numero di <see cref="VarianteArch.Difetti"/>.</summary>
    [JsonPropertyName("difetti")]
    public List<TraduzioneDifettoArch>? Difetti { get; set; }

    /// <summary>Stesso ordine e stesso numero di <see cref="VarianteArch.Eventi"/>.</summary>
    [JsonPropertyName("eventi")]
    public List<TraduzioneEventoArch>? Eventi { get; set; }
}

/// <summary>
/// Traduzione dei testi di un <see cref="ComponenteArch"/>.
/// </summary>
public class TraduzioneComponenteArch
{
    [JsonPropertyName("nome")]
    public string? Nome { get; set; }

    [JsonPropertyName("dettaglio")]
    public string? Dettaglio { get; set; }
}

/// <summary>
/// Traduzione dei testi didattici di un <see cref="DifettoArch"/>.
/// </summary>
public class TraduzioneDifettoArch
{
    [JsonPropertyName("indizio")]
    public string? Indizio { get; set; }

    [JsonPropertyName("spiegazione")]
    public string? Spiegazione { get; set; }

    /// <summary>Testi tradotti di <see cref="DifettoArch.Correzioni"/>, nello stesso ordine.</summary>
    [JsonPropertyName("correzioni")]
    public List<string>? Correzioni { get; set; }
}

/// <summary>
/// Traduzione dei testi di un <see cref="EventoArch"/>.
/// </summary>
public class TraduzioneEventoArch
{
    [JsonPropertyName("testo")]
    public string? Testo { get; set; }

    [JsonPropertyName("esito")]
    public string? Esito { get; set; }
}
