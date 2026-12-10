using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Wsa.Quiz.App.State;
using Wsa.Quiz.Core.Models;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;
using Wsa.Quiz.Core.Services;
using Wsa.Quiz.Core.Services.Git;
using Wsa.Quiz.Core.Risorse;

namespace Wsa.Quiz.App.Views;

/// <summary>
/// Tab "Gestione contenuti": segue l'interruttore globale Quiz | Laboratorio.
/// In modalità Quiz mostra l'elenco materie (built-in + importate) con rimozione
/// e sezioni nascondibili, i due flussi di import da JSON e il download di guida
/// + motore delle domande. In modalità Laboratorio mostra le schede proprie per
/// linguaggio, l'import multiplo di schede JSON e il download di guida + motore
/// del Laboratorio.
/// </summary>
public partial class GestioneContenutiView : TabellaViewBase<MateriaListItem>
{
    /// <summary>Sollevato dopo una modifica riuscita ai contenuti: la MainView ricarica i dati e mostra l'eventuale esito.</summary>
    public event EventHandler<string?>? ContenutiCambiati;

    /// <summary>Sollevato quando l'utente commuta l'interruttore globale Quiz | Laboratorio.</summary>
    public event EventHandler<bool>? LaboratorioCambiato;

    private ContenutiUtenteService? _contenutiUtente;
    private List<Materia> _materie = new();
    private List<Domanda> _tutteDomande = new();
    private ISet<(string, string)> _sezioniEscluse = new HashSet<(string, string)>();
    private IReadOnlyList<SchedaLab> _schedeLab = Array.Empty<SchedaLab>();
    private IReadOnlyList<SchedaArch> _schedeArch = Array.Empty<SchedaArch>();
    private int _livelliGit;

    private bool _laboratorio;
    /// <summary>True in modalità Laboratorio, false in modalità Quiz.</summary>
    public bool Laboratorio
    {
        get => _laboratorio;
        set
        {
            if (_laboratorio == value) return;
            _laboratorio = value;
            Raise();
            AnnullaAnteprima();
            AzzeraConferme();
            AzzeraConfermeSezioni();
            AzzeraConfermeSchede();
            EsitoLabText = string.Empty;
            Sottotitolo = FormatSottotitolo(Sessioni.Count);
            LaboratorioCambiato?.Invoke(this, _laboratorio);
        }
    }

    private string _esitoLabText = string.Empty;
    public string EsitoLabText
    {
        get => _esitoLabText;
        private set
        {
            if (_esitoLabText == value) return;
            _esitoLabText = value;
            Raise();
            Raise(nameof(HaEsitoLab));
        }
    }

    public bool HaEsitoLab => !string.IsNullOrEmpty(_esitoLabText);

    public ObservableCollection<LinguaggioSchedeItem> LinguaggiSchede { get; } = new();

    private string? _pendingNuovaMateriaNome;
    private string? _pendingMateriaEsistenteId;
    private string? _pendingMateriaEsistenteNome;
    private List<Domanda>? _pendingDomande;
    private List<EsitoFileScheda>? _pendingEsitiLab;

    public GestioneContenutiView()
    {
        InitializeComponent();
    }

    public void Inizializza(
        StorageService storage,
        ContenutiUtenteService contenutiUtente,
        List<Materia> materie,
        List<Domanda> tutteDomande,
        ISet<(string, string)> sezioniEscluse,
        IReadOnlyList<SchedaLab> schedeLab,
        bool laboratorio)
        => Inizializza(storage, contenutiUtente, materie, tutteDomande, sezioniEscluse, schedeLab, Array.Empty<SchedaArch>(), laboratorio);

    public void Inizializza(
        StorageService storage,
        ContenutiUtenteService contenutiUtente,
        List<Materia> materie,
        List<Domanda> tutteDomande,
        ISet<(string, string)> sezioniEscluse,
        IReadOnlyList<SchedaLab> schedeLab,
        IReadOnlyList<SchedaArch> schedeArch,
        bool laboratorio,
        int livelliGit = 0)
    {
        _contenutiUtente = contenutiUtente;
        _materie = materie;
        _tutteDomande = tutteDomande;
        _sezioniEscluse = sezioniEscluse;
        _schedeLab = schedeLab;
        _schedeArch = schedeArch ?? Array.Empty<SchedaArch>();
        _livelliGit = Math.Max(0, livelliGit);
        _laboratorio = laboratorio;
        Raise(nameof(Laboratorio));
        base.Inizializza(storage); // TabellaViewBase.Inizializza: setta _storage e chiama Ricarica()
    }

