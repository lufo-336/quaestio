using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Wsa.Quiz.Core.Models;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;
using Wsa.Quiz.Core.Risorse;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.App.State;

/// <summary>
/// Passaggi sequenziali attraversati su ogni scheda del Laboratorio di architettura.
/// </summary>
public enum PassoArch
{
    Prevedi,
    TrovaDifetto,
    Rompilo,
    Concluso
}

/// <summary>
/// Macchina a stati di una sessione del Laboratorio di architettura (livelli base, media e alta).
/// Eredita <see cref="ObservableObject"/> ed espone stato e metodi di risposta per la <c>LaboratorioArchitetturaView</c>.
/// Al termine o all'abbandono produce un <see cref="RisultatoQuiz"/> compatibile con Cronologia,
/// Statistiche e Riepilogo.
/// </summary>
public class SessioneArchitettura : ObservableObject
{
    private readonly List<(SchedaArch Scheda, VarianteArch Variante)> _coppie;
    private readonly Stopwatch _cron = new();
    private bool _avviata;
    private bool _elementoAlSecondoTentativo;

    private string _sessioneId = Guid.NewGuid().ToString("N");
    private bool _avviataDaRipresa;
    private TimeSpan _offsetCronometro = TimeSpan.Zero;
    private int _indiceIniziale;
    private int _dettagliSchedeConcluse;

    /// <summary>
    /// Id della pausa da cui questa sessione è stata ripresa, oppure <c>null</c>
    /// se avviata da zero. Usato da <c>MainView</c> per eliminare la pausa originale
    /// al termine o all'abbandono della sessione.
    /// </summary>
    public string? IdSessionePausa => _avviataDaRipresa ? _sessioneId : null;

    public string Livello { get; }
    public string MateriaNome => ArchitetturaService.MateriaNome;

    /// <summary>Livello effettivo della scheda corrente (o della sessione se non caricata).</summary>
    public string LivelloCorrente => _schedaCorrente?.Livello ?? Livello;
    public bool IsLivelloBase => string.Equals(LivelloCorrente, LivelliLab.Base, StringComparison.OrdinalIgnoreCase);
    public bool IsLivelloMedia => string.Equals(LivelloCorrente, LivelliLab.Media, StringComparison.OrdinalIgnoreCase);
    public bool IsLivelloAlta => string.Equals(LivelloCorrente, LivelliLab.Alta, StringComparison.OrdinalIgnoreCase);

    /// <summary>Risultato della sessione, compilato passo per passo e finalizzato alla chiusura.</summary>
    public RisultatoQuiz Risultato { get; } = new();

    /// <summary>Restituisce il <see cref="RisultatoQuiz"/> compilato dalla sessione.</summary>
    public RisultatoQuiz CreaRisultato() => Risultato;

    public bool Abbandonato { get; private set; }

    /// <summary>Sollevato quando la sessione termina (regolarmente o per abbandono).</summary>
    public event EventHandler? Concluso;

    // ------------------------------------------------------------------ STATO OBSERVABLE

    private SchedaArch? _schedaCorrente;
    public SchedaArch? SchedaCorrente
    {
        get => _schedaCorrente;
        private set
        {
            if (SetField(ref _schedaCorrente, value))
            {
                RaisePropertyChanged(nameof(LivelloCorrente));
                RaisePropertyChanged(nameof(IsLivelloBase));
                RaisePropertyChanged(nameof(IsLivelloMedia));
                RaisePropertyChanged(nameof(IsLivelloAlta));
            }
        }
    }

    private VarianteArch? _varianteCorrente;
    public VarianteArch? VarianteCorrente
    {
        get => _varianteCorrente;
        private set => SetField(ref _varianteCorrente, value);
    }

    private int _indiceScheda;
    /// <summary>Indice 0-based della scheda corrente.</summary>
    public int IndiceScheda
    {
        get => _indiceScheda;
        private set
        {
            if (SetField(ref _indiceScheda, value))
            {
                RaisePropertyChanged(nameof(NumeroSchedaCorrente));
                RaisePropertyChanged(nameof(EtichettaScheda));
                RaisePropertyChanged(nameof(EUltimoPassoDellaSessione));
                RaisePropertyChanged(nameof(ProgressoPercentuale));
            }
        }
    }

    public int TotaleSchede => _coppie.Count;
    public int NumeroSchedaCorrente => _coppie.Count == 0 ? 0 : _indiceScheda + 1;

