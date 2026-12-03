using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Wsa.Quiz.App.Controls;
using Wsa.Quiz.App.State;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;
using Wsa.Quiz.Core.Risorse;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.App.Views;

/// <summary>
/// Schermata di esecuzione di una sessione del Laboratorio di architettura (livelli base, media e alta).
/// Riceve nel costruttore una <see cref="SessioneArchitettura"/> non ancora avviata
/// e la avvia in <c>OnAttachedToVisualTree</c>.
/// </summary>
public partial class LaboratorioArchitetturaView : UserControl, INotifyPropertyChanged
{
    /// <summary>Sollevato quando la sessione termina (regolarmente o per abbandono).</summary>
    public event EventHandler<SessioneArchitettura>? LaboratorioConcluso;

    /// <summary>Sollevato quando la sessione è stata salvata nei sospesi tramite il menu Pausa.</summary>
    public event EventHandler? LaboratorioMessoInPausa;

    public new event PropertyChangedEventHandler? PropertyChanged;

    public SessioneArchitettura Sessione { get; }
    private readonly StorageService? _storage;
    public bool PuoMettereInPausa => _storage != null;

    private bool _avviata;

    private readonly List<string> _percorsoTocchi = new();
    private string? _elementoSelezionato;
    private string? _tipoSelezionato;
    private int? _correzioneSelezionataIndice;
    private int? _indiceEventoSelezionato;
    private readonly Dictionary<string, string> _segniAlta = new(StringComparer.Ordinal);
    private string? _elementoAttivoAlta;

    public ObservableCollection<TipoDifettoItem> TipiDifettoVoci { get; } = new();
    public ObservableCollection<CorrezioneArchItem> CorrezioniArch { get; } = new();
    public ObservableCollection<SegnoArchItem> SegniAggiunti { get; } = new();
    public ObservableCollection<EventoCandidatoItem> EventiCandidati { get; } = new();

    // ------------------------------------------------------------------ PROPRIETA' LEGATE DALLA UI

    public string TitoloScheda => Sessione.SchedaCorrente?.Titolo ?? string.Empty;
    public string ScenarioScheda => Sessione.SchedaCorrente?.Scenario ?? string.Empty;
    public string OperazioneScheda => Sessione.SchedaCorrente?.Operazione ?? string.Empty;

    public string EtichettaSchedaMeta
    {
        get
        {
            string livello = Sessione.LivelloCorrente switch
            {
                LivelliLab.Base => Strings.Lab_Livello_Base,
                LivelliLab.Media => Strings.Lab_Livello_Media,
                LivelliLab.Alta => Strings.Lab_Livello_Alta,
                _ => Sessione.LivelloCorrente
            };
            return $"{Sessione.EtichettaScheda} · {Strings.Lab_Arch_Nome} · {livello}";
        }
    }

    public bool IsPassoPrevedi => Sessione.Passo == PassoArch.Prevedi;
    public bool IsPassoDifetto => Sessione.Passo == PassoArch.TrovaDifetto;
    public bool IsPassoDifettoAlta => IsPassoDifetto && Sessione.IsLivelloAlta;
    public bool IsPassoRompilo => Sessione.Passo == PassoArch.Rompilo;

    public bool SchemaInterattivo => Sessione.Passo switch
    {
        PassoArch.Prevedi => Sessione.InAttesaDiRisposta,
        PassoArch.TrovaDifetto => Sessione.IsLivelloAlta
            ? Sessione.InAttesaDiRisposta
            : Sessione.InAttesaDiRisposta && !Sessione.ElementoTrovato,
        _ => false
    };

    public bool MostraBarraOrdinePrevedi =>
        IsPassoPrevedi && Sessione.IsLivelloAlta && Sessione.InAttesaDiRisposta;

    public bool PuoAnnullareUltimo => _percorsoTocchi.Count > 0;

    public string OrdinePrevediTesto
    {
        get
        {
            if (_percorsoTocchi.Count == 0)
                return Strings.Lab_Arch_NessunElementoToccato;

            var variante = Sessione.VarianteCorrente;
            return string.Join(" → ", _percorsoTocchi
                .Select((id, i) => $"{i + 1}. {SessioneArchitettura.NomeElemento(variante, id)}"));
        }
    }

    public bool MostraPannelloTipo => IsPassoDifetto &&
        ((Sessione.IsLivelloBase && Sessione.ElementoTrovato) ||
         (Sessione.IsLivelloAlta && Sessione.InAttesaDiRisposta && !string.IsNullOrEmpty(_elementoAttivoAlta)));

    public bool MostraPannelloCorrezione => IsPassoDifetto && Sessione.IsLivelloMedia && Sessione.ElementoTrovato;
    public bool HaSegniAlta => SegniAggiunti.Count > 0;