    /// <summary>Scrive il testo d'esito nella modalità attiva (chiamato anche dalla MainView dopo il ricaricamento).</summary>
    public void MostraEsito(string? testo)
    {
        if (_laboratorio)
            EsitoLabText = testo ?? string.Empty;
        else
            EsitoNuovaMateria.Text = testo ?? string.Empty;
    }

    private void OnModoQuizClick(object? sender, RoutedEventArgs e) => Laboratorio = false;

    private void OnModoLabClick(object? sender, RoutedEventArgs e) => Laboratorio = true;

    protected override void RicaricaCore()
    {
        var perMateria = _tutteDomande
            .GroupBy(d => d.MateriaId)
            .ToDictionary(g => g.Key, g => (IReadOnlyCollection<Domanda>)g.ToList());
        foreach (var m in _materie.OrderBy(m => m.Nome))
        {
            var dom = perMateria.TryGetValue(m.Id, out var l) ? l : Array.Empty<Domanda>();
            Sessioni.Add(new MateriaListItem(m, dom, _sezioniEscluse));
        }

        LinguaggiSchede.Clear();
        foreach (var (id, nome) in LaboratorioService.Linguaggi)
        {
            int incluse = _schedeLab.Count(s => !s.Propria && string.Equals(s.Linguaggio, id, StringComparison.OrdinalIgnoreCase));
            var proprie = _schedeLab
                .Where(s => s.Propria && string.Equals(s.Linguaggio, id, StringComparison.OrdinalIgnoreCase))
                .OrderBy(s => s.Titolo, StringComparer.CurrentCultureIgnoreCase)
                .Select(s => new SchedaPropriaListItem(s, EtichettaLivelloLab(s.Livello)))
                .ToList();
            LinguaggiSchede.Add(new LinguaggioSchedeItem(id, nome, incluse, proprie));
        }
        LinguaggiSchede.Add(new LinguaggioSchedeItem(
            ArchitetturaService.IdTema,
            Strings.Lab_Arch_Nome,
            _schedeArch.Count,
            Array.Empty<SchedaPropriaListItem>(),
            soloIncluse: true));
        if (_livelliGit > 0)
        {
            string conteggioGit = _livelliGit == 1
                ? Strings.Git_Gestione_UnLivello
                : string.Format(Strings.Git_Gestione_NLivelli, _livelliGit);
            LinguaggiSchede.Add(new LinguaggioSchedeItem(
                GitLabService.IdTema,
                Strings.Git_Nome,
                _livelliGit,
                Array.Empty<SchedaPropriaListItem>(),
                soloIncluse: true,
                conteggioEtichetta: conteggioGit));
        }
    }

    // ---------------------------------------------------------------- SEZIONI (nascondi/ripristina)

    /// <summary>Azzera la conferma "Nascondi" su tutte le sezioni di tutte le materie.</summary>
    private void AzzeraConfermeSezioni()
    {
        foreach (var m in Sessioni)
            foreach (var s in m.Sezioni)
                s.InAttesaConfermaNascondi = false;
    }