    public string EtichettaScheda => TotaleSchede == 0
        ? string.Empty
        : string.Format(Strings.Lab_SchedaNDiM, NumeroSchedaCorrente, TotaleSchede);

    private PassoArch _passo = PassoArch.Prevedi;
    public PassoArch Passo
    {
        get => _passo;
        private set
        {
            if (SetField(ref _passo, value))
            {
                RaisePropertyChanged(nameof(NomePasso));
                RaisePropertyChanged(nameof(EUltimoPassoDellaSessione));
                RaisePropertyChanged(nameof(ProgressoPercentuale));
            }
        }
    }

    public string NomePasso => _passo switch
    {
        PassoArch.Prevedi => Strings.Lab_Arch_PassoPrevedi,
        PassoArch.TrovaDifetto => Strings.Lab_Arch_PassoDifetto,
        PassoArch.Rompilo => Strings.Lab_Arch_PassoRompilo,
        _ => string.Empty
    };

    private bool _inAttesaDiAvanti;
    /// <summary>True dopo l'invio della risposta del passo corrente, mentre si mostra l'esito.</summary>
    public bool InAttesaDiAvanti
    {
        get => _inAttesaDiAvanti;
        private set
        {
            if (SetField(ref _inAttesaDiAvanti, value))
            {
                RaisePropertyChanged(nameof(InAttesaDiRisposta));
                RaisePropertyChanged(nameof(ProgressoPercentuale));
            }
        }
    }

    public bool InAttesaDiRisposta => !_inAttesaDiAvanti && _passo != PassoArch.Concluso;

    private bool _ultimoEsitoCorretto;
    public bool UltimoEsitoCorretto
    {
        get => _ultimoEsitoCorretto;
        private set => SetField(ref _ultimoEsitoCorretto, value);
    }

    private bool _ultimoSecondoTentativo;
    /// <summary>True se l'ultimo passo chiuso è riuscito al secondo tentativo o con review parziale (peso ½).</summary>
    public bool UltimoSecondoTentativo
    {
        get => _ultimoSecondoTentativo;
        private set => SetField(ref _ultimoSecondoTentativo, value);
    }

    private bool _secondaPossibilitaInCorso;
    /// <summary>True dopo il primo errore di elemento nel passo 2 (base/media), finché non si riprova.</summary>
    public bool SecondaPossibilitaInCorso
    {
        get => _secondaPossibilitaInCorso;
        private set => SetField(ref _secondaPossibilitaInCorso, value);
    }

    private string _indizioCorrente = string.Empty;
    /// <summary>Indizio mostrato durante la seconda possibilità nel passo 2.</summary>
    public string IndizioCorrente
    {
        get => _indizioCorrente;
        private set => SetField(ref _indizioCorrente, value);
    }

    private string? _primoElementoErrato;
    /// <summary>Id del primo elemento sbagliato scelto al passo 2, per non ripeterlo.</summary>
    public string? PrimoElementoErrato
    {
        get => _primoElementoErrato;
        private set => SetField(ref _primoElementoErrato, value);
    }

    private bool _elementoTrovato;
    /// <summary>True nel passo 2 (base/media) dopo aver individuato un elemento del difetto e prima di scegliere tipo o correzione.</summary>
    public bool ElementoTrovato
    {
        get => _elementoTrovato;
        private set => SetField(ref _elementoTrovato, value);
    }

    private string? _elementoConfermato;
    /// <summary>Id dell'elemento confermato come parte del difetto nel passo 2.</summary>
    public string? ElementoConfermato
    {
        get => _elementoConfermato;
        private set => SetField(ref _elementoConfermato, value);
    }

    public bool EUltimoPassoDellaSessione =>
        TotaleSchede > 0 && _indiceScheda + 1 >= TotaleSchede && _passo == PassoArch.Rompilo;

    /// <summary>Spiegazione della variante corrente (per livello alta, elenca tutti i difetti).</summary>
    public string SpiegazioneCorrente => VarianteCorrente == null
        ? string.Empty
        : FormattaSpiegazioneVariante(VarianteCorrente);

    public double ProgressoPercentuale
    {
        get
        {
            if (TotaleSchede == 0) return 0;
            if (_passo == PassoArch.Concluso) return 100.0;
            int passiTotali = TotaleSchede * 3;
            int completati = _indiceScheda * 3 + (int)_passo + (_inAttesaDiAvanti ? 1 : 0);
            return Math.Min(100.0, 100.0 * completati / passiTotali);
        }
    }

