using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Risorse;
using Wsa.Quiz.Core.Services;
using Wsa.Quiz.Core.Services.Git;

namespace Wsa.Quiz.App.Views;

/// <summary>
/// Schermata di esecuzione di un singolo livello del Laboratorio di git:
/// grafo dei commit, barra delle zone, condizioni ripiegabili con esempio di riferimento,
/// pannello di risoluzione conflitti a blocchi e riga di comando con chip e storico.
/// </summary>
public partial class LivelloGitView : UserControl, INotifyPropertyChanged
{
    /// <summary>Sollevato una sola volta quando tutte le condizioni del livello diventano vere.</summary>
    public event Action<LivelloGit, int>? Completato;

    /// <summary>Sollevato al click su Avanti dopo il completamento (prossimo livello nello stage, o null a fine stage).</summary>
    public event Action<LivelloGit?>? AvantiRichiesto;

    /// <summary>Sollevato quando l'utente preme Esci per tornare al percorso.</summary>
    public event Action? Uscito;

    public new event PropertyChangedEventHandler? PropertyChanged;

    private static readonly HashSet<string> ComandiFinti = new(StringComparer.Ordinal)
    {
        "crea",
        "modifica",
        "elimina",
        "risolvi"
    };

    private static readonly HashSet<string> ComandiSenzaArgomenti = new(StringComparer.Ordinal)
    {
        "status",
        "log",
        "diff",
        "commit",
        "merge --abort",
        "reflog",
        "rebase --continue",
        "rebase --skip",
        "rebase --abort",
        "cherry-pick --continue",
        "cherry-pick --abort"
    };

    private static readonly HashSet<string> ComandiConRiferimentoCommit = new(StringComparer.Ordinal)
    {
        "branch",
        "switch --detach",
        "checkout",
        "merge",
        "revert",
        "reset",
        "reset --soft",
        "reset --mixed",
        "reset --hard",
        "rebase",
        "cherry-pick"
    };

    private readonly LivelloGit _livello;
    private readonly IReadOnlyList<LivelloGit> _tutti;
    private readonly IReadOnlyList<StageGit> _stage;
    private readonly StorageService? _storage;
    private readonly Dictionary<string, int> _stageOrdine = new(StringComparer.Ordinal);
    private readonly LivelloGit? _prossimoLivello;
    private readonly RepoSimulato _repoEsempio;

    private RepoSimulato _repo = new();
    private int _comandiEseguiti;
    private bool _completato;
    private bool _spiegazioneAperta = true;
    private bool _condizioniAperte = true;
    private bool _mostraEsempio;

    private readonly List<StoricoComandoItem> _storicoCompleto = new();
    private readonly List<string> _comandiInseriti = new();
    private int _indiceStoricoCronologia;

    private readonly List<Grid> _griglieConflitto = new();
    private bool _layoutZoneStretto = AppEnv.TouchMode;
    private bool _layoutConflittiStretto = AppEnv.TouchMode;
    private IInputPane? _inputPane;

    public ObservableCollection<ZonaFileItem> ZoneLavoroVoci { get; } = new();
    public ObservableCollection<ZonaFileItem> ZoneStagingVoci { get; } = new();
    public ObservableCollection<CondizioneGitItem> CondizioniVoci { get; } = new();
    public ObservableCollection<StoricoComandoItem> StoricoVisibile { get; } = new();
    public ObservableCollection<ChipComandoItem> Chips { get; } = new();

    // ------------------------------------------------------------------ PROPRIETA' LEGATE DALLA UI

    public string TitoloLivello => _livello.Titolo;
    public string SpiegazioneLivello => _livello.Spiegazione;
    public string MetaLivello { get; }

    public bool SpiegazioneAperta
    {
        get => _spiegazioneAperta;
        private set
        {
            if (_spiegazioneAperta == value) return;
            _spiegazioneAperta = value;
            Raise();
            Raise(nameof(ChevronSpiegazione));
        }
    }

    public string ChevronSpiegazione => _spiegazioneAperta ? "▾" : "▸";

    public bool CondizioniAperte
    {
        get => _condizioniAperte;
        private set
        {
            if (_condizioniAperte == value) return;
            _condizioniAperte = value;
            Raise();
            Raise(nameof(ChevronCondizioni));
        }
    }

    // Il chevron sta in un Run a parte col font del codice: Archivo non ha
    // ▸/▾ e nel browser (WASM, nessun font di ripiego) uscirebbe un quadratino.
    public string ChevronCondizioni => _condizioniAperte ? "▾" : "▸";

    public bool MostraEsempio
    {
        get => _mostraEsempio;
        private set
        {
            if (_mostraEsempio == value) return;
            _mostraEsempio = value;
            Raise();
            Raise(nameof(EtichettaBottoneEsempio));
        }
    }

    public string EtichettaBottoneEsempio => _mostraEsempio
        ? Strings.Git_Cond_NascondiEsempio
        : Strings.Git_Cond_VediEsempio;

    public bool MostraBarraZone => _livello.MostraZone || _repo.FileInConflitto.Count > 0;
    public bool HaFileLavoro => ZoneLavoroVoci.Count > 0;
    public bool HaFileStaging => ZoneStagingVoci.Count > 0;

    private string _zoneRepoTesto = string.Empty;
    public string ZoneRepoTesto
    {
        get => _zoneRepoTesto;
        private set { if (_zoneRepoTesto != value) { _zoneRepoTesto = value; Raise(); } }
    }

    private string _zoneRepoOperazione = string.Empty;
    public string ZoneRepoOperazione
    {
        get => _zoneRepoOperazione;
        private set
        {
            if (_zoneRepoOperazione != value)
            {
                _zoneRepoOperazione = value;
                Raise();
                Raise(nameof(HaOperazioneInZone));
            }
        }
    }