    private void OnNascondiSezioneClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SezioneListItem sez })
        {
            AzzeraConfermeSezioni();
            sez.InAttesaConfermaNascondi = true;
        }
    }

    private void OnAnnullaNascondiSezioneClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SezioneListItem sez })
            sez.InAttesaConfermaNascondi = false;
    }

    private void OnConfermaNascondiSezioneClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SezioneListItem sez } && _contenutiUtente != null)
        {
            _contenutiUtente.NascondiSezione(sez.MateriaId, sez.Categoria);
            ContenutiCambiati?.Invoke(this, null);
        }
    }

    private void OnRipristinaSezioneClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SezioneListItem sez } && _contenutiUtente != null)
        {
            _contenutiUtente.RipristinaSezione(sez.MateriaId, sez.Categoria);
            ContenutiCambiati?.Invoke(this, null);
        }
    }

    protected override string FormatSottotitolo(int count)
    {
        if (_laboratorio)
        {
            int totaleLab = _schedeLab.Count + _schedeArch.Count + _livelliGit;
            return totaleLab == 0
                ? Strings.GestioneLab_NessunaScheda
                : string.Format(Strings.GestioneLab_SchedeDisponibili, totaleLab);
        }

        return count == 0
            ? Strings.Gestione_NessunaMateria
            : string.Format(Strings.Gestione_MaterieDisponibili, count);
    }

    protected override void EliminaDaStorage(MateriaListItem item)
    {
        if (!item.Importata || _contenutiUtente == null) return;
        _contenutiUtente.RimuoviMateria(item.Id);
        ContenutiCambiati?.Invoke(this, null);
    }

    // ---------------------------------------------------------------- SCHEDE PROPRIE (Laboratorio)

    private void AzzeraConfermeSchede()
    {
        foreach (var lang in LinguaggiSchede)
            foreach (var s in lang.Proprie)
                s.InAttesaConfermaEliminazione = false;
    }

    private void OnEliminaSchedaClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SchedaPropriaListItem item })
        {
            AzzeraConfermeSchede();
            item.InAttesaConfermaEliminazione = true;
        }
    }

    private void OnAnnullaEliminaSchedaClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: SchedaPropriaListItem item })
            item.InAttesaConfermaEliminazione = false;
    }

    private void OnConfermaEliminaSchedaClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SchedaPropriaListItem item } || _contenutiUtente == null) return;

        try
        {
            _contenutiUtente.EliminaSchedaUtente(item.Linguaggio, item.Id);
        }
        catch (Exception ex)
        {
            MostraEsito(string.Format(Strings.Errore_ImprevistoDettaglio, ex.Message));
            return;
        }

        ContenutiCambiati?.Invoke(this, string.Format(Strings.GestioneLab_SchedaEliminata, item.Titolo));
    }

    private async Task<string?> ScegliFileJsonAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } provider) return null;

        var risultati = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.Gestione_ScegliFileTitolo,
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } } }
        });
        if (risultati.Count == 0) return null;

        await using var stream = await risultati[0].OpenReadAsync();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    private void MostraErrori(List<string> errori)
    {
        PannelloAnteprima.IsVisible = true;
        Dispatcher.UIThread.Post(() => PannelloAnteprima.BringIntoView(), DispatcherPriority.Background);
        AnteprimaTitoloText.Text = string.Format(Strings.Gestione_FileNonValido, errori.Count);
        AnteprimaLista.ItemsSource = errori
            .Select(err => new AnteprimaRigaItem(err, null, haErrore: true, sostituisce: false))
            .ToList();
        BottoneConferma.IsVisible = false;
        _pendingDomande = null;
        _pendingEsitiLab = null;
    }

    private void MostraAnteprima(string titolo, List<Domanda> domande)
    {
        PannelloAnteprima.IsVisible = true;
        Dispatcher.UIThread.Post(() => PannelloAnteprima.BringIntoView(), DispatcherPriority.Background);
        AnteprimaTitoloText.Text = titolo;
        AnteprimaLista.ItemsSource = domande
            .Select(d => new AnteprimaRigaItem(
                $"[{d.Categoria}] {(d.DomandaTesto.Length <= 70 ? d.DomandaTesto : d.DomandaTesto[..70] + "…")}",
                null,
                haErrore: false,
                sostituisce: false))
            .ToList();
        BottoneConferma.IsVisible = true;
    }

    private void MostraAnteprimaLab(List<EsitoFileScheda> esiti)
    {
        int validi = esiti.Count(e => e.Scheda != null);
        int scartati = esiti.Count - validi;

        PannelloAnteprima.IsVisible = true;
        Dispatcher.UIThread.Post(() => PannelloAnteprima.BringIntoView(), DispatcherPriority.Background);

        AnteprimaTitoloText.Text = validi == 0
            ? string.Format(Strings.GestioneLab_AnteprimaNessunaValida, scartati)
            : scartati == 0
                ? string.Format(Strings.GestioneLab_AnteprimaValide, validi)
                : string.Format(Strings.GestioneLab_AnteprimaMista, validi, scartati);

        var righe = new List<AnteprimaRigaItem>(esiti.Count);
        foreach (var e in esiti)
        {
            if (e.Scheda != null)
            {
                string testo = $"{e.Scheda.Titolo} · {EtichettaLivelloLab(e.Scheda.Livello)} · {NomeLinguaggioLab(e.Scheda.Linguaggio)}";
                string? dettaglio = e.Sostituisce ? Strings.GestioneLab_SostituisceEsistente : null;
                righe.Add(new AnteprimaRigaItem(testo, dettaglio, haErrore: false, sostituisce: e.Sostituisce));
            }
            else
            {
                righe.Add(new AnteprimaRigaItem(
                    e.NomeFile,
                    string.Join("\n", e.Errori),
                    haErrore: true,
                    sostituisce: false));
            }
        }

        AnteprimaLista.ItemsSource = righe;
        BottoneConferma.IsVisible = validi > 0;
    }

    private void AnnullaAnteprima()
    {
        PannelloAnteprima.IsVisible = false;
        _pendingDomande = null;
        _pendingNuovaMateriaNome = null;
        _pendingMateriaEsistenteId = null;
        _pendingEsitiLab = null;
    }

    private void OnAnnullaImportClick(object? sender, RoutedEventArgs e) => AnnullaAnteprima();

    // Il bottone import della nuova materia resta disabilitato finche' non c'e' un nome:
    // rende ovvio che il nome va messo prima e toglie il click "morto".
    private void OnNomeNuovaMateriaChanged(object? sender, TextChangedEventArgs e) =>
        BottoneImportNuova.IsEnabled = !string.IsNullOrWhiteSpace(NomeNuovaMateria.Text);

    // Idem per "aggiungi a materia esistente": abilitato solo con una materia scelta.
    private void OnSelettoreMateriaChanged(object? sender, SelectionChangedEventArgs e) =>
        BottoneImportAggiungi.IsEnabled = SelettoreMateria.SelectedItem is MateriaListItem;

    // I gestori che usano il selettore file sono avvolti in try/catch (come
    // EsportaSicuro in CronologiaView): nel browser un'eccezione che esce da un
    // async void dopo una chiamata JavaScript chiude l'intero runtime .NET.
    private async void OnScegliFileNuovaMateriaClick(object? sender, RoutedEventArgs e)
    {
        try { await ScegliFileNuovaMateriaAsync(); }
        catch (Exception ex) { EsitoNuovaMateria.Text = string.Format(Strings.Errore_ImprevistoDettaglio, ex.Message); }
    }

    private async Task ScegliFileNuovaMateriaAsync()
    {
        string nome = NomeNuovaMateria.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(nome))
        {
            EsitoNuovaMateria.Text = Strings.Gestione_InserisciNome;
            return;
        }

        string? json = await ScegliFileJsonAsync();
        if (json == null) return;

        var (domande, errori) = ValidatoreImportDomande.Valida(json);
        if (errori.Count > 0)
        {
            MostraErrori(errori);
            return;
        }

        _pendingNuovaMateriaNome = nome;
        _pendingMateriaEsistenteId = null;
        _pendingDomande = domande;
        MostraAnteprima(string.Format(Strings.Gestione_AnteprimaNuova, nome, domande.Count), domande);
    }

    private async void OnScegliFileAggiungiClick(object? sender, RoutedEventArgs e)
    {
        try { await ScegliFileAggiungiAsync(); }
        catch (Exception ex) { EsitoAggiungi.Text = string.Format(Strings.Errore_ImprevistoDettaglio, ex.Message); }
    }

    private async Task ScegliFileAggiungiAsync()
    {
        if (SelettoreMateria.SelectedItem is not MateriaListItem materia)
        {
            EsitoAggiungi.Text = Strings.Gestione_ScegliPrima;
            return;
        }

        string? json = await ScegliFileJsonAsync();
        if (json == null) return;

        var (domande, errori) = ValidatoreImportDomande.Valida(json);
        if (errori.Count > 0)
        {
            MostraErrori(errori);
            return;
        }

        _pendingNuovaMateriaNome = null;
        _pendingMateriaEsistenteId = materia.Id;
        _pendingMateriaEsistenteNome = materia.Etichetta;
        _pendingDomande = domande;
        MostraAnteprima(string.Format(Strings.Gestione_AnteprimaAggiungi, materia.Etichetta, domande.Count), domande);
    }

    private void OnConfermaImportClick(object? sender, RoutedEventArgs e)
    {
        if (_contenutiUtente == null) return;

        if (_pendingEsitiLab != null)
        {
            ConfermaImportLab();
            return;
        }

        if (_pendingDomande == null) return;

        if (_pendingNuovaMateriaNome != null)
        {
            _contenutiUtente.CreaMateria(_pendingNuovaMateriaNome, _pendingDomande, _materie.Select(m => m.Id));
            EsitoNuovaMateria.Text = string.Format(Strings.Gestione_MateriaCreata, _pendingNuovaMateriaNome, _pendingDomande.Count);
            NomeNuovaMateria.Text = "";
        }
        else if (_pendingMateriaEsistenteId != null)
        {
            var esistenti = _tutteDomande.Where(d => d.MateriaId == _pendingMateriaEsistenteId);
            var (aggiunte, duplicati) = _contenutiUtente.AggiungiDomande(_pendingMateriaEsistenteId, _pendingDomande, esistenti);
            EsitoAggiungi.Text = string.Format(Strings.Gestione_DomandeAggiunte, aggiunte, _pendingMateriaEsistenteNome, duplicati);
        }

        AnnullaAnteprima();
        ContenutiCambiati?.Invoke(this, null);
    }

    private void ConfermaImportLab()
    {
        if (_pendingEsitiLab == null || _contenutiUtente == null) return;

        int importate = 0;
        int scartate = 0;
        try
        {
            foreach (var esito in _pendingEsitiLab)
            {
                if (esito.Scheda != null)
                {
                    _contenutiUtente.SalvaSchedaUtente(esito.Scheda.Linguaggio, esito.Scheda.Id, esito.Json);
                    importate++;
                }
                else
                {
                    scartate++;
                }
            }
        }
        catch (Exception ex)
        {
            AnnullaAnteprima();
            MostraEsito(string.Format(Strings.Errore_ImprevistoDettaglio, ex.Message));
            return;
        }

        AnnullaAnteprima();
        string msg = scartate == 0
            ? string.Format(Strings.GestioneLab_Importate, importate)
            : string.Format(Strings.GestioneLab_ImportateEScartate, importate, scartate);
        ContenutiCambiati?.Invoke(this, msg);
    }

    private async void OnScegliFileLabClick(object? sender, RoutedEventArgs e)
    {
        try { await ScegliFileLabAsync(); }
        catch (Exception ex) { MostraEsito(string.Format(Strings.Errore_ImprevistoDettaglio, ex.Message)); }
    }

    private async Task ScegliFileLabAsync()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } provider) return;

        var risultati = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.GestioneLab_ScegliFileTitolo,
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("JSON")
                {
                    Patterns = ["*.json"],
                    MimeTypes = ["application/json"],
                    AppleUniformTypeIdentifiers = ["public.json"]
                }
            }
        });
        if (risultati.Count == 0) return;

        var file = new List<(string NomeFile, string Json)>(risultati.Count);
        foreach (var f in risultati)
        {
            await using var stream = await f.OpenReadAsync();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string json = await reader.ReadToEndAsync();
            string nome = string.IsNullOrEmpty(f.Name) ? "scheda.json" : f.Name;
            file.Add((nome, json));
        }

        var idInclusi = _schedeLab.Where(s => !s.Propria).Select(s => (s.Linguaggio, s.Id));
        var idPropri = _schedeLab.Where(s => s.Propria).Select(s => (s.Linguaggio, s.Id));
        var esiti = ValidatoreImportSchede.ValidaLotto(file, idInclusi, idPropri);

        _pendingDomande = null;
        _pendingNuovaMateriaNome = null;
        _pendingMateriaEsistenteId = null;
        _pendingEsitiLab = esiti;
        MostraAnteprimaLab(esiti);
    }

    private async void OnScaricaGuidaClick(object? sender, RoutedEventArgs e) =>
        await ScaricaFileSicuro("avares://Wsa.Quiz.App/Assets/Guida/GUIDA_GENERAZIONE_DOMANDE.md", "GUIDA_GENERAZIONE_DOMANDE.md");

    private async void OnScaricaMotoreClick(object? sender, RoutedEventArgs e) =>
        await ScaricaFileSicuro("avares://Wsa.Quiz.App/Assets/Guida/quiz-engine.js", "quiz-engine.js");

    private async void OnScaricaGuidaLabClick(object? sender, RoutedEventArgs e) =>
        await ScaricaFileSicuro("avares://Wsa.Quiz.App/Assets/Guida/GUIDA_GENERAZIONE_SCHEDE.md", "GUIDA_GENERAZIONE_SCHEDE.md");

    private async void OnScaricaMotoreLabClick(object? sender, RoutedEventArgs e) =>
        await ScaricaFileSicuro("avares://Wsa.Quiz.App/Assets/Guida/motore-laboratorio.cs", "motore-laboratorio.cs");

    private async Task ScaricaFileSicuro(string uriAsset, string nomeSuggerito)
    {
        try { await ScaricaFile(uriAsset, nomeSuggerito); }
        catch (Exception ex) { MostraEsito(string.Format(Strings.Errore_ImprevistoDettaglio, ex.Message)); }
    }

    private async Task ScaricaFile(string uriAsset, string nomeSuggerito)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } provider) return;

        var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = nomeSuggerito });
        if (file == null) return;

        using var origine = AssetLoader.Open(new Uri(uriAsset));
        await using var destinazione = await file.OpenWriteAsync();
        await origine.CopyToAsync(destinazione);
    }

    private static string EtichettaLivelloLab(string livello) => livello.ToLowerInvariant() switch
    {
        LivelliLab.Base => Strings.Lab_Livello_Base,
        LivelliLab.Media => Strings.Lab_Livello_Media,
        LivelliLab.Alta => Strings.Lab_Livello_Alta,
        _ => livello
    };

    private static string NomeLinguaggioLab(string id) =>
        LaboratorioService.Linguaggi
            .FirstOrDefault(l => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase))
            .Nome ?? id;
}

