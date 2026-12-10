using System.Text.Json.Serialization;

namespace Wsa.Quiz.Core.Models.Laboratorio.Git;

/// <summary>
/// Progresso dell'utente nel percorso del Laboratorio di git.
/// </summary>
public class ProgressoGit
{
    /// <summary>Livelli completati indicizzati per <see cref="LivelloGit.Id"/>.</summary>
    [JsonPropertyName("completati")]
    public Dictionary<string, RecordLivelloGit> Completati { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Registra il completamento del livello <paramref name="id"/> in <paramref name="comandi"/> comandi:
    /// conserva sempre il miglior risultato (numero minimo di comandi).
    /// </summary>
    public void Registra(string id, int comandi, DateTime data)
    {
        if (string.IsNullOrWhiteSpace(id) || comandi < 0)
            return;

        if (Completati.TryGetValue(id, out var esistente) && esistente != null)
        {
            if (comandi < esistente.MiglioriComandi)
            {
                esistente.MiglioriComandi = comandi;
                esistente.Data = data;
            }
            return;
        }

        Completati[id] = new RecordLivelloGit
        {
            MiglioriComandi = comandi,
            Data = data
        };
    }
}

/// <summary>
/// Record migliore registrato per un singolo livello del Laboratorio di git.
/// </summary>
public class RecordLivelloGit
{
    [JsonPropertyName("miglioriComandi")]
    public int MiglioriComandi { get; set; }

    [JsonPropertyName("data")]
    public DateTime Data { get; set; }
}
