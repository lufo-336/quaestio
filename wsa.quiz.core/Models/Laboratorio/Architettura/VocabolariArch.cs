using System.Globalization;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.Core.Models.Laboratorio.Architettura;

/// <summary>
/// Vocabolario fisso dei tipi di difetto ammessi nelle schede del Laboratorio di architettura.
/// Le etichette localizzate stanno in <see cref="Strings"/> con prefisso <c>Lab_DifettoArch_</c>.
/// </summary>
public static class TipiDifettoArch
{
    public const string PuntoSingoloGuasto = "PuntoSingoloGuasto";
    public const string ChiamateSincroneCatena = "ChiamateSincroneCatena";
    public const string DatabaseCondiviso = "DatabaseCondiviso";
    public const string MancaCoda = "MancaCoda";
    public const string StatoSulNodo = "StatoSulNodo";
    public const string Cache = "Cache";
    public const string TimeoutRetryIdempotenza = "TimeoutRetryIdempotenza";
    public const string DoppiaScrittura = "DoppiaScrittura";
    public const string InternoEsposto = "InternoEsposto";
    public const string NessunLimiteTraffico = "NessunLimiteTraffico";

    private static readonly CultureInfo CulturaCanonica = new("it");

    /// <summary>Elenco fisso degli id nell'ordine in cui vengono mostrati nella UI.</summary>
    public static readonly string[] Tutti =
    {
        PuntoSingoloGuasto,
        ChiamateSincroneCatena,
        DatabaseCondiviso,
        MancaCoda,
        StatoSulNodo,
        Cache,
        TimeoutRetryIdempotenza,
        DoppiaScrittura,
        InternoEsposto,
        NessunLimiteTraffico,
    };

    /// <summary>True se <paramref name="id"/> appartiene al vocabolario.</summary>
    public static bool Valido(string id) => Tutti.Contains(id, StringComparer.Ordinal);

    /// <summary>Restituisce l'etichetta localizzata nella lingua corrente dell'app.</summary>
    public static string Etichetta(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return string.Empty;
        return Strings.ResourceManager.GetString($"Lab_DifettoArch_{id}", Strings.Culture) ?? id;
    }

    /// <summary>
    /// Restituisce l'etichetta canonica in italiano, usata come <c>Categoria</c>
    /// nei <see cref="DettaglioRisposta"/> così le statistiche restano coerenti al cambio lingua.
    /// </summary>
    public static string EtichettaCanonica(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return string.Empty;
        return Strings.ResourceManager.GetString($"Lab_DifettoArch_{id}", CulturaCanonica) ?? id;
    }
}

/// <summary>
/// Vocabolario fisso dei ruoli ammessi per un <see cref="ComponenteArch"/>.
/// </summary>
public static class RuoliArch
{
    public const string Client = "client";
    public const string Ingresso = "ingresso";
    public const string Servizio = "servizio";
    public const string Archivio = "archivio";
    public const string Coda = "coda";
    public const string Cache = "cache";

    /// <summary>Tutti i ruoli ammessi nello schema.</summary>
    public static readonly string[] Tutti =
    {
        Client,
        Ingresso,
        Servizio,
        Archivio,
        Coda,
        Cache,
    };

    /// <summary>True se <paramref name="id"/> appartiene al vocabolario dei ruoli.</summary>
    public static bool Valido(string id) => Tutti.Contains(id, StringComparer.Ordinal);
}

/// <summary>
/// Vocabolario fisso delle operazioni ammesse per un <see cref="CollegamentoArch"/>.
/// </summary>
public static class OperazioniArch
{
    public const string Richiesta = "richiesta";
    public const string Lettura = "lettura";
    public const string Scrittura = "scrittura";
    public const string Pubblicazione = "pubblicazione";

    /// <summary>Tutte le operazioni ammesse sui collegamenti.</summary>
    public static readonly string[] Tutti =
    {
        Richiesta,
        Lettura,
        Scrittura,
        Pubblicazione,
    };

    /// <summary>True se <paramref name="id"/> appartiene al vocabolario delle operazioni.</summary>
    public static bool Valido(string id) => Tutti.Contains(id, StringComparer.Ordinal);
}