    public bool HaOperazioneInZone => !string.IsNullOrEmpty(_zoneRepoOperazione);

    private string _intestazioneCondizioni = string.Empty;
    public string IntestazioneCondizioni
    {
        get => _intestazioneCondizioni;
        private set { if (_intestazioneCondizioni != value) { _intestazioneCondizioni = value; Raise(); } }
    }

    public bool HaConflitti => _repo.FileInConflitto.Count > 0;

    private string _bannerConflittoTesto = string.Empty;
    public string BannerConflittoTesto
    {
        get => _bannerConflittoTesto;
        private set { if (_bannerConflittoTesto != value) { _bannerConflittoTesto = value; Raise(); } }
    }

    public bool MostraPromemoriaOperazione => _repo.Operazione != OperazioneGit.Nessuna;

    private string _promemoriaOperazioneTesto = string.Empty;
    public string PromemoriaOperazioneTesto
    {
        get => _promemoriaOperazioneTesto;
        private set { if (_promemoriaOperazioneTesto != value) { _promemoriaOperazioneTesto = value; Raise(); } }
    }

    public bool IsCompletato => _completato;

    private string _titoloCompletamento = string.Empty;
    public string TitoloCompletamento
    {
        get => _titoloCompletamento;
        private set { if (_titoloCompletamento != value) { _titoloCompletamento = value; Raise(); } }
    }

    private string _suggerimentoSoluzioneTesto = string.Empty;
    public string SuggerimentoSoluzioneTesto
    {
        get => _suggerimentoSoluzioneTesto;
        private set
        {
            if (_suggerimentoSoluzioneTesto != value)
            {
                _suggerimentoSoluzioneTesto = value;
                Raise();
                Raise(nameof(MostraSuggerimentoOttimo));
            }
        }
    }

    public bool MostraSuggerimentoOttimo => !string.IsNullOrEmpty(_suggerimentoSoluzioneTesto);

    public string EtichettaAvanti => _prossimoLivello != null
        ? Strings.Lab_Avanti
        : Strings.Git_Fine_FineStage;

    public bool HaStorico => StoricoVisibile.Count > 0;

    // ------------------------------------------------------------------ COSTRUZIONE