    // ------------------------------------------------------------------ COSTRUZIONE E AVVIO

    public SessioneArchitettura(
        IReadOnlyList<(SchedaArch Scheda, VarianteArch Variante)> coppie,
        string livello)
    {
        _coppie = coppie.ToList();
        Livello = livello;

        if (_coppie.Count > 0)
        {
            _schedaCorrente = _coppie[0].Scheda;
            _varianteCorrente = _coppie[0].Variante;
        }
    }

    /// <summary>Avvia il cronometro e porta a video la scheda iniziale (o quella di ripresa).</summary>
    public void Avvia()
    {
        if (_avviata) return;
        _avviata = true;

        Risultato.DataOra = DateTime.Now;
        Risultato.Modalita = LaboratorioService.Modalita;
        Risultato.MateriaNome = MateriaNome;
        Risultato.CategorieSelezionate = new List<string>();

        if (_coppie.Count == 0)
        {
            Concludi(abbandonato: false);
            return;
        }

        _cron.Start();
        CaricaScheda(_indiceIniziale);
    }

    private void CaricaScheda(int indice)
    {
        // Ordine voluto: la vista si ricostruisce su IndiceScheda e Passo, quindi
        // stato d'attesa e variante nuova devono essere già pronti quando cambiano.
        ResetStatoPasso2();
        UltimoEsitoCorretto = false;
        InAttesaDiAvanti = false;
        SchedaCorrente = _coppie[indice].Scheda;
        VarianteCorrente = _coppie[indice].Variante;
        Passo = PassoArch.Prevedi;
        IndiceScheda = indice;
    }

    private void ResetStatoPasso2()
    {
        _elementoAlSecondoTentativo = false;
        UltimoSecondoTentativo = false;
        PrimoElementoErrato = null;
        ElementoConfermato = null;
        ElementoTrovato = false;
        SecondaPossibilitaInCorso = false;
        IndizioCorrente = string.Empty;
    }

    // ------------------------------------------------------------------ RISPOSTE

    /// <summary>Registra la risposta al passo 1 ("Prevedi") confrontando i componenti toccati secondo il livello.</summary>
    public void RispondiPercorso(IReadOnlyList<string> tocchi)
    {
        if (InAttesaDiAvanti || Passo != PassoArch.Prevedi) return;
        if (SchedaCorrente == null || VarianteCorrente == null || tocchi == null) return;

        bool ok = ArchitetturaService.PercorsoCorretto(VarianteCorrente, LivelloCorrente, tocchi);

        string separatore = IsLivelloAlta ? " → " : ", ";
        string rispostaData = string.Join(separatore, tocchi.Select(id => NomeElemento(VarianteCorrente, id)));
        string rispostaCorretta;
        if (IsLivelloBase)
        {
            string? bersaglio = VarianteCorrente.Percorso.FirstOrDefault(id =>
                ArchitetturaService.PercorsoCorretto(VarianteCorrente, LivelliLab.Base, new[] { id }));
            rispostaCorretta = bersaglio != null ? NomeElemento(VarianteCorrente, bersaglio) : string.Empty;
        }
        else
        {
            rispostaCorretta = string.Join(separatore, VarianteCorrente.Percorso.Select(id => NomeElemento(VarianteCorrente, id)));
        }

        RegistraDettaglio(
            passoId: ArchitetturaService.PassoPercorso,
            nomePasso: Strings.Lab_Arch_PassoPrevedi,
            rispostaData: rispostaData,
            rispostaCorretta: rispostaCorretta,
            corretta: ok,
            spiegazione: VarianteCorrente.SpiegazionePercorso);

        UltimoSecondoTentativo = false;
        UltimoEsitoCorretto = ok;
        InAttesaDiAvanti = true;
    }