    public bool PuoRimuovereElementoAttivo =>
        Sessione.IsLivelloAlta && Sessione.InAttesaDiRisposta &&
        !string.IsNullOrEmpty(_elementoAttivoAlta) && _segniAlta.ContainsKey(_elementoAttivoAlta);

    public string TitoloPannelloTipo
    {
        get
        {
            if (Sessione.IsLivelloAlta && !string.IsNullOrEmpty(_elementoAttivoAlta))
            {
                string nome = SessioneArchitettura.NomeElemento(Sessione.VarianteCorrente, _elementoAttivoAlta);
                return string.Format(Strings.Lab_Arch_ElementoCheTipo, nome);
            }
            return Strings.Lab_Arch_CheTipoDifetto;
        }
    }

    public string ContatoreSegniAlta
    {
        get
        {
            int attesi = Sessione.VarianteCorrente?.Difetti.Count ?? 0;
            return string.Format(Strings.Lab_Arch_DifettiSegnatiNDiM, _segniAlta.Count, attesi);
        }
    }

    public string SuggerimentoPasso => Sessione.Passo switch
    {
        PassoArch.Prevedi => Sessione.LivelloCorrente switch
        {
            LivelliLab.Base => Strings.Lab_Arch_SuggerimentoPrevediBase,
            LivelliLab.Media => Strings.Lab_Arch_SuggerimentoPrevediMedia,
            _ => Strings.Lab_Arch_SuggerimentoPrevediAlta
        },
        PassoArch.TrovaDifetto => Sessione.IsLivelloAlta
            ? Strings.Lab_Arch_SuggerimentoReview
            : (!Sessione.ElementoTrovato
                ? Strings.Lab_Arch_SuggerimentoTrovaElemento
                : (Sessione.IsLivelloMedia
                    ? Strings.Lab_Arch_SuggerimentoScegliCorrezione
                    : Strings.Lab_Arch_SuggerimentoScegliTipo)),
        PassoArch.Rompilo => Strings.Lab_Arch_SuggerimentoRompilo,
        _ => string.Empty
    };

    public string EtichettaAvanti => Sessione.EUltimoPassoDellaSessione
        ? Strings.Lab_Fine
        : Strings.Lab_Avanti;

    public bool PuoConfermare => Sessione.Passo switch
    {
        PassoArch.Prevedi => Sessione.IsLivelloBase
            ? _percorsoTocchi.Count == 1
            : _percorsoTocchi.Count > 0,
        PassoArch.TrovaDifetto => Sessione.IsLivelloAlta
            ? _segniAlta.Count > 0
            : (!Sessione.ElementoTrovato
                ? !string.IsNullOrEmpty(_elementoSelezionato)
                : (Sessione.IsLivelloMedia
                    ? _correzioneSelezionataIndice.HasValue
                    : !string.IsNullOrEmpty(_tipoSelezionato))),
        PassoArch.Rompilo => _indiceEventoSelezionato.HasValue,
        _ => false
    };

    private string _feedbackTitolo = string.Empty;
    public string FeedbackTitolo
    {
        get => _feedbackTitolo;
        private set { if (_feedbackTitolo != value) { _feedbackTitolo = value; Raise(); } }
    }

    private string _feedbackDettaglio = string.Empty;
    public string FeedbackDettaglio
    {
        get => _feedbackDettaglio;
        private set { if (_feedbackDettaglio != value) { _feedbackDettaglio = value; Raise(); } }
    }

    private string _percorsoAttesoTesto = string.Empty;
    public string PercorsoAttesoTesto
    {
        get => _percorsoAttesoTesto;
        private set
        {
            if (_percorsoAttesoTesto != value)
            {
                _percorsoAttesoTesto = value;
                Raise();
                Raise(nameof(MostraPercorsoAtteso));
            }
        }
    }

    public bool MostraPercorsoAtteso => !string.IsNullOrEmpty(_percorsoAttesoTesto);

    public IBrush BarraPasso0Brush => ColoreBarraPasso(PassoArch.Prevedi);
    public IBrush BarraPasso1Brush => ColoreBarraPasso(PassoArch.TrovaDifetto);
    public IBrush BarraPasso2Brush => ColoreBarraPasso(PassoArch.Rompilo);

    // ------------------------------------------------------------------ COSTRUZIONE