/// <summary>Raggruppamento per linguaggio nel riquadro "Le tue schede" (modalità Laboratorio).</summary>
public sealed class LinguaggioSchedeItem
{
    public string Id { get; }
    public string Nome { get; }
    public string ConteggioEtichetta { get; }
    public IReadOnlyList<SchedaPropriaListItem> Proprie { get; }
    public bool HaProprie => Proprie.Count > 0;

    public LinguaggioSchedeItem(
        string id,
        string nome,
        int incluse,
        IReadOnlyList<SchedaPropriaListItem> proprie,
        bool soloIncluse = false,
        string? conteggioEtichetta = null)
    {
        Id = id;
        Nome = nome;
        ConteggioEtichetta = conteggioEtichetta ?? (soloIncluse
            ? string.Format(Strings.GestioneLab_ConteggioSoloIncluse, incluse)
            : string.Format(Strings.GestioneLab_ConteggioLinguaggio, incluse, proprie.Count));
        Proprie = proprie;
    }
}

/// <summary>Voce di una scheda propria nel riquadro "Le tue schede", con conferma inline di eliminazione.</summary>
public sealed class SchedaPropriaListItem : ObservableObject, IConfermaEliminazione
{
    public string Id { get; }
    public string Linguaggio { get; }
    public string Titolo { get; }
    public string LivelloEtichetta { get; }