    public LivelloGitView(
        LivelloGit livello,
        IReadOnlyList<LivelloGit> tutti,
        IReadOnlyList<StageGit> stage,
        StorageService? storage = null)
    {
        ArgumentNullException.ThrowIfNull(livello);

        InitializeComponent();

        _livello = livello;
        _tutti = tutti ?? Array.Empty<LivelloGit>();
        _stage = stage ?? Array.Empty<StageGit>();
        _storage = storage;
        _ = _storage; // Il salvataggio del progresso avviene in MainView su Completato (Task 11).

        foreach (var s in _stage)
        {
            if (s != null && !string.IsNullOrWhiteSpace(s.Id))
                _stageOrdine[s.Id] = s.Ordine;
        }

        string nomeStage = _stage
            .FirstOrDefault(s => s != null && string.Equals(s.Id, _livello.Stage, StringComparison.Ordinal))
            ?.Nome ?? string.Format(Strings.Git_Livello_StageFallback, _livello.Stage);

        var livelliStage = _tutti
            .Where(l => l != null && string.Equals(l.Stage, _livello.Stage, StringComparison.Ordinal))
            .OrderBy(l => l.Ordine)
            .ThenBy(l => l.Id, StringComparer.Ordinal)
            .ToList();

        int idx = livelliStage.FindIndex(l => string.Equals(l.Id, _livello.Id, StringComparison.Ordinal));
        int posizione = idx >= 0 ? idx + 1 : Math.Max(1, _livello.Ordine);
        int totale = Math.Max(posizione, livelliStage.Count);
        MetaLivello = string.Format(Strings.Git_Livello_Meta, nomeStage, posizione, totale);

        _prossimoLivello = idx >= 0
            ? (idx + 1 < livelliStage.Count ? livelliStage[idx + 1] : null)
            : livelliStage.FirstOrDefault(l => l.Ordine > _livello.Ordine);

        _repoEsempio = GitLabService.StatoIniziale(_livello);
        if (_livello.Soluzione != null)
        {
            foreach (string riga in _livello.Soluzione)
                _repoEsempio.Esegui(riga);
        }
        GrafoEsempio.Repo = _repoEsempio;

        DataContext = this;
        ApplicaLayoutZone(_layoutZoneStretto);
        SizeChanged += OnVistaSizeChanged;
        GotFocus += (_, e) =>
        {
            if (e.Source == this && !_completato && !AppEnv.TouchMode)
                ComandoBox.Focus(NavigationMethod.Tab);
        };

        InizializzaStatoLivello();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // Su telefono sposta la riga di comando sopra la tastiera. Su Android l'altezza
        // arriva dalla MainActivity (AppEnv.ImeInsetPx): l'InputPane di Avalonia sul
        // Galaxy S21 non riporta nulla. InputPane.OccludedRect resta come ripiego (iOS).
        AppEnv.ImeInsetChanged += OnImeInsetChanged;
        _inputPane = TopLevel.GetTopLevel(this)?.InputPane;
        if (_inputPane != null)
            _inputPane.StateChanged += OnInputPaneStateChanged;
        ApplicaSpazioTastiera();

        if (!AppEnv.TouchMode && !_completato)
            ComandoBox.Focus();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        AppEnv.ImeInsetChanged -= OnImeInsetChanged;
        if (_inputPane != null)
        {
            _inputPane.StateChanged -= OnInputPaneStateChanged;
            _inputPane = null;
        }
        ComandoDock.Margin = new Thickness(0);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnInputPaneStateChanged(object? sender, InputPaneStateEventArgs e)
        => ApplicaSpazioTastiera();

    private void OnImeInsetChanged() => Dispatcher.UIThread.Post(ApplicaSpazioTastiera);

    private void ApplicaSpazioTastiera()
    {
        double margineBasso = 0;
        var top = TopLevel.GetTopLevel(this);
        if (AppEnv.ImeInsetPx > 0 && top != null)
        {
            // Pixel fisici → unità di layout (come MainView.ApplicaSafeArea). La parte
            // occupata dalla navigation bar è già riservata dal margine di RootDock:
            // la tolgo, altrimenti sopra la tastiera resterebbe un buco.
            double f = AppEnv.ScalaTouch * top.RenderScaling;
            double px = Math.Max(0, AppEnv.ImeInsetPx - AppEnv.SystemBarInsetsPx.Bottom);
            margineBasso = px / f;
        }
        else if (_inputPane != null && _inputPane.State != InputPaneState.Closed)
        {
            double scala = AppEnv.TouchMode ? AppEnv.ScalaTouch : 1.0;
            margineBasso = _inputPane.OccludedRect.Height / scala;
        }
        ComandoDock.Margin = new Thickness(0, 0, 0, margineBasso);
    }

    // ------------------------------------------------------------------ STATO LIVELLO & COMANDI

    private void InizializzaStatoLivello()
    {
        _repo = GitLabService.StatoIniziale(_livello);
        _comandiEseguiti = 0;
        _completato = false;
        _storicoCompleto.Clear();
        _comandiInseriti.Clear();
        _indiceStoricoCronologia = 0;
        StoricoVisibile.Clear();
        Raise(nameof(HaStorico));

        TitoloCompletamento = string.Empty;
        SuggerimentoSoluzioneTesto = string.Empty;
        ComandoBox.Text = string.Empty;

        GrafoCorrente.Repo = _repo;
        AggiornaVistaStato();
        CorpoScroll.ScrollToHome();
    }

    private void EseguiComandoCorrente()
    {
        if (_completato) return;

        string riga = (ComandoBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(riga))
            return;

        RegistraComandoInserito(riga);

        var cmd = ParserComandiGit.Analizza(riga, out string? erroreSintassi);
        if (cmd == null)
        {
            AggiungiStorico(riga, erroreSintassi ?? Strings.Git_Msg_ComandoVuoto, ok: false);
            ComandoBox.Focus();
            return;
        }

        if (!GitLabService.Ammesso(_livello, riga))
        {
            string msg = MessaggioComandoNonAmmesso(cmd.Forma);
            AggiungiStorico(riga, msg, ok: false);
            ComandoBox.Text = string.Empty;
            ComandoBox.Focus();
            return;
        }

        var esito = _repo.Esegui(riga);
        _comandiEseguiti++;
        AggiungiStorico(riga, esito.Messaggio, esito.Ok);

        ComandoBox.Text = string.Empty;

        if (esito.StatoCambiato)
            GrafoCorrente.Aggiorna();

        AggiornaVistaStato();
        VerificaCompletamento();

        if (!_completato)
            ComandoBox.Focus();
    }

    private string MessaggioComandoNonAmmesso(string forma)
    {
        if (_livello.ComandiAmmessi != null)
        {
            string? formaSuggerita = _livello.ComandiAmmessi
                .FirstOrDefault(f => f.StartsWith(forma + " ", StringComparison.Ordinal));
            if (!string.IsNullOrEmpty(formaSuggerita))
                return string.Format(Strings.Git_Cmd_UsaForma, forma, formaSuggerita);
        }

        int ordineCorrente = OrdineStage(_livello.Stage);
        int? stageSuccessivo = null;

        foreach (var altro in _tutti)
        {
            if (altro == null || altro.ComandiAmmessi == null)
                continue;

            if (!altro.ComandiAmmessi.Contains(forma, StringComparer.Ordinal))
                continue;

            int ordAltro = OrdineStage(altro.Stage);
            if (ordAltro <= ordineCorrente)
                return string.Format(Strings.Git_Cmd_NonDisponibile, forma);

            if (stageSuccessivo == null || ordAltro < stageSuccessivo.Value)
                stageSuccessivo = ordAltro;
        }

        return stageSuccessivo.HasValue
            ? string.Format(Strings.Git_Cmd_StageSuccessivo, forma, stageSuccessivo.Value)
            : string.Format(Strings.Git_Cmd_NonDisponibile, forma);
    }

    private int OrdineStage(string stageId)
    {
        if (!string.IsNullOrWhiteSpace(stageId) && _stageOrdine.TryGetValue(stageId, out int ord))
            return ord;
        if (int.TryParse(stageId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            return parsed;
        return int.MaxValue;
    }

    private void RegistraComandoInserito(string riga)
    {
        if (_comandiInseriti.Count == 0 || !string.Equals(_comandiInseriti[^1], riga, StringComparison.Ordinal))
            _comandiInseriti.Add(riga);
        _indiceStoricoCronologia = _comandiInseriti.Count;
    }

    private void NavigaStorico(int delta)
    {
        if (_comandiInseriti.Count == 0) return;

        int nuovo = Math.Clamp(_indiceStoricoCronologia + delta, 0, _comandiInseriti.Count);
        if (nuovo == _indiceStoricoCronologia) return;

        _indiceStoricoCronologia = nuovo;
        ComandoBox.Text = _indiceStoricoCronologia < _comandiInseriti.Count
            ? _comandiInseriti[_indiceStoricoCronologia]
            : string.Empty;
        ComandoBox.CaretIndex = (ComandoBox.Text ?? string.Empty).Length;
    }

    private void AggiungiStorico(string comando, string risposta, bool ok)
    {
        _storicoCompleto.Add(new StoricoComandoItem
        {
            Comando = comando,
            Risposta = string.IsNullOrWhiteSpace(risposta) ? "OK" : risposta,
            Ok = ok
        });

        StoricoVisibile.Clear();
        int da = Math.Max(0, _storicoCompleto.Count - 2);
        for (int i = da; i < _storicoCompleto.Count; i++)
        {
            var item = _storicoCompleto[i];
            bool ultimo = i == _storicoCompleto.Count - 1;
            StoricoVisibile.Add(new StoricoComandoItem
            {
                Comando = item.Comando,
                Risposta = item.Risposta,
                Ok = item.Ok,
                MaxRighe = ultimo ? 8 : 2
            });
        }

        Raise(nameof(HaStorico));
    }

    private void VerificaCompletamento()
    {
        if (_completato || _livello.Condizioni == null || _livello.Condizioni.Count == 0)
            return;

        if (!_livello.Condizioni.All(c => ValutatoreCondizioni.Vera(_repo, c)))
            return;

        _completato = true;
        TitoloCompletamento = _comandiEseguiti == 1
            ? Strings.Git_Fine_FattoUno
            : string.Format(Strings.Git_Fine_FattoMolti, _comandiEseguiti);

        if (_livello.Soluzione != null && _comandiEseguiti > _livello.Soluzione.Count && _livello.Soluzione.Count > 0)
        {
            SuggerimentoSoluzioneTesto = string.Format(
                Strings.Git_Fine_SiPotevaInM,
                _livello.Soluzione.Count,
                string.Join(" → ", _livello.Soluzione));
        }
        else
        {
            SuggerimentoSoluzioneTesto = string.Empty;
        }

        Raise(nameof(IsCompletato));
        Completato?.Invoke(_livello, _comandiEseguiti);
    }

    // ------------------------------------------------------------------ AGGIORNAMENTO SEZIONI

    private void AggiornaVistaStato()
    {
        AggiornaZone();
        AggiornaCondizioni();
        AggiornaPannelloConflitti();
        AggiornaChip();

        Raise(nameof(MostraBarraZone));
        Raise(nameof(IsCompletato));
    }

    private void AggiornaZone()
    {
        ZoneLavoroVoci.Clear();
        ZoneStagingVoci.Clear();

        var headFiles = _repo.HeadCommit != null && _repo.Commit.TryGetValue(_repo.HeadCommit, out var head)
            ? head.File
            : null;

        var tuttiFile = new SortedSet<string>(StringComparer.Ordinal);
        if (headFiles != null)
        {
            foreach (string k in headFiles.Keys) tuttiFile.Add(k);
        }
        foreach (string k in _repo.Indice.Keys) tuttiFile.Add(k);
        foreach (string k in _repo.Lavoro.Keys) tuttiFile.Add(k);
        foreach (string k in _repo.FileInConflitto.Keys) tuttiFile.Add(k);

        foreach (string f in tuttiFile)
        {
            var stato = _repo.StatoFile(f);
            switch (stato)
            {
                case StatoFileGit.NonTracciato:
                    ZoneLavoroVoci.Add(new ZonaFileItem
                    {
                        Nome = f,
                        Stato = Strings.Git_Zone_StatoNonTracciato
                    });
                    break;

                case StatoFileGit.Modificato:
                    ZoneLavoroVoci.Add(new ZonaFileItem
                    {
                        Nome = f,
                        Stato = _repo.Lavoro.ContainsKey(f)
                            ? Strings.Git_Zone_StatoModificato
                            : Strings.Git_Zone_StatoEliminato
                    });
                    break;

                case StatoFileGit.InStaging:
                    ZoneStagingVoci.Add(new ZonaFileItem
                    {
                        Nome = f,
                        Stato = !_repo.Indice.ContainsKey(f)
                            ? Strings.Git_Zone_StatoEliminato
                            : Strings.Git_Zone_StatoInStaging,
                        EInStaging = true
                    });
                    break;

                case StatoFileGit.ModificatoEInStaging:
                    ZoneLavoroVoci.Add(new ZonaFileItem
                    {
                        Nome = f,
                        Stato = _repo.Lavoro.ContainsKey(f)
                            ? Strings.Git_Zone_StatoModificato
                            : Strings.Git_Zone_StatoEliminato
                    });
                    ZoneStagingVoci.Add(new ZonaFileItem
                    {
                        Nome = f,
                        Stato = !_repo.Indice.ContainsKey(f)
                            ? Strings.Git_Zone_StatoEliminato
                            : Strings.Git_Zone_StatoInStaging,
                        EInStaging = true
                    });
                    break;

                case StatoFileGit.InConflitto:
                    ZoneLavoroVoci.Add(new ZonaFileItem
                    {
                        Nome = f,
                        Stato = Strings.Git_Zone_StatoInConflitto,
                        EConflitto = true
                    });
                    break;
            }
        }

        string headLabel = _repo.HeadStaccato
            ? Strings.Git_Zone_HeadStaccato
            : (_repo.HeadBranch ?? "main");
        string commitLabel = _repo.HeadCommit ?? Strings.Git_Zone_NessunCommit;

        if (headFiles != null && headFiles.Count > 0)
        {
            string conteggioFile = headFiles.Count == 1
                ? Strings.Git_Zone_UnFile
                : string.Format(Strings.Git_Zone_NFile, headFiles.Count);
            ZoneRepoTesto = $"{headLabel} · {commitLabel} · {conteggioFile}";
        }
        else
        {
            ZoneRepoTesto = $"{headLabel} · {commitLabel}";
        }

        ZoneRepoOperazione = _repo.Operazione switch
        {
            OperazioneGit.Merge => Strings.Git_Zone_OperazioneMerge,
            OperazioneGit.Rebase => Strings.Git_Zone_OperazioneRebase,
            OperazioneGit.CherryPick => Strings.Git_Zone_OperazioneCherryPick,
            _ => string.Empty
        };

        Raise(nameof(HaFileLavoro));
        Raise(nameof(HaFileStaging));
    }

    private void AggiornaCondizioni()
    {
        CondizioniVoci.Clear();
        int vere = 0;
        int totali = _livello.Condizioni?.Count ?? 0;

        if (_livello.Condizioni != null)
        {
            foreach (var cond in _livello.Condizioni)
            {
                bool ok = ValutatoreCondizioni.Vera(_repo, cond);
                if (ok) vere++;
                CondizioniVoci.Add(new CondizioneGitItem
                {
                    Testo = ValutatoreCondizioni.Testo(cond),
                    Soddisfatta = ok
                });
            }
        }

        IntestazioneCondizioni = string.Format(Strings.Git_Cond_Intestazione, vere, totali);
    }

    private void AggiornaPannelloConflitti()
    {
        ConflittiFileHost.Children.Clear();
        _griglieConflitto.Clear();

        int numFile = _repo.FileInConflitto.Count;
        BannerConflittoTesto = numFile == 1
            ? Strings.Git_Conflitto_BannerUno
            : string.Format(Strings.Git_Conflitto_BannerMolti, numFile);

        if (Bounds.Width > 0)
            _layoutConflittiStretto = Bounds.Width < 460;

        foreach (var (nomeFile, blocchi) in _repo.FileInConflitto.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            bool haAperti = blocchi.Any(b => b.EConflitto);

            var card = new Border();
            card.Classes.Add("conflittoFileCard");

            var cardBody = new StackPanel();

            var hdr = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                Margin = new Thickness(10, 8)
            };
            var fileNameTxt = new TextBlock
            {
                Text = nomeFile,
                FontFamily = Application.Current != null &&
                    Application.Current.TryFindResource("FontCodice", Application.Current.ActualThemeVariant, out var fVal) &&
                    fVal is FontFamily ff
                    ? ff
                    : FontFamily.Default,
                FontSize = 12.5,
                FontWeight = FontWeight.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            fileNameTxt.Classes.Add("conflittoFileNome");
            Grid.SetColumn(fileNameTxt, 0);
            hdr.Children.Add(fileNameTxt);

            var badge = new Border
            {
                Background = haAperti ? QuizColors.RossoBrush : QuizColors.VerdeBrush,
                Padding = new Thickness(7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = haAperti ? Strings.Git_Conflitto_BadgeAperto : Strings.Git_Conflitto_BadgeRisolto,
                    FontSize = 10,
                    FontWeight = FontWeight.Bold,
                    Foreground = Brushes.Black
                }
            };
            Grid.SetColumn(badge, 1);
            hdr.Children.Add(badge);
            cardBody.Children.Add(hdr);

            for (int idx = 0; idx < blocchi.Count; idx++)
            {
                var blocco = blocchi[idx];
                if (!blocco.EConflitto)
                {
                    if (blocco.Comune == null || blocco.Comune.Count == 0)
                        continue;

                    var comuneTxt = new TextBlock
                    {
                        Text = string.Join(Environment.NewLine, blocco.Comune)
                    };
                    comuneTxt.Classes.Add("conflittoCodice");

                    var comuneBox = new Border { Child = comuneTxt };
                    comuneBox.Classes.Add("conflittoComune");
                    cardBody.Children.Add(comuneBox);
                    continue;
                }

                int indiceBlocco = idx;
                string fileTarget = nomeFile;

                var latoNostro = CreaColonnaConflitto(
                    _repo.EtichettaLatoNostro,
                    blocco.Nostro,
                    "conflittoLatoNostro",
                    () => ApplicaSceltaConflitto(fileTarget, indiceBlocco, SceltaBlocco.Nostro));

                var latoLoro = CreaColonnaConflitto(
                    _repo.EtichettaLatoLoro,
                    blocco.Loro,
                    "conflittoLatoLoro",
                    () => ApplicaSceltaConflitto(fileTarget, indiceBlocco, SceltaBlocco.Loro));

                var gridLati = new Grid();
                gridLati.Children.Add(latoNostro);
                gridLati.Children.Add(latoLoro);
                ApplicaLayoutGrigliaConflitto(gridLati, _layoutConflittiStretto);
                _griglieConflitto.Add(gridLati);

                var unisciBtn = new Button
                {
                    Content = Strings.Git_Conflitto_UnisciEntrambi,
                    Margin = new Thickness(0, 8, 0, 0)
                };
                unisciBtn.Classes.Add("conflittoUnisciBtn");
                unisciBtn.Click += (_, _) => ApplicaSceltaConflitto(fileTarget, indiceBlocco, SceltaBlocco.Entrambi);

                var bloccoWrap = new StackPanel
                {
                    Margin = new Thickness(10, 8),
                    Spacing = 0
                };
                bloccoWrap.Children.Add(gridLati);
                bloccoWrap.Children.Add(unisciBtn);
                cardBody.Children.Add(bloccoWrap);
            }

            card.Child = cardBody;
            ConflittiFileHost.Children.Add(card);
        }

        AggiornaPromemoriaOperazione();
        Raise(nameof(HaConflitti));
        Raise(nameof(MostraPromemoriaOperazione));
    }

    private Border CreaColonnaConflitto(
        string etichetta,
        IReadOnlyList<string>? righe,
        string classeBordo,
        Action alClick)
    {
        var titoloTxt = new TextBlock { Text = etichetta };
        titoloTxt.Classes.Add("conflittoLatoTitolo");

        var codiceTxt = new TextBlock
        {
            Text = righe == null || righe.Count == 0
                ? Strings.Git_Conflitto_Vuoto
                : string.Join(Environment.NewLine, righe)
        };
        codiceTxt.Classes.Add("conflittoCodice");

        var btn = new Button
        {
            Content = Strings.Git_Conflitto_TieniLato,
            Margin = new Thickness(0, 4, 0, 0)
        };
        btn.Classes.Add("conflittoBtn");
        btn.Click += (_, _) => alClick();

        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(titoloTxt);
        stack.Children.Add(codiceTxt);
        stack.Children.Add(btn);

        var border = new Border { Child = stack };
        border.Classes.Add(classeBordo);
        return border;
    }

    private void ApplicaSceltaConflitto(string file, int indiceBlocco, SceltaBlocco scelta)
    {
        if (_completato) return;
        if (!_repo.FileInConflitto.TryGetValue(file, out var blocchi))
            return;

        int numeroAperto = blocchi
            .Take(indiceBlocco + 1)
            .Count(b => b.EConflitto);

        if (!_repo.RisolviBlocco(file, indiceBlocco, scelta))
            return;

        // Coerente col finto comando 'risolvi' usato nelle soluzioni di riferimento del Core:
        // risolvere un blocco via bottone equivale a un comando eseguito.
        _comandiEseguiti++;

        string argScelta = scelta switch
        {
            SceltaBlocco.Nostro => "nostro",
            SceltaBlocco.Loro => "loro",
            _ => "entrambi"
        };
        AggiungiStorico(
            $"risolvi {file} {numeroAperto} {argScelta}",
            string.Format(Strings.Git_Msg_RisolviEseguito, file, numeroAperto),
            ok: true);

        AggiornaVistaStato();
        VerificaCompletamento();
    }

    private void AggiornaPromemoriaOperazione()
    {
        if (_repo.Operazione == OperazioneGit.Nessuna)
        {
            PromemoriaOperazioneTesto = string.Empty;
            return;
        }

        if (_repo.FileInConflitto.Count > 0)
        {
            string targetAdd = _repo.FileInConflitto.Count == 1
                ? _repo.FileInConflitto.Keys.First()
                : ".";

            PromemoriaOperazioneTesto = _repo.Operazione switch
            {
                OperazioneGit.Merge => string.Format(Strings.Git_Conflitto_PassoMerge, targetAdd),
                OperazioneGit.Rebase => string.Format(Strings.Git_Conflitto_PassoRebase, targetAdd),
                OperazioneGit.CherryPick => string.Format(Strings.Git_Conflitto_PassoCherryPick, targetAdd),
                _ => string.Empty
            };
            return;
        }

        PromemoriaOperazioneTesto = _repo.Operazione switch
        {
            OperazioneGit.Merge => Strings.Git_Conflitto_ChiusuraMerge,
            OperazioneGit.Rebase => Strings.Git_Conflitto_ChiusuraRebase,
            OperazioneGit.CherryPick => Strings.Git_Conflitto_ChiusuraCherryPick,
            _ => string.Empty
        };
    }

    private void AggiornaChip()
    {
        Chips.Clear();
        var inseriti = new HashSet<string>(StringComparer.Ordinal);

        void AggiungiChip(ChipComandoItem chip)
        {
            string chiave = $"{(chip.EComando ? "C" : "A")}:{chip.Etichetta}";
            if (inseriti.Add(chiave))
                Chips.Add(chip);
        }

        var ammessi = _livello.ComandiAmmessi ?? new List<string>();
        var setAmmessi = new HashSet<string>(ammessi, StringComparer.Ordinal);

        // 1. Comandi ammessi del livello (prima i comandi, con i finti segnati come tali).
        foreach (string forma in ammessi)
        {
            if (string.IsNullOrWhiteSpace(forma))
                continue;

            bool finto = ComandiFinti.Contains(forma);
            if (finto)
            {
                AggiungiChip(new ChipComandoItem
                {
                    Etichetta = forma,
                    TestoInserimento = $"{forma} ",
                    EComando = true,
                    EFinto = true,
                    Tooltip = Strings.Git_Cmd_ChipFintoTip
                });
                continue;
            }

            if (string.Equals(forma, "commit -m", StringComparison.Ordinal))
            {
                AggiungiChip(new ChipComandoItem
                {
                    Etichetta = "git commit -m",
                    TestoInserimento = "git commit -m \"\"",
                    EComando = true,
                    CursoreFraVirgolette = true
                });
                continue;
            }

            if (string.Equals(forma, "commit --amend", StringComparison.Ordinal))
            {
                AggiungiChip(new ChipComandoItem
                {
                    Etichetta = "git commit --amend",
                    TestoInserimento = "git commit --amend -m \"\"",
                    EComando = true,
                    CursoreFraVirgolette = true
                });
                continue;
            }

            bool senzaArg = ComandiSenzaArgomenti.Contains(forma);
            AggiungiChip(new ChipComandoItem
            {
                Etichetta = $"git {forma}",
                TestoInserimento = senzaArg ? $"git {forma}" : $"git {forma} ",
                EComando = true
            });
        }

        // 2. Branch esistenti (main prima degli altri).
        if (_repo.Branch.ContainsKey("main"))
            AggiungiArgomento("main");
        foreach (string branch in _repo.Branch.Keys.OrderBy(b => b, StringComparer.Ordinal))
        {
            if (!string.Equals(branch, "main", StringComparison.Ordinal))
                AggiungiArgomento(branch);
        }

        // 3. File presenti nelle varie zone.
        var files = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string f in _repo.Lavoro.Keys) files.Add(f);
        foreach (string f in _repo.Indice.Keys) files.Add(f);
        foreach (string f in _repo.FileInConflitto.Keys) files.Add(f);
        if (_repo.HeadCommit != null && _repo.Commit.TryGetValue(_repo.HeadCommit, out var head))
        {
            foreach (string f in head.File.Keys) files.Add(f);
        }
        foreach (string f in files)
            AggiungiArgomento(f);

        if (setAmmessi.Contains("add"))
            AggiungiArgomento(".");

        // 4. Etichette dei commit C quando il livello ammette comandi su commit/riferimenti.
        if (_repo.Commit.Count > 0 && ammessi.Any(f => ComandiConRiferimentoCommit.Contains(f)))
        {
            foreach (var c in _repo.Commit.Values)
                AggiungiArgomento(c.Etichetta);
        }

        // 5. Opzioni e riferimenti pertinenti.
        if (setAmmessi.Contains("log"))
        {
            AggiungiArgomento("--oneline");
            AggiungiArgomento("--all");
        }
        if (setAmmessi.Contains("diff"))
            AggiungiArgomento("--staged");

        if (setAmmessi.Contains("commit --amend"))
        {
            AggiungiChip(new ChipComandoItem
            {
                Etichetta = "-m \"\"",
                TestoInserimento = "-m \"\"",
                EComando = false,
                CursoreFraVirgolette = true
            });
            AggiungiArgomento("--no-edit");
        }

        if (ammessi.Any(f => f.StartsWith("reset", StringComparison.Ordinal)) && _repo.Commit.Count > 0)
        {
            AggiungiArgomento("HEAD~1");
            if (_repo.Commit.Count >= 3)
                AggiungiArgomento("HEAD~2");
        }

        if (setAmmessi.Contains("reflog") && _repo.Reflog.Count > 1)
        {
            int maxRef = Math.Min(3, _repo.Reflog.Count - 1);
            for (int i = 1; i <= maxRef; i++)
                AggiungiArgomento($"HEAD@{{{i}}}");
        }

        if (setAmmessi.Contains("risolvi") && _repo.FileInConflitto.Count > 0)
        {
            AggiungiArgomento("1");
            AggiungiArgomento("nostro");
            AggiungiArgomento("loro");
            AggiungiArgomento("entrambi");
        }

        void AggiungiArgomento(string testo) => AggiungiChip(new ChipComandoItem
        {
            Etichetta = testo,
            TestoInserimento = testo,
            EComando = false
        });
    }

    // ------------------------------------------------------------------ INTERAZIONI

    private void OnComandoBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
            return;

        // Trappola 8: Key.Enter == Key.Return (un solo case).
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                EseguiComandoCorrente();
                break;

            case Key.Up:
                e.Handled = true;
                NavigaStorico(-1);
                break;

            case Key.Down:
                e.Handled = true;
                NavigaStorico(+1);
                break;
        }
    }