    public LaboratorioArchitetturaView(SessioneArchitettura sessione, StorageService? storage = null)
    {
        InitializeComponent();

        _storage = storage;
        Sessione = sessione;
        DataContext = this;

        Sessione.PropertyChanged += OnSessionePropertyChanged;
        Sessione.Concluso += OnSessioneConclusa;
        QuizColors.CollegaCambioTema(this, AggiornaColoriTema);

        PreparaPassoCorrente();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!_avviata)
        {
            _avviata = true;
            Sessione.Avvia();
        }
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.None)
        {
            switch (e.Key)
            {
                case Key.Escape:
                    e.Handled = true;
                    if (_storage != null)
                        OnPausaClick(null, new RoutedEventArgs());
                    else
                        OnEsciClick(null, new RoutedEventArgs());
                    return;

                case Key.Enter:
                    if (Sessione.InAttesaDiAvanti)
                    {
                        e.Handled = true;
                        OnAvantiClick(null, new RoutedEventArgs());
                        return;
                    }
                    if (Sessione.InAttesaDiRisposta && PuoConfermare)
                    {
                        e.Handled = true;
                        OnConfermaClick(null, new RoutedEventArgs());
                        return;
                    }
                    break;
            }
        }
        base.OnKeyDown(e);
    }

    // ------------------------------------------------------------------ SINCRONIZZAZIONE CON SESSIONE

    private void OnSessionePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SessioneArchitettura.IndiceScheda):
            case nameof(SessioneArchitettura.SchedaCorrente):
            case nameof(SessioneArchitettura.VarianteCorrente):
                PreparaPassoCorrente();
                NotificaTestata();
                CorpoScroll.ScrollToHome();
                break;

            case nameof(SessioneArchitettura.Passo):
                PreparaPassoCorrente();
                NotificaPassi();
                break;

            case nameof(SessioneArchitettura.ElementoTrovato):
                Raise(nameof(SchemaInterattivo));
                Raise(nameof(SuggerimentoPasso));
                Raise(nameof(MostraPannelloTipo));
                Raise(nameof(MostraPannelloCorrezione));
                Raise(nameof(PuoConfermare));
                break;

            case nameof(SessioneArchitettura.InAttesaDiAvanti):
                NotificaPassi();
                Raise(nameof(PuoConfermare));
                break;
        }
    }

    private static List<T> Mescola<T>(IEnumerable<T> sorgente)
    {
        var lista = sorgente.ToList();
        for (int i = lista.Count - 1; i > 0; i--)
        {
            int j = Random.Shared.Next(i + 1);
            (lista[i], lista[j]) = (lista[j], lista[i]);
        }
        return lista;
    }

    private void PreparaPassoCorrente()
    {
        var variante = Sessione.VarianteCorrente;
        if (variante == null) return;

        _percorsoTocchi.Clear();
        _elementoSelezionato = null;
        _tipoSelezionato = null;
        _correzioneSelezionataIndice = null;
        _indiceEventoSelezionato = null;
        _segniAlta.Clear();
        _elementoAttivoAlta = null;
        SegniAggiunti.Clear();
        FeedbackTitolo = string.Empty;
        FeedbackDettaglio = string.Empty;
        PercorsoAttesoTesto = string.Empty;

        Schema.AzzeraStati();
        Schema.NascondiNumeri();

        if (Sessione.Passo == PassoArch.TrovaDifetto)
        {
            TipiDifettoVoci.Clear();
            CorrezioniArch.Clear();

            if (Sessione.IsLivelloMedia)
            {
                var difetto = variante.Difetti.FirstOrDefault();
                if (difetto != null)
                {
                    var opzioni = Mescola(difetto.Correzioni.Select((c, i) => (Indice: i, c.Testo)));
                    foreach (var op in opzioni)
                        CorrezioniArch.Add(new CorrezioneArchItem(op.Indice, op.Testo));
                }
            }
            else
            {
                foreach (var id in TipiDifettoArch.Tutti)
                    TipiDifettoVoci.Add(new TipoDifettoItem(id, TipiDifettoArch.Etichetta(id)));
            }
        }
        else if (Sessione.Passo == PassoArch.Rompilo)
        {
            EventiCandidati.Clear();
            for (int i = 0; i < variante.Eventi.Count; i++)
            {
                var ev = variante.Eventi[i];
                EventiCandidati.Add(new EventoCandidatoItem(i, ev.Testo, ev.Esito, ev.Espone));
            }
        }

        Raise(nameof(PuoConfermare));
        NotificaTestata();
        NotificaPassi();
    }

    // ------------------------------------------------------------------ INTERAZIONI

    private void OnElementoToccato(object? sender, string elementoId)
    {
        var variante = Sessione.VarianteCorrente;
        if (variante == null || !Sessione.InAttesaDiRisposta) return;

        if (Sessione.Passo == PassoArch.Prevedi)
        {
            // Al passo 1 si toccano i componenti dello schema, non i collegamenti.
            if (!variante.Componenti.Any(c => string.Equals(c.Id, elementoId, StringComparison.Ordinal)))
                return;

            if (Sessione.IsLivelloBase)
            {
                _percorsoTocchi.Clear();
                _percorsoTocchi.Add(elementoId);
                Schema.AzzeraStati();
                Schema.ImpostaStato(elementoId, StatoElementoArch.Selezionato);
            }
            else if (Sessione.IsLivelloMedia)
            {
                int idx = _percorsoTocchi.FindIndex(id => string.Equals(id, elementoId, StringComparison.Ordinal));
                if (idx >= 0)
                {
                    _percorsoTocchi.RemoveAt(idx);
                    Schema.ImpostaStato(elementoId, StatoElementoArch.Normale);
                }
                else
                {
                    _percorsoTocchi.Add(elementoId);
                    Schema.ImpostaStato(elementoId, StatoElementoArch.Selezionato);
                }
            }
            else
            {
                _percorsoTocchi.Add(elementoId);
                Schema.ImpostaStato(elementoId, StatoElementoArch.Selezionato);
                Schema.MostraNumeri(_percorsoTocchi);
            }

            AggiornaOrdinePrevedi();
            Raise(nameof(PuoConfermare));
            Focus();
            return;
        }

        if (Sessione.Passo == PassoArch.TrovaDifetto)
        {
            if (Sessione.IsLivelloAlta)
            {
                SelezionaElementoAlta(elementoId);
                Focus();
                return;
            }

            if (Sessione.ElementoTrovato) return;
            if (string.Equals(Sessione.PrimoElementoErrato, elementoId, StringComparison.Ordinal)) return;

            _elementoSelezionato = elementoId;
            Schema.AzzeraStati();
            if (!string.IsNullOrEmpty(Sessione.PrimoElementoErrato))
                Schema.ImpostaStato(Sessione.PrimoElementoErrato, StatoElementoArch.Sbagliato);
            Schema.ImpostaStato(elementoId, StatoElementoArch.Selezionato);

            Raise(nameof(PuoConfermare));
            Focus();
        }
    }

    private void OnAnnullaUltimoClick(object? sender, RoutedEventArgs e)
    {
        if (Sessione.Passo != PassoArch.Prevedi || !Sessione.IsLivelloAlta || !Sessione.InAttesaDiRisposta) return;
        if (_percorsoTocchi.Count == 0) return;

        string rimosso = _percorsoTocchi[^1];
        _percorsoTocchi.RemoveAt(_percorsoTocchi.Count - 1);

        if (!_percorsoTocchi.Contains(rimosso, StringComparer.Ordinal))
            Schema.ImpostaStato(rimosso, StatoElementoArch.Normale);

        if (_percorsoTocchi.Count == 0)
            Schema.NascondiNumeri();
        else
            Schema.MostraNumeri(_percorsoTocchi);

        AggiornaOrdinePrevedi();
        Raise(nameof(PuoConfermare));
        Focus();
    }

    private void OnTipoDifettoClick(object? sender, RoutedEventArgs e)
    {
        if (Sessione.Passo != PassoArch.TrovaDifetto || !Sessione.InAttesaDiRisposta) return;
        if (sender is not Button { DataContext: TipoDifettoItem item }) return;

        if (Sessione.IsLivelloAlta)
        {
            if (string.IsNullOrEmpty(_elementoAttivoAlta)) return;
            string elId = _elementoAttivoAlta;
            _segniAlta[elId] = item.Id;

            foreach (var t in TipiDifettoVoci)
                t.IsSelected = string.Equals(t.Id, item.Id, StringComparison.Ordinal);

            AggiornaStatiSchemaAlta();
            RicostruisciSegniAggiunti();
            NotificaStatoAlta();
            Raise(nameof(PuoConfermare));
            Focus();
            return;
        }

        if (!Sessione.ElementoTrovato) return;

        _tipoSelezionato = item.Id;
        foreach (var t in TipiDifettoVoci)
            t.IsSelected = string.Equals(t.Id, item.Id, StringComparison.Ordinal);

        Raise(nameof(PuoConfermare));
        Focus();
    }

    private void OnSegnoArchClick(object? sender, RoutedEventArgs e)
    {
        if (Sessione.Passo != PassoArch.TrovaDifetto || !Sessione.IsLivelloAlta || !Sessione.InAttesaDiRisposta) return;
        if (sender is not Button { DataContext: SegnoArchItem item }) return;

        SelezionaElementoAlta(item.ElementoId);
        Focus();
    }

    private void OnRimuoviSegnoClick(object? sender, RoutedEventArgs e)
    {
        if (Sessione.Passo != PassoArch.TrovaDifetto || !Sessione.IsLivelloAlta || !Sessione.InAttesaDiRisposta) return;
        if (sender is not Button { DataContext: SegnoArchItem item }) return;

        RimuoviSegnoAlta(item.ElementoId);
        Focus();
    }

    private void OnRimuoviSegnoAttivoClick(object? sender, RoutedEventArgs e)
    {
        if (Sessione.Passo != PassoArch.TrovaDifetto || !Sessione.IsLivelloAlta || !Sessione.InAttesaDiRisposta) return;
        if (string.IsNullOrEmpty(_elementoAttivoAlta)) return;

        RimuoviSegnoAlta(_elementoAttivoAlta);
        Focus();
    }

    private void SelezionaElementoAlta(string elementoId)
    {
        _elementoAttivoAlta = elementoId;
        _segniAlta.TryGetValue(elementoId, out var tipoEsistente);

        AggiornaStatiSchemaAlta();

        foreach (var t in TipiDifettoVoci)
            t.IsSelected = string.Equals(t.Id, tipoEsistente, StringComparison.Ordinal);

        foreach (var s in SegniAggiunti)
            s.IsAttiva = string.Equals(s.ElementoId, elementoId, StringComparison.Ordinal);

        NotificaStatoAlta();
    }

    private void RimuoviSegnoAlta(string elementoId)
    {
        if (!_segniAlta.Remove(elementoId)) return;

        if (string.Equals(_elementoAttivoAlta, elementoId, StringComparison.Ordinal))
        {
            foreach (var t in TipiDifettoVoci)
                t.IsSelected = false;
        }

        AggiornaStatiSchemaAlta();
        RicostruisciSegniAggiunti();
        NotificaStatoAlta();
        Raise(nameof(PuoConfermare));
    }

    private void AggiornaStatiSchemaAlta()
    {
        Schema.AzzeraStati();
        foreach (var id in _segniAlta.Keys)
            Schema.ImpostaStato(id, StatoElementoArch.Segnato);

        if (!string.IsNullOrEmpty(_elementoAttivoAlta))
            Schema.ImpostaStato(_elementoAttivoAlta, StatoElementoArch.Selezionato);
    }

    private void RicostruisciSegniAggiunti()
    {
        SegniAggiunti.Clear();
        var variante = Sessione.VarianteCorrente;
        foreach (var kv in _segniAlta.OrderBy(x => OrdineElemento(variante, x.Key)))
        {
            string nome = SessioneArchitettura.NomeElemento(variante, kv.Key);
            string etichetta = $"{nome} · {TipiDifettoArch.Etichetta(kv.Value)}";
            SegniAggiunti.Add(new SegnoArchItem(kv.Key, kv.Value, etichetta)
            {
                IsAttiva = string.Equals(_elementoAttivoAlta, kv.Key, StringComparison.Ordinal)
            });
        }
    }

    private static (int Gruppo, int Indice) OrdineElemento(VarianteArch? variante, string id)
    {
        if (variante != null)
        {
            int ic = variante.Componenti.FindIndex(c => string.Equals(c.Id, id, StringComparison.Ordinal));
            if (ic >= 0) return (0, ic);

            int ik = variante.Collegamenti.FindIndex(k => string.Equals(k.Id, id, StringComparison.Ordinal));
            if (ik >= 0) return (1, ik);
        }
        return (2, 0);
    }

    private void NotificaStatoAlta()
    {
        Raise(nameof(MostraPannelloTipo));
        Raise(nameof(TitoloPannelloTipo));
        Raise(nameof(PuoRimuovereElementoAttivo));
        Raise(nameof(ContatoreSegniAlta));
        Raise(nameof(HaSegniAlta));
    }

    private void OnCorrezioneArchClick(object? sender, RoutedEventArgs e)
    {
        if (Sessione.Passo != PassoArch.TrovaDifetto || !Sessione.InAttesaDiRisposta || !Sessione.ElementoTrovato) return;
        if (sender is not Button { DataContext: CorrezioneArchItem item }) return;

        _correzioneSelezionataIndice = item.IndiceOriginale;
        foreach (var c in CorrezioniArch)
            c.IsSelected = c.IndiceOriginale == item.IndiceOriginale;

        Raise(nameof(PuoConfermare));
        Focus();
    }

    private void OnEventoCandidatoClick(object? sender, RoutedEventArgs e)
    {
        if (Sessione.Passo != PassoArch.Rompilo || !Sessione.InAttesaDiRisposta) return;
        if (sender is not Button { DataContext: EventoCandidatoItem item }) return;

        _indiceEventoSelezionato = item.Indice;
        foreach (var ev in EventiCandidati)
            ev.IsSelected = ev.Indice == item.Indice;

        Raise(nameof(PuoConfermare));
        Focus();
    }

    private void OnConfermaClick(object? sender, RoutedEventArgs e)
    {
        var variante = Sessione.VarianteCorrente;
        if (variante == null || !PuoConfermare || !Sessione.InAttesaDiRisposta) return;

        switch (Sessione.Passo)
        {
            case PassoArch.Prevedi:
            {
                Sessione.RispondiPercorso(_percorsoTocchi);
                IlluminaPercorsoCorretto(variante);

                if (Sessione.UltimoEsitoCorretto)
                {
                    PercorsoAttesoTesto = string.Empty;
                }
                else if (Sessione.IsLivelloBase)
                {
                    string? bersaglio = variante.Percorso.FirstOrDefault(id =>
                        ArchitetturaService.PercorsoCorretto(variante, LivelliLab.Base, new[] { id }));
                    PercorsoAttesoTesto = bersaglio != null
                        ? SessioneArchitettura.NomeElemento(variante, bersaglio)
                        : string.Empty;
                }
                else
                {
                    string sep = Sessione.IsLivelloAlta ? " → " : ", ";
                    PercorsoAttesoTesto = string.Join(sep, variante.Percorso
                        .Select(id => SessioneArchitettura.NomeElemento(variante, id)));
                }

                FeedbackTitolo = Sessione.UltimoEsitoCorretto
                    ? Strings.Lab_Arch_PrevediGiusto
                    : Strings.Lab_Arch_PrevediSbagliato;
                FeedbackDettaglio = variante.SpiegazionePercorso;
                break;
            }

            case PassoArch.TrovaDifetto:
            {
                if (Sessione.IsLivelloAlta)
                {
                    Sessione.RispondiDifettoReview(_segniAlta);

                    Schema.AzzeraStati();
                    var elementiDifetti = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var d in variante.Difetti)
                    {
                        foreach (var el in d.Elementi)
                        {
                            elementiDifetti.Add(el);
                            Schema.ImpostaStato(el, StatoElementoArch.Giusto);
                        }
                    }
                    foreach (var id in _segniAlta.Keys)
                    {
                        if (!elementiDifetti.Contains(id))
                            Schema.ImpostaStato(id, StatoElementoArch.Sbagliato);
                    }

                    foreach (var s in SegniAggiunti)
                    {
                        s.Interattivo = false;
                        s.PuoRimuovere = false;
                        s.IsAttiva = false;

                        var dif = ArchitetturaService.DifettoDi(variante, s.ElementoId);
                        if (dif != null)
                        {
                            if (string.Equals(s.Tipo, dif.Tipo, StringComparison.Ordinal))
                                s.IsCorretta = true;
                            else
                                s.IsParziale = true;
                        }
                        else
                        {
                            s.IsSbagliata = true;
                        }
                    }

                    foreach (var t in TipiDifettoVoci)
                        t.Interattivo = false;

                    NotificaStatoAlta();
                    FeedbackTitolo = Sessione.UltimoEsitoCorretto
                        ? (Sessione.UltimoSecondoTentativo ? Strings.Lab_ReviewParziale : Strings.Quiz_Corretto)
                        : Strings.Quiz_Sbagliato;
                    FeedbackDettaglio = Sessione.SpiegazioneCorrente;
                    break;
                }

                var difetto = variante.Difetti.FirstOrDefault();

                if (!Sessione.ElementoTrovato)
                {
                    string elementoScelto = _elementoSelezionato!;
                    Sessione.TentaElementoDifetto(elementoScelto);

                    if (Sessione.ElementoTrovato)
                    {
                        Schema.AzzeraStati();
                        if (!string.IsNullOrEmpty(Sessione.PrimoElementoErrato))
                            Schema.ImpostaStato(Sessione.PrimoElementoErrato, StatoElementoArch.Sbagliato);
                        Schema.ImpostaStato(elementoScelto, StatoElementoArch.Giusto);
                        NotificaPassi();
                        Raise(nameof(PuoConfermare));
                    }
                    else if (Sessione.InAttesaDiAvanti)
                    {
                        Schema.AzzeraStati();
                        if (!string.IsNullOrEmpty(Sessione.PrimoElementoErrato))
                            Schema.ImpostaStato(Sessione.PrimoElementoErrato, StatoElementoArch.Sbagliato);
                        Schema.ImpostaStato(elementoScelto, StatoElementoArch.Sbagliato);
                        if (difetto != null)
                        {
                            foreach (var el in difetto.Elementi)
                                Schema.ImpostaStato(el, StatoElementoArch.Giusto);
                        }
                        FeedbackTitolo = Strings.Quiz_Sbagliato;
                        FeedbackDettaglio = difetto?.Spiegazione ?? string.Empty;
                    }
                    else
                    {
                        _elementoSelezionato = null;
                        Schema.AzzeraStati();
                        Schema.ImpostaStato(elementoScelto, StatoElementoArch.Sbagliato);
                        Raise(nameof(PuoConfermare));
                    }
                    break;
                }

                string elementoConfermato = Sessione.ElementoConfermato ?? _elementoSelezionato!;
                if (Sessione.IsLivelloMedia)
                {
                    int indiceScelto = _correzioneSelezionataIndice!.Value;
                    Sessione.RispondiDifettoCorrezione(elementoConfermato, indiceScelto);

                    foreach (var c in CorrezioniArch)
                    {
                        c.Interattivo = false;
                        c.IsSelected = false;
                        bool giusta = difetto != null
                            && c.IndiceOriginale >= 0
                            && c.IndiceOriginale < difetto.Correzioni.Count
                            && difetto.Correzioni[c.IndiceOriginale].Giusta;
                        if (giusta)
                            c.IsCorretta = true;
                        else if (c.IndiceOriginale == indiceScelto)
                            c.IsSbagliata = true;
                    }
                }
                else
                {
                    string tipoScelto = _tipoSelezionato!;
                    Sessione.RispondiDifettoTipo(elementoConfermato, tipoScelto);

                    foreach (var t in TipiDifettoVoci)
                    {
                        t.Interattivo = false;
                        t.IsSelected = false;
                        if (difetto != null && string.Equals(t.Id, difetto.Tipo, StringComparison.Ordinal))
                            t.IsCorretta = true;
                        else if (string.Equals(t.Id, tipoScelto, StringComparison.Ordinal))
                            t.IsSbagliata = true;
                    }
                }

                if (difetto != null)
                {
                    foreach (var el in difetto.Elementi)
                        Schema.ImpostaStato(el, StatoElementoArch.Giusto);
                }

                FeedbackTitolo = Sessione.UltimoEsitoCorretto
                    ? (Sessione.UltimoSecondoTentativo ? Strings.Quiz_MezzoCorretto : Strings.Quiz_Corretto)
                    : Strings.Quiz_Sbagliato;
                FeedbackDettaglio = difetto?.Spiegazione ?? string.Empty;
                break;
            }

            case PassoArch.Rompilo:
            {
                int indiceScelto = _indiceEventoSelezionato!.Value;
                Sessione.RispondiEvento(indiceScelto);

                foreach (var ev in EventiCandidati)
                {
                    ev.Interattivo = false;
                    ev.IsSelected = false;
                    ev.MostraDettaglioEsito = true;
                    if (ev.Espone)
                        ev.IsCorretta = true;
                    else if (ev.Indice == indiceScelto)
                        ev.IsSbagliata = true;
                }

                FeedbackTitolo = Sessione.UltimoEsitoCorretto ? Strings.Quiz_Corretto : Strings.Quiz_Sbagliato;
                FeedbackDettaglio = Sessione.SpiegazioneCorrente;
                break;
            }
        }

        Focus();
    }

    private void IlluminaPercorsoCorretto(VarianteArch variante)
    {
        Schema.AzzeraStati();

        if (Sessione.IsLivelloBase)
        {
            string? bersaglio = variante.Percorso.FirstOrDefault(id =>
                ArchitetturaService.PercorsoCorretto(variante, LivelliLab.Base, new[] { id }));

            if (!Sessione.UltimoEsitoCorretto && _percorsoTocchi.Count > 0)
                Schema.ImpostaStato(_percorsoTocchi[0], StatoElementoArch.Sbagliato);
            if (!string.IsNullOrEmpty(bersaglio))
                Schema.ImpostaStato(bersaglio, StatoElementoArch.Giusto);
            return;
        }

        var attesi = new HashSet<string>(variante.Percorso, StringComparer.Ordinal);
        foreach (var id in _percorsoTocchi)
        {
            if (!attesi.Contains(id))
                Schema.ImpostaStato(id, StatoElementoArch.Sbagliato);
        }

        for (int i = 0; i < variante.Percorso.Count - 1; i++)
        {
            string da = variante.Percorso[i];
            string a = variante.Percorso[i + 1];
            foreach (var link in variante.Collegamenti)
            {
                if (string.Equals(link.Da, da, StringComparison.Ordinal) &&
                    string.Equals(link.A, a, StringComparison.Ordinal))
                {
                    Schema.ImpostaStato(link.Id, StatoElementoArch.Giusto);
                }
            }
        }

        foreach (var id in variante.Percorso)
            Schema.ImpostaStato(id, StatoElementoArch.Giusto);

        if (Sessione.IsLivelloAlta && !Sessione.UltimoEsitoCorretto)
            Schema.MostraNumeri(variante.Percorso);
    }

    private void OnAvantiClick(object? sender, RoutedEventArgs e)
    {
        Sessione.Avanti();
        Focus();
    }

    private async void OnEsciClick(object? sender, RoutedEventArgs e)
    {
        try { await ChiediUscitaAsync(); }
        catch (Exception) { /* best effort */ }
    }

    private async Task ChiediUscitaAsync()
    {
        Sessione.SospendiCronometro();
        var dialog = new ConfermaDialog(
            Strings.Lab_Esci,
            Strings.Lab_EsciTitolo,
            Strings.Lab_EsciDettaglio,
            Strings.Lab_Esci,
            "danger");
        await dialog.ShowOverlayAsync(this);
        Focus();

        if (dialog.Confermato)
            Sessione.Abbandona();
        else
            Sessione.RiprendiCronometro();
    }

    private async void OnPausaClick(object? sender, RoutedEventArgs e)
    {
        try { await ApriMenuPausaAsync(); }
        catch (Exception) { /* best effort */ }
    }

    private async Task ApriMenuPausaAsync()
    {
        if (_storage == null) return;

        Sessione.SospendiCronometro();

        var dialog = new PausaDialog(Strings.Lab_PausaTitolo, Strings.Lab_PausaSpiegazione);
        await dialog.ShowOverlayAsync(this);
        Focus();

        switch (dialog.Risultato)
        {
            case PausaDialogResult.Abbandona:
                Sessione.Abbandona();
                return;

            case PausaDialogResult.Salva:
                try
                {
                    var pausa = Sessione.CreaPausa();
                    _storage.SalvaPausaLab(pausa);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"SalvaPausaLab failed: {ex}");
                    Sessione.RiprendiCronometro();
                    return;
                }
                LaboratorioMessoInPausa?.Invoke(this, EventArgs.Empty);
                return;

            default:
                Sessione.RiprendiCronometro();
                return;
        }
    }

    private void OnSessioneConclusa(object? sender, EventArgs e)
    {
        LaboratorioConcluso?.Invoke(this, Sessione);
    }

    // ------------------------------------------------------------------ COLORI & NOTIFICHE

    private IBrush ColoreBarraPasso(PassoArch passo)
    {
        if (Sessione.Passo == PassoArch.Concluso || (int)Sessione.Passo > (int)passo)
            return RisorsaBrush("VerdeBrush", QuizColors.VerdeBrush);
        if (Sessione.Passo == passo)
            return RisorsaBrush("AccentoBrush", QuizColors.VerdeBrush);
        return RisorsaBrush("RigaDebole", QuizColors.NeutroBrush);
    }

    private static IBrush RisorsaBrush(string chiave, IBrush fallback)
    {
        if (Application.Current != null &&
            Application.Current.TryFindResource(chiave, Application.Current.ActualThemeVariant, out var val) &&
            val is IBrush b)
        {
            return b;
        }
        return fallback;
    }

    private void AggiornaColoriTema()
    {
        Raise(nameof(BarraPasso0Brush));
        Raise(nameof(BarraPasso1Brush));
        Raise(nameof(BarraPasso2Brush));
    }

    private void AggiornaOrdinePrevedi()
    {
        Raise(nameof(OrdinePrevediTesto));
        Raise(nameof(PuoAnnullareUltimo));
    }

    private void NotificaTestata()
    {
        Raise(nameof(TitoloScheda));
        Raise(nameof(ScenarioScheda));
        Raise(nameof(OperazioneScheda));
        Raise(nameof(EtichettaSchedaMeta));
    }

    private void NotificaPassi()
    {
        Raise(nameof(IsPassoPrevedi));
        Raise(nameof(IsPassoDifetto));
        Raise(nameof(IsPassoDifettoAlta));
        Raise(nameof(IsPassoRompilo));
        Raise(nameof(SchemaInterattivo));
        Raise(nameof(MostraBarraOrdinePrevedi));
        AggiornaOrdinePrevedi();
        Raise(nameof(SuggerimentoPasso));
        Raise(nameof(MostraPannelloTipo));
        Raise(nameof(TitoloPannelloTipo));
        Raise(nameof(PuoRimuovereElementoAttivo));
        Raise(nameof(ContatoreSegniAlta));
        Raise(nameof(HaSegniAlta));
        Raise(nameof(MostraPannelloCorrezione));
        Raise(nameof(EtichettaAvanti));
        Raise(nameof(BarraPasso0Brush));
        Raise(nameof(BarraPasso1Brush));
        Raise(nameof(BarraPasso2Brush));
    }

    private void Raise([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
