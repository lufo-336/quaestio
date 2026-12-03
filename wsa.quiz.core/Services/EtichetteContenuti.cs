using Wsa.Quiz.Core.Models;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.Core.Services;

/// <summary>
/// Nomi visualizzati di materie e categorie nella lingua corrente. Materia.Nome,
/// Domanda.MateriaNome e Domanda.Categoria restano chiavi canoniche (italiane):
/// statistiche e filtri cronologia raggruppano su quelle. Senza traduzione si
/// restituisce la chiave stessa.
/// </summary>
public sealed class EtichetteContenuti
{
    // ponytail: istanza globale perche' la lingua e' globale al processo;
    // MainView la sostituisce a ogni caricamento dei dati.
    public static EtichetteContenuti Correnti { get; set; } = new();

    private readonly Dictionary<string, string> _materie = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Materia, string Categoria), string> _categorie = new();

    public void Registra(string nomeMateriaCanonico, string? nome, IReadOnlyDictionary<string, string> categorie)
    {
        if (!string.IsNullOrWhiteSpace(nome))
            _materie[nomeMateriaCanonico] = nome;
        foreach (var (chiave, visualizzato) in categorie)
            if (!string.IsNullOrWhiteSpace(visualizzato))
                _categorie[(nomeMateriaCanonico, chiave)] = visualizzato;
    }

    // "Quizzone" non e' una materia ma una label multi-materia salvata in
    // cronologia: resta canonica nei dati, si traduce solo qui.
    public string Materia(string nomeCanonico)
    {
        if (string.Equals(nomeCanonico, FiltroCronologia.EtichettaQuizzone, StringComparison.OrdinalIgnoreCase))
            return Strings.Materia_Quizzone;
        // "C# · Laboratorio" / "Architettura · Laboratorio": il suffisso canonico e' italiano, si traduce solo qui.
        if (nomeCanonico.EndsWith(LaboratorioService.SuffissoMateria, StringComparison.Ordinal))
        {
            string prefisso = nomeCanonico[..^LaboratorioService.SuffissoMateria.Length];
            if (string.Equals(prefisso, ArchitetturaService.NomeCanonico, StringComparison.Ordinal))
                prefisso = Strings.Lab_Arch_Nome;
            return prefisso + " · " + Strings.Lab_ModoLaboratorio;
        }
        return _materie.TryGetValue(nomeCanonico, out var n) ? n : nomeCanonico;
    }

    public string Categoria(string nomeMateriaCanonico, string categoria)
    {
        // Nel Laboratorio la categoria e' l'etichetta italiana del tipo di difetto (TipiDifetto / TipiDifettoArch).
        if (nomeMateriaCanonico.EndsWith(LaboratorioService.SuffissoMateria, StringComparison.Ordinal))
        {
            string prefisso = nomeMateriaCanonico[..^LaboratorioService.SuffissoMateria.Length];
            if (string.Equals(prefisso, ArchitetturaService.NomeCanonico, StringComparison.Ordinal))
            {
                string? idArch = TipiDifettoArch.Tutti
                    .FirstOrDefault(t => TipiDifettoArch.EtichettaCanonica(t) == categoria);
                if (idArch != null)
                    return TipiDifettoArch.Etichetta(idArch);
            }

            string? id = TipiDifetto.Tutti
                .FirstOrDefault(t => TipiDifetto.EtichettaCanonica(t) == categoria);
            return id != null ? TipiDifetto.Etichetta(id) : categoria;
        }
        return _categorie.TryGetValue((nomeMateriaCanonico, categoria), out var n) ? n : categoria;
    }

    /// <summary>Modalita' salvata in cronologia: "Laboratorio" e' una costante canonica, le altre sono gia' testo libero.</summary>
    public static string Modalita(string modalita)
        => modalita == LaboratorioService.Modalita ? Strings.Lab_ModoLaboratorio : modalita;
}
