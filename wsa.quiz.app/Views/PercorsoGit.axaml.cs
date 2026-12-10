using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Risorse;
using Wsa.Quiz.Core.Services.Git;

namespace Wsa.Quiz.App.Views;

/// <summary>
/// Sentiero verticale unico degli stage e dei livelli del Laboratorio di git.
/// </summary>
public partial class PercorsoGit : UserControl
{
    /// <summary>Sollevato alla selezione di un livello sbloccato o già completato.</summary>
    public event Action<LivelloGit>? LivelloRichiesto;

    /// <summary>Sollevato al click su "Domande dello stage".</summary>
    public event Action<StageGit>? DomandeStageRichieste;

    public ObservableCollection<StagePercorsoItem> StageVoci { get; } = new();

    public PercorsoGit()
    {
        InitializeComponent();
        DataContext = this;
    }

    /// <summary>
    /// Popola il sentiero con stage, livelli, stato di completamento e numero di domande disponibili per stage.
    /// </summary>
    public void Inizializza(
        IReadOnlyList<StageGit> stage,
        IReadOnlyList<LivelloGit> livelli,
        ProgressoGit progresso,
        IReadOnlyDictionary<string, int>? domandePerStage = null)
    {
        StageVoci.Clear();
        if (stage == null || stage.Count == 0 || livelli == null)
            return;

        var prog = progresso ?? new ProgressoGit();
        var completati = prog.Completati ?? new Dictionary<string, RecordLivelloGit>(StringComparer.Ordinal);

        var stageOrdinati = stage
            .Where(s => s != null && !string.IsNullOrWhiteSpace(s.Id))
            .OrderBy(s => s.Ordine)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();

        var livelliValidi = livelli
            .Where(l => l != null && !string.IsNullOrWhiteSpace(l.Id))
            .ToList();

        foreach (var s in stageOrdinati)
        {
            var livelliStage = livelliValidi
                .Where(l => string.Equals(l.Stage, s.Id, StringComparison.Ordinal))
                .OrderBy(l => l.Ordine)
                .ThenBy(l => l.Id, StringComparer.Ordinal)
                .ToList();

            int fatti = 0;
            bool almenoUnoSbloccato = false;
            var tappe = new List<LivelloPercorsoItem>(livelliStage.Count);

            for (int i = 0; i < livelliStage.Count; i++)
            {
                var liv = livelliStage[i];
                bool fatto = completati.TryGetValue(liv.Id, out var record) && record != null;
                bool sbloccato = fatto || GitLabService.Sbloccato(liv, prog, livelliValidi, stageOrdinati);
                bool corrente = !fatto && sbloccato;

                if (fatto) fatti++;
                if (sbloccato) almenoUnoSbloccato = true;

                string etichettaRecord = string.Empty;
                if (fatto && record != null)
                {
                    etichettaRecord = record.MiglioriComandi == 1
                        ? Strings.Git_Percorso_RecordUno
                        : string.Format(Strings.Git_Percorso_RecordMolti, record.MiglioriComandi);
                }

                tappe.Add(new LivelloPercorsoItem(
                    livello: liv,
                    titolo: $"{liv.Ordine}. {liv.Titolo}",
                    fatto: fatto,
                    corrente: corrente,
                    etichettaRecord: etichettaRecord,
                    mostraLineaSopra: i > 0,
                    mostraLineaSotto: i < livelliStage.Count - 1));
            }

            bool completo = livelliStage.Count > 0 && fatti == livelliStage.Count;
            bool bloccato = !completo && !almenoUnoSbloccato;
            bool mostraDomande = domandePerStage != null
                ? (domandePerStage.TryGetValue(s.Id, out int q) && q >= 5)
                : ((s.Categorie?.Count ?? 0) > 0 || (s.IdDomande?.Count ?? 0) > 0);

            StageVoci.Add(new StagePercorsoItem(
                stage: s,
                intestazione: $"{s.Ordine} · {s.Nome}",
                avanzamento: $"{fatti}/{livelliStage.Count}",
                completo: completo,
                bloccato: bloccato,
                mostraDomandeStage: mostraDomande,
                livelli: tappe));
        }
    }

    private void OnLivelloClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: LivelloPercorsoItem item } && item.PuoAprire)
            LivelloRichiesto?.Invoke(item.Livello);
    }

    private void OnDomandeStageClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: StagePercorsoItem item })
            DomandeStageRichieste?.Invoke(item.Stage);
    }
}

/// <summary>Rappresentazione visiva di uno stage nel sentiero Git.</summary>
public sealed class StagePercorsoItem
{
    public StageGit Stage { get; }
    public string Intestazione { get; }
    public string Avanzamento { get; }
    public bool Completo { get; }
    public bool Bloccato { get; }
    public bool MostraDomandeStage { get; }
    public IReadOnlyList<LivelloPercorsoItem> Livelli { get; }

    public StagePercorsoItem(
        StageGit stage,
        string intestazione,
        string avanzamento,
        bool completo,
        bool bloccato,
        bool mostraDomandeStage,
        IReadOnlyList<LivelloPercorsoItem> livelli)
    {
        Stage = stage;
        Intestazione = intestazione;
        Avanzamento = avanzamento;
        Completo = completo;
        Bloccato = bloccato;
        MostraDomandeStage = mostraDomandeStage;
        Livelli = livelli;
    }
}

/// <summary>Rappresentazione visiva di una tappa (livello) nello stage Git.</summary>
public sealed class LivelloPercorsoItem
{
    public LivelloGit Livello { get; }
    public string Titolo { get; }
    public bool Fatto { get; }
    public bool Corrente { get; }
    public bool Bloccato => !Fatto && !Corrente;
    public bool PuoAprire => Fatto || Corrente;
    public string EtichettaRecord { get; }
    public bool MostraLineaSopra { get; }
    public bool MostraLineaSotto { get; }
    public bool LineaSopraOk => Fatto || Corrente;
    public bool LineaSottoOk => Fatto;

    public LivelloPercorsoItem(
        LivelloGit livello,
        string titolo,
        bool fatto,
        bool corrente,
        string etichettaRecord,
        bool mostraLineaSopra,
        bool mostraLineaSotto)
    {
        Livello = livello;
        Titolo = titolo;
        Fatto = fatto;
        Corrente = corrente;
        EtichettaRecord = etichettaRecord;
        MostraLineaSopra = mostraLineaSopra;
        MostraLineaSotto = mostraLineaSotto;
    }
}