    private void OnEseguiClick(object? sender, RoutedEventArgs e)
        => EseguiComandoCorrente();

    private void OnChipClick(object? sender, RoutedEventArgs e)
    {
        if (_completato) return;
        if (sender is not Button { DataContext: ChipComandoItem chip }) return;

        string attuale = ComandoBox.Text ?? string.Empty;
        int caretAttuale = Math.Clamp(ComandoBox.CaretIndex, 0, attuale.Length);

        ComandoBox.Focus();

        int nuovoCaret;
        if (chip.EComando)
        {
            string nuovo = chip.TestoInserimento;
            ComandoBox.Text = nuovo;
            if (chip.CursoreFraVirgolette)
            {
                int idxQ = nuovo.IndexOf("\"\"", StringComparison.Ordinal);
                nuovoCaret = idxQ >= 0 ? idxQ + 1 : nuovo.Length;
            }
            else
            {
                nuovoCaret = nuovo.Length;
            }
        }
        else
        {
            bool serveSpazioPrima = caretAttuale > 0 && !char.IsWhiteSpace(attuale[caretAttuale - 1]) && attuale[caretAttuale - 1] != '"';
            bool serveSpazioDopo = caretAttuale < attuale.Length && !char.IsWhiteSpace(attuale[caretAttuale]) && attuale[caretAttuale] != '"';

            string prefisso = serveSpazioPrima ? " " : string.Empty;
            string suffisso = serveSpazioDopo ? " " : string.Empty;
            string inserimento = $"{prefisso}{chip.TestoInserimento}{suffisso}";

            ComandoBox.Text = attuale.Insert(caretAttuale, inserimento);

            if (chip.CursoreFraVirgolette)
            {
                int idxQ = chip.TestoInserimento.IndexOf("\"\"", StringComparison.Ordinal);
                nuovoCaret = caretAttuale + prefisso.Length + (idxQ >= 0 ? idxQ + 1 : chip.TestoInserimento.Length);
            }
            else
            {
                nuovoCaret = caretAttuale + inserimento.Length;
            }
        }

        ComandoBox.CaretIndex = nuovoCaret;
        ComandoBox.SelectionStart = nuovoCaret;
        ComandoBox.SelectionEnd = nuovoCaret;
    }