    /// <summary>
    /// Verifica l'elemento scelto nel passo 2 (base o media).
    /// Se la prima scelta è sbagliata, attiva la seconda possibilità con l'indizio.
    /// Se fallisce anche la seconda, chiude il passo come errato; se appartiene al difetto,
    /// abilita <see cref="ElementoTrovato"/> per chiedere tipo o correzione.
    /// </summary>
    public void TentaElementoDifetto(string elementoId)
    {
        if (InAttesaDiAvanti || Passo != PassoArch.TrovaDifetto || ElementoTrovato) return;
        if (SchedaCorrente == null || VarianteCorrente == null || VarianteCorrente.Difetti.Count == 0) return;
        if (!ElementoEsiste(VarianteCorrente, elementoId)) return;
        if (string.Equals(_primoElementoErrato, elementoId, StringComparison.Ordinal)) return;

        var difetto = VarianteCorrente.Difetti[0];
        if (ArchitetturaService.DifettoDi(VarianteCorrente, elementoId) != null)
        {
            _elementoAlSecondoTentativo = !string.IsNullOrEmpty(_primoElementoErrato);
            ElementoConfermato = elementoId;
            SecondaPossibilitaInCorso = false;
            IndizioCorrente = string.Empty;
            ElementoTrovato = true;
            return;
        }

        if (!IsLivelloAlta && string.IsNullOrEmpty(_primoElementoErrato))
        {
            PrimoElementoErrato = elementoId;
            IndizioCorrente = difetto.Indizio;
            SecondaPossibilitaInCorso = true;
            return;
        }

        string rispostaCorretta = IsLivelloMedia
            ? FormattazioneInsiemeCorrezione(VarianteCorrente, difetto.Elementi, CorrezioneGiustaTesto(difetto))
            : FormattazioneInsiemeTipo(VarianteCorrente, difetto.Elementi, difetto.Tipo);

        RegistraDettaglio(
            passoId: ArchitetturaService.PassoDifetto,
            nomePasso: Strings.Lab_Arch_PassoDifetto,
            rispostaData: NomeElemento(VarianteCorrente, elementoId),
            rispostaCorretta: rispostaCorretta,
            corretta: false,
            secondoTentativo: true);

        SecondaPossibilitaInCorso = false;
        IndizioCorrente = string.Empty;
        UltimoSecondoTentativo = false;
        UltimoEsitoCorretto = false;
        InAttesaDiAvanti = true;
    }

    /// <summary>Registra la risposta al passo 2 base ("Trova il difetto": id elemento + tipo di difetto).</summary>
    public void RispondiDifettoTipo(string elementoId, string tipo)
    {
        if (VarianteCorrente == null || VarianteCorrente.Difetti.Count == 0) return;
        var difetto = VarianteCorrente.Difetti[0];
        bool ok = ArchitetturaService.TipoCorretto(VarianteCorrente, elementoId, tipo);

        RispondiDifettoSingolo(
            elementoId,
            ok,
            rispostaData: FormattazioneElementoTipo(VarianteCorrente, elementoId, tipo),
            rispostaCorretta: FormattazioneInsiemeTipo(VarianteCorrente, difetto.Elementi, difetto.Tipo));
    }

    /// <summary>Registra la risposta al passo 2 media ("Trova il difetto": id elemento + indice della correzione scelta).</summary>
    public void RispondiDifettoCorrezione(string elementoId, int indiceCorrezione)
    {
        if (VarianteCorrente == null || VarianteCorrente.Difetti.Count == 0) return;
        var difetto = VarianteCorrente.Difetti[0];
        if (indiceCorrezione < 0 || indiceCorrezione >= difetto.Correzioni.Count) return;

        bool ok = ArchitetturaService.CorrezioneCorretta(VarianteCorrente, elementoId, indiceCorrezione);
        string testoScelto = difetto.Correzioni[indiceCorrezione].Testo;

        RispondiDifettoSingolo(
            elementoId,
            ok,
            rispostaData: FormattazioneElementoTesto(VarianteCorrente, elementoId, testoScelto),
            rispostaCorretta: FormattazioneInsiemeCorrezione(VarianteCorrente, difetto.Elementi, CorrezioneGiustaTesto(difetto)));
    }

    private void RispondiDifettoSingolo(string elementoId, bool ok, string rispostaData, string rispostaCorretta)
    {
        if (InAttesaDiAvanti || Passo != PassoArch.TrovaDifetto) return;
        if (SchedaCorrente == null || VarianteCorrente == null || VarianteCorrente.Difetti.Count == 0) return;
        if (!ElementoEsiste(VarianteCorrente, elementoId)) return;

        if (!ElementoTrovato && ArchitetturaService.DifettoDi(VarianteCorrente, elementoId) == null)
        {
            TentaElementoDifetto(elementoId);
            return;
        }

        bool secondoTentativo = _elementoAlSecondoTentativo || !string.IsNullOrEmpty(_primoElementoErrato);

        RegistraDettaglio(
            passoId: ArchitetturaService.PassoDifetto,
            nomePasso: Strings.Lab_Arch_PassoDifetto,
            rispostaData: rispostaData,
            rispostaCorretta: rispostaCorretta,
            corretta: ok,
            secondoTentativo: secondoTentativo);

        SecondaPossibilitaInCorso = false;
        IndizioCorrente = string.Empty;
        UltimoSecondoTentativo = ok && secondoTentativo;
        UltimoEsitoCorretto = ok;
        InAttesaDiAvanti = true;
    }