    private bool _inAttesaConferma;
    public bool InAttesaConfermaEliminazione
    {
        get => _inAttesaConferma;
        set
        {
            if (SetField(ref _inAttesaConferma, value))
                RaisePropertyChanged(nameof(NonInAttesaConferma));
        }
    }

    public bool NonInAttesaConferma => !_inAttesaConferma;

    public SchedaPropriaListItem(SchedaLab scheda, string livelloEtichetta)
    {
        Id = scheda.Id;
        Linguaggio = scheda.Linguaggio;
        Titolo = scheda.Titolo;
        LivelloEtichetta = livelloEtichetta;
    }
}

/// <summary>Riga dell'anteprima import (condivisa tra Quiz e Laboratorio).</summary>
public sealed class AnteprimaRigaItem
{
    public string Testo { get; }
    public string? Dettaglio { get; }
    public bool HaErrore { get; }
    public bool Sostituisce { get; }
    public bool Normale => !HaErrore;
    public bool HaDettaglioErrore => HaErrore && !string.IsNullOrEmpty(Dettaglio);

    public AnteprimaRigaItem(string testo, string? dettaglio, bool haErrore, bool sostituisce)
    {
        Testo = testo;
        Dettaglio = dettaglio;
        HaErrore = haErrore;
        Sostituisce = sostituisce;
    }
}