    private void OnToggleSpiegazioneClick(object? sender, RoutedEventArgs e)
        => SpiegazioneAperta = !SpiegazioneAperta;

    private void OnToggleCondizioniClick(object? sender, RoutedEventArgs e)
    {
        CondizioniAperte = !CondizioniAperte;
        AggiornaCondizioni();
    }

    private void OnToggleEsempioClick(object? sender, RoutedEventArgs e)
        => MostraEsempio = !MostraEsempio;

    private void OnRicominciaClick(object? sender, RoutedEventArgs e)
    {
        InizializzaStatoLivello();
        if (!AppEnv.TouchMode)
            ComandoBox.Focus();
    }

    private void OnEsciClick(object? sender, RoutedEventArgs e)
        => Uscito?.Invoke();

    private void OnAvantiClick(object? sender, RoutedEventArgs e)
        => AvantiRichiesto?.Invoke(_prossimoLivello);

    // ------------------------------------------------------------------ LAYOUT RESPONSIVE (320 PX)

    private void OnVistaSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        double larghezza = e.NewSize.Width;
        if (larghezza <= 0) return;

        bool zoneStrette = larghezza < 540;
        if (zoneStrette != _layoutZoneStretto)
        {
            _layoutZoneStretto = zoneStrette;
            ApplicaLayoutZone(zoneStrette);
        }