    /// <summary>
    /// Registra la risposta al passo 2 alta ("Trova il difetto" — review completa):
    /// valuta i segni (id elemento → tipo di difetto) con <see cref="ArchitetturaService.PunteggioReview"/>
    /// e applica la soglia per l'archivio (1 → giusto, ½..1 → peso ½, &lt; ½ → sbagliato),
    /// senza seconda possibilità.
    /// </summary>
    public void RispondiDifettoReview(IReadOnlyDictionary<string, string> segni)
    {
        if (InAttesaDiAvanti || Passo != PassoArch.TrovaDifetto) return;
        if (SchedaCorrente == null || VarianteCorrente == null || VarianteCorrente.Difetti.Count == 0) return;
        if (segni == null || segni.Count == 0) return;

        double punteggio = ArchitetturaService.PunteggioReview(VarianteCorrente, segni);
        var (ok, secondoTentativo) = LaboratorioService.EsitoReview(punteggio);
        string categoria = ArchitetturaService.CategoriaPassoDifetto(VarianteCorrente, segni);

        string rispostaData = string.Join("\n", segni
            .Select(kv => FormattazioneElementoTipo(VarianteCorrente, kv.Key, kv.Value))
            .OrderBy(s => s, StringComparer.Ordinal));

        string rispostaCorretta = string.Join("\n", VarianteCorrente.Difetti
            .Select(d => FormattazioneInsiemeTipo(VarianteCorrente, d.Elementi, d.Tipo)));

        RegistraDettaglio(
            passoId: ArchitetturaService.PassoDifetto,
            nomePasso: Strings.Lab_Arch_PassoDifetto,
            rispostaData: rispostaData,
            rispostaCorretta: rispostaCorretta,
            corretta: ok,
            secondoTentativo: secondoTentativo,
            categoriaOverride: categoria);

        SecondaPossibilitaInCorso = false;
        IndizioCorrente = string.Empty;
        UltimoSecondoTentativo = ok && secondoTentativo;
        UltimoEsitoCorretto = ok;
        InAttesaDiAvanti = true;
    }

    /// <summary>Registra la risposta al passo 3 ("Rompilo": indice dell'evento scelto).</summary>
    public void RispondiEvento(int indice)
    {
        if (InAttesaDiAvanti || Passo != PassoArch.Rompilo) return;
        if (SchedaCorrente == null || VarianteCorrente == null) return;
        if (indice < 0 || indice >= VarianteCorrente.Eventi.Count) return;

        var scelto = VarianteCorrente.Eventi[indice];
        bool ok = ArchitetturaService.EventoCorretto(VarianteCorrente, indice);
        string corretta = string.Join("\n", VarianteCorrente.Eventi.Where(e => e.Espone).Select(e => e.Testo));

        RegistraDettaglio(
            passoId: ArchitetturaService.PassoEvento,
            nomePasso: Strings.Lab_Arch_PassoRompilo,
            rispostaData: scelto.Testo,
            rispostaCorretta: corretta,
            corretta: ok);

        UltimoSecondoTentativo = false;
        UltimoEsitoCorretto = ok;
        InAttesaDiAvanti = true;
    }

    /// <summary>Passa al passo successivo o alla scheda successiva (o conclude la sessione).</summary>
    public void Avanti()
    {
        if (!InAttesaDiAvanti || Passo == PassoArch.Concluso) return;

        switch (Passo)
        {
            case PassoArch.Prevedi:
                ResetStatoPasso2();
                UltimoEsitoCorretto = false;
                InAttesaDiAvanti = false;
                Passo = PassoArch.TrovaDifetto;
                break;

            case PassoArch.TrovaDifetto:
                ResetStatoPasso2();
                UltimoEsitoCorretto = false;
                InAttesaDiAvanti = false;
                Passo = PassoArch.Rompilo;
                break;

            case PassoArch.Rompilo:
                if (_indiceScheda + 1 < TotaleSchede)
                {
                    _dettagliSchedeConcluse = Risultato.Dettagli.Count;
                    CaricaScheda(_indiceScheda + 1);
                }
                else
                {
                    Concludi(abbandonato: false);
                }
                break;
        }
    }

    /// <summary>Abbandona la sessione mantenendo i passi già svolti.</summary>
    public void Abbandona()
    {
        if (Passo == PassoArch.Concluso) return;
        Concludi(abbandonato: true);
    }

    /// <summary>Ferma temporaneamente il cronometro mentre è aperto il dialogo di pausa o uscita.</summary>
    public void SospendiCronometro() => _cron.Stop();

    /// <summary>Riprende il cronometro dopo aver annullato il dialogo di pausa o uscita.</summary>
    public void RiprendiCronometro()
    {
        if (_avviata && Passo != PassoArch.Concluso)
            _cron.Start();
    }

    /// <summary>
    /// Produce uno snapshot serializzabile della sessione corrente per la ripresa futura.
    /// Salva le coppie (<c>schedaId/varianteId</c>) in ordine, l'indice della scheda in corso e
    /// i dettagli delle sole schede già concluse (scartando eventuali passi già svolti sulla
    /// scheda corrente, che alla ripresa ripartirà dal passo 1).
    /// </summary>
    public PausaLaboratorio CreaPausa()
    {
        _cron.Stop();

        int daTenere = Math.Clamp(_dettagliSchedeConcluse, 0, Risultato.Dettagli.Count);
        return new PausaLaboratorio
        {
            SessioneId = _sessioneId,
            DataOraPausa = DateTime.Now,
            Linguaggio = ArchitetturaService.IdTema,
            Livello = Livello,
            Coppie = _coppie.Select(c => $"{c.Scheda.Id}/{c.Variante.Id}").ToList(),
            IndiceScheda = _indiceScheda,
            Dettagli = Risultato.Dettagli.Take(daTenere).ToList(),
            TempoTrascorso = _cron.Elapsed + _offsetCronometro
        };
    }

    /// <summary>
    /// Ricostruisce una <see cref="SessioneArchitettura"/> da una <see cref="PausaLaboratorio"/>
    /// salvata, saltando le schede non più presenti e posizionandola all'inizio (passo 1)
    /// della prima scheda da svolgere rimasta.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Se non resta alcuna scheda da svolgere fra quelle caricate (o se la pausa non è valida).
    /// </exception>
    public static SessioneArchitettura RiprendiDa(PausaLaboratorio pausa, IReadOnlyList<SchedaArch> schede)
    {
        var (coppie, indice) = ArchitetturaService.RicostruisciPausa(pausa, schede);

        var sessione = new SessioneArchitettura(coppie, pausa.Livello)
        {
            _sessioneId = string.IsNullOrWhiteSpace(pausa.SessioneId)
                ? Guid.NewGuid().ToString("N")
                : pausa.SessioneId,
            _avviataDaRipresa = true,
            _offsetCronometro = pausa.TempoTrascorso,
            _indiceIniziale = indice
        };

        sessione._indiceScheda = indice;
        sessione._schedaCorrente = coppie[indice].Scheda;
        sessione._varianteCorrente = coppie[indice].Variante;

        if (pausa.Dettagli != null)
        {
            foreach (var dett in pausa.Dettagli)
                sessione.Risultato.Dettagli.Add(dett);
            sessione._dettagliSchedeConcluse = sessione.Risultato.Dettagli.Count;
        }

        return sessione;
    }

    // ------------------------------------------------------------------ SUPPORTO E CHIUSURA