        bool conflittiStretti = larghezza < 460;
        if (conflittiStretti != _layoutConflittiStretto)
        {
            _layoutConflittiStretto = conflittiStretti;
            foreach (var grid in _griglieConflitto)
                ApplicaLayoutGrigliaConflitto(grid, conflittiStretti);
        }
    }

    private void ApplicaLayoutZone(bool stretto)
    {
        if (stretto)
        {
            ZoneGrid.ColumnDefinitions = new ColumnDefinitions("*");
            ZoneGrid.RowDefinitions = new RowDefinitions("Auto,Auto,Auto");

            Grid.SetColumn(ZonaLavoroBorder, 0);
            Grid.SetRow(ZonaLavoroBorder, 0);
            ZonaLavoroBorder.Margin = new Thickness(0, 0, 0, 6);

            Grid.SetColumn(ZonaStagingBorder, 0);
            Grid.SetRow(ZonaStagingBorder, 1);
            ZonaStagingBorder.Margin = new Thickness(0, 0, 0, 6);

            Grid.SetColumn(ZonaRepoBorder, 0);
            Grid.SetRow(ZonaRepoBorder, 2);
            ZonaRepoBorder.Margin = new Thickness(0);
        }
        else
        {
            ZoneGrid.RowDefinitions = new RowDefinitions("Auto");
            ZoneGrid.ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*");

            Grid.SetRow(ZonaLavoroBorder, 0);
            Grid.SetColumn(ZonaLavoroBorder, 0);
            ZonaLavoroBorder.Margin = new Thickness(0);

            Grid.SetRow(ZonaStagingBorder, 0);
            Grid.SetColumn(ZonaStagingBorder, 2);
            ZonaStagingBorder.Margin = new Thickness(0);

            Grid.SetRow(ZonaRepoBorder, 0);
            Grid.SetColumn(ZonaRepoBorder, 4);
            ZonaRepoBorder.Margin = new Thickness(0);
        }
    }

    private static void ApplicaLayoutGrigliaConflitto(Grid grid, bool stretto)
    {
        if (grid.Children.Count < 2) return;
        var latoNostro = grid.Children[0];
        var latoLoro = grid.Children[1];

        if (stretto)
        {
            grid.ColumnDefinitions = new ColumnDefinitions("*");
            grid.RowDefinitions = new RowDefinitions("Auto,8,Auto");
            Grid.SetColumn(latoNostro, 0);
            Grid.SetRow(latoNostro, 0);
            Grid.SetColumn(latoLoro, 0);
            Grid.SetRow(latoLoro, 2);
        }
        else
        {
            grid.RowDefinitions = new RowDefinitions("Auto");
            grid.ColumnDefinitions = new ColumnDefinitions("*,8,*");
            Grid.SetRow(latoNostro, 0);
            Grid.SetColumn(latoNostro, 0);
            Grid.SetRow(latoLoro, 0);
            Grid.SetColumn(latoLoro, 2);
        }
    }

    private void Raise([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>Voce file nella barra delle zone (working directory o staging).</summary>
public sealed class ZonaFileItem
{
    public string Nome { get; init; } = string.Empty;
    public string Stato { get; init; } = string.Empty;
    public bool EConflitto { get; init; }
    public bool EInStaging { get; init; }
}

/// <summary>Voce condizione nella checklist del livello.</summary>
public sealed class CondizioneGitItem
{
    public string Testo { get; init; } = string.Empty;
    public bool Soddisfatta { get; init; }
    public string Simbolo => Soddisfatta ? "✓" : "○";
}

/// <summary>Voce dello storico recente sopra la riga di comando.</summary>
public sealed class StoricoComandoItem
{
    public string Comando { get; init; } = string.Empty;
    public string Risposta { get; init; } = string.Empty;
    public bool Ok { get; init; }
    public int MaxRighe { get; init; } = 8;
    public string ComandoFormattato => $"$ {Comando}";
}

/// <summary>Chip cliccabile per inserire comandi ammessi o argomenti nel campo di testo.</summary>
public sealed class ChipComandoItem
{
    public string Etichetta { get; init; } = string.Empty;
    public string TestoInserimento { get; init; } = string.Empty;
    public bool EComando { get; init; }
    public bool EFinto { get; init; }
    public bool EArgomento => !EComando;
    public bool CursoreFraVirgolette { get; init; }
    public string? Tooltip { get; init; }
}