    private void RegistraDettaglio(
        string passoId,
        string nomePasso,
        string rispostaData,
        string rispostaCorretta,
        bool corretta,
        bool secondoTentativo = false,
        string? spiegazione = null,
        string? categoriaOverride = null)
    {
        if (SchedaCorrente == null || VarianteCorrente == null) return;

        string categoria;
        if (!string.IsNullOrEmpty(categoriaOverride))
        {
            categoria = categoriaOverride;
        }
        else
        {
            var primoDifetto = VarianteCorrente.Difetti.FirstOrDefault();
            categoria = primoDifetto != null
                ? TipiDifettoArch.EtichettaCanonica(primoDifetto.Tipo)
                : string.Empty;
        }

        Risultato.Dettagli.Add(new DettaglioRisposta
        {
            IdDomanda = ArchitetturaService.IdPasso(SchedaCorrente, VarianteCorrente, passoId),
            Categoria = categoria,
            MateriaNome = MateriaNome,
            TestoDomanda = $"{SchedaCorrente.Titolo} — {nomePasso}",
            RispostaData = rispostaData,
            RispostaCorretta = rispostaCorretta,
            Corretta = corretta,
            Spiegazione = spiegazione ?? FormattaSpiegazioneVariante(VarianteCorrente),
            Tentativi = 1,
            SecondoTentativo = secondoTentativo,
            RisposteShufflate = new List<string>()
        });
    }

    internal static string NomeElemento(VarianteArch? variante, string? id)
    {
        if (string.IsNullOrEmpty(id)) return string.Empty;
        if (variante == null) return id;

        var comp = variante.Componenti.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));
        if (comp != null)
            return string.IsNullOrWhiteSpace(comp.Nome) ? id : comp.Nome;

        var link = variante.Collegamenti.FirstOrDefault(k => string.Equals(k.Id, id, StringComparison.Ordinal));
        if (link != null)
        {
            string da = NomeComponente(variante, link.Da);
            string a = NomeComponente(variante, link.A);
            return $"{da} → {a}";
        }

        return id;
    }

    internal static string NomeInsieme(VarianteArch? variante, IReadOnlyList<string>? elementi)
    {
        if (elementi == null || elementi.Count == 0) return string.Empty;
        return string.Join(", ", elementi.Select(id => NomeElemento(variante, id)));
    }

    internal static string FormattaSpiegazioneVariante(VarianteArch variante)
    {
        if (variante.Difetti.Count == 0) return string.Empty;
        if (variante.Difetti.Count == 1) return variante.Difetti[0].Spiegazione;

        return string.Join("\n", variante.Difetti
            .Select(d => $"{FormattazioneInsiemeTipo(variante, d.Elementi, d.Tipo)}: {d.Spiegazione}"));
    }

    private static string NomeComponente(VarianteArch variante, string id)
    {
        var comp = variante.Componenti.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));
        return comp != null && !string.IsNullOrWhiteSpace(comp.Nome) ? comp.Nome : id;
    }

    private static bool ElementoEsiste(VarianteArch variante, string? id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        return variante.Componenti.Any(c => string.Equals(c.Id, id, StringComparison.Ordinal))
            || variante.Collegamenti.Any(k => string.Equals(k.Id, id, StringComparison.Ordinal));
    }

    private static string CorrezioneGiustaTesto(DifettoArch difetto) =>
        difetto.Correzioni.FirstOrDefault(c => c.Giusta)?.Testo ?? string.Empty;

    private static string FormattazioneElementoTipo(VarianteArch variante, string elementoId, string tipo)
    {
        string parteElemento = NomeElemento(variante, elementoId);
        string etichettaTipo = TipiDifettoArch.Etichetta(tipo);
        return string.IsNullOrEmpty(etichettaTipo) ? parteElemento : $"{parteElemento} · {etichettaTipo}";
    }

    private static string FormattazioneElementoTesto(VarianteArch variante, string elementoId, string testo)
    {
        string parteElemento = NomeElemento(variante, elementoId);
        string pulito = testo.Trim();
        return string.IsNullOrEmpty(pulito) ? parteElemento : $"{parteElemento} · {pulito}";
    }

    private static string FormattazioneInsiemeTipo(VarianteArch variante, IReadOnlyList<string> elementi, string tipo)
    {
        string parteElementi = NomeInsieme(variante, elementi);
        string etichettaTipo = TipiDifettoArch.Etichetta(tipo);
        if (string.IsNullOrEmpty(parteElementi)) return etichettaTipo;
        return string.IsNullOrEmpty(etichettaTipo) ? parteElementi : $"{parteElementi} · {etichettaTipo}";
    }

    private static string FormattazioneInsiemeCorrezione(VarianteArch variante, IReadOnlyList<string> elementi, string correzione)
    {
        string parteElementi = NomeInsieme(variante, elementi);
        string testo = correzione.Trim();
        if (string.IsNullOrEmpty(parteElementi)) return testo;
        return string.IsNullOrEmpty(testo) ? parteElementi : $"{parteElementi} · {testo}";
    }

    private void Concludi(bool abbandonato)
    {
        _cron.Stop();
        Abbandonato = abbandonato;
        int effettuate = Risultato.Dettagli.Count;
        int corrette = Risultato.Dettagli.Count(d => d.Corretta);

        Risultato.Abbandonato = abbandonato;
        Risultato.DurataQuiz = _cron.Elapsed + _offsetCronometro;
        Risultato.TotaleDomande = effettuate;
        Risultato.RisposteCorrette = corrette;
        Risultato.RisposteErrate = effettuate - corrette;
        Risultato.PercentualeCorrette = effettuate == 0 ? 0 : 100.0 * corrette / effettuate;
        Risultato.Punteggio = QuizService.CalcolaPunteggio(Risultato);

        InAttesaDiAvanti = false;
        Passo = PassoArch.Concluso;

        Concluso?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// Opzione di correzione (una giusta e due trappole) nel passo 2 di livello media ("Trova il difetto").
/// </summary>
public class CorrezioneArchItem : ObservableObject
{
    public int IndiceOriginale { get; }
    public string Testo { get; }
    public string TestoVisibile => Testo.Trim();

    private bool _interattivo = true;
    public bool Interattivo
    {
        get => _interattivo;
        set => SetField(ref _interattivo, value);
    }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    private bool _isCorretta;
    public bool IsCorretta
    {
        get => _isCorretta;
        set => SetField(ref _isCorretta, value);
    }

    private bool _isSbagliata;
    public bool IsSbagliata
    {
        get => _isSbagliata;
        set => SetField(ref _isSbagliata, value);
    }

    public CorrezioneArchItem(int indiceOriginale, string testo)
    {
        IndiceOriginale = indiceOriginale;
        Testo = testo;
    }
}

/// <summary>
/// Segno aggiunto su un elemento dello schema nel passo 2 di livello alta ("Review completa").
/// </summary>
public class SegnoArchItem : ObservableObject
{
    public string ElementoId { get; }
    public string Tipo { get; }
    public string Etichetta { get; }

    private bool _interattivo = true;
    public bool Interattivo
    {
        get => _interattivo;
        set => SetField(ref _interattivo, value);
    }

    private bool _puoRimuovere = true;
    public bool PuoRimuovere
    {
        get => _puoRimuovere;
        set => SetField(ref _puoRimuovere, value);
    }

    private bool _isAttiva;
    public bool IsAttiva
    {
        get => _isAttiva;
        set => SetField(ref _isAttiva, value);
    }

    private bool _isCorretta;
    public bool IsCorretta
    {
        get => _isCorretta;
        set => SetField(ref _isCorretta, value);
    }

    private bool _isParziale;
    public bool IsParziale
    {
        get => _isParziale;
        set => SetField(ref _isParziale, value);
    }

    private bool _isSbagliata;
    public bool IsSbagliata
    {
        get => _isSbagliata;
        set => SetField(ref _isSbagliata, value);
    }

    public SegnoArchItem(string elementoId, string tipo, string etichetta)
    {
        ElementoId = elementoId;
        Tipo = tipo;
        Etichetta = etichetta;
    }
}

/// <summary>
/// Evento candidato selezionabile nel passo 3 ("Rompilo").
/// </summary>
public class EventoCandidatoItem : ObservableObject
{
    public int Indice { get; }
    public string Testo { get; }
    public string Esito { get; }
    public bool Espone { get; }

    private bool _interattivo = true;
    public bool Interattivo
    {
        get => _interattivo;
        set => SetField(ref _interattivo, value);
    }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    private bool _isCorretta;
    public bool IsCorretta
    {
        get => _isCorretta;
        set => SetField(ref _isCorretta, value);
    }

    private bool _isSbagliata;
    public bool IsSbagliata
    {
        get => _isSbagliata;
        set => SetField(ref _isSbagliata, value);
    }

    private bool _mostraDettaglioEsito;
    public bool MostraDettaglioEsito
    {
        get => _mostraDettaglioEsito;
        set
        {
            if (SetField(ref _mostraDettaglioEsito, value))
                RaisePropertyChanged(nameof(MostraBadgeEspone));
        }
    }

    public bool MostraBadgeEspone => _mostraDettaglioEsito && Espone;

    public EventoCandidatoItem(int indice, string testo, string esito, bool espone)
    {
        Indice = indice;
        Testo = testo;
        Esito = esito;
        Espone = espone;
    }
}
