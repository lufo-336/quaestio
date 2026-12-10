# Architettura GUI, decisioni UX, note per i prossimi step

<!-- Spostato da CLAUDE.md il 2026-11-05 per alleggerire il contesto: testo invariato. -->

## Architettura GUI

**Code-behind + INPC, no MVVM.** Le UserControl sono il proprio DataContext.
Le proprietà notificano via `SetField` definito in `ObservableObject`. Il
`DataContext` è assegnato **una sola volta nel costruttore** di ogni view e
mai resettato (anti-pattern dello storico WPF — Trappola 3).

### `SessioneQuiz` — state machine

Rimpiazza i loop bloccanti del console:

| Console (loop in `Program.EseguiSessione*`) | GUI (state machine) |
|---|---|
| `for ... ChiediRisposta` | `Avvia()` → `CaricaProssimaDomanda()` |
| input utente | `RispondiA(int)` da click |
| `MostraFeedback` + ENTER | `Avanza()` da click "Prossima" |
| `break` (-1 abbandona) | `Abbandona()` da bottone |
| return RisultatoQuiz | evento `Concluso` |

L'algoritmo di rotazione (re-coda casuale delle sbagliate, conteggio tentativi,
% basata sul primo colpo) è 1:1 con quello del console. Il punteggio usa
`QuizService.CalcolaPunteggio` esistente.

### Pausa e ripresa

`SessioneQuiz` espone:
- `EsportaPausa()` — produce un `SessionePausa` consistente sia in stato "in
  attesa" sia "feedback pendente" (discriminante: `RispostaInviata`). In
  rotazione + in attesa, la domanda corrente viene rimessa in testa alla
  coda; in classica + in attesa, `EffettuateClassica = _indiceClassica +
  _offsetEffettuate`; in classica + post-feedback è `+ 1`. In view-mode
  chiama internamente `TornaACorrente()` come prima cosa per non catturare
  lo stato view-mode invece del live.
- `static RiprendiDa(SessionePausa, IDictionary<string,Domanda>)` — factory.
  Lancia `InvalidOperationException` se nessuno dei `CodaDomandeIds` è più
  presente nel pool (pausa orfana). La `MainWindow` cattura, mostra errore
  in `ErrorePanel`, ed elimina la pausa.
- `IdSessionePausa` — proprietà pubblica read-only: `_sessioneId` se
  `_avviataDaRipresa==true`, altrimenti `null`. Serve alla `MainWindow` per
  chiamare `EliminaPausa` al termine di una sessione ripresa.

Stato interno aggiunto: `_sessioneId`, `_avviataDaRipresa`, `_offsetCronometro`
(sommato ovunque si usi `_cron.Elapsed`), `_offsetEffettuate` (classica).

A fine sessione (anche per abbandono), `MainWindow.OnQuizConcluso` chiama
`_storage.EliminaPausa(sessione.IdSessionePausa)` se non null.

### Navigazione fra domande passate (view-mode)

Stato in `SessioneQuiz`: `_viewIndex` (`null`=corrente, altrimenti indice in
`Risultato.Dettagli`) + `_indiceHighlight`. Implementazione **Opzione A**:
riusa le proprietà observable correnti con backup/restore via `_StatoLive`
nei metodi privati `SalvaStatoLive()` / `RipristinaStatoLive()`. Ogni nuovo
campo observable di sessione live va aggiunto in entrambi i metodi.

`RispostaItem` ha 2 flag (`IsEnabled`, `IsHighlighted`) + computed
`PuoCliccare = IsEnabled && IsNeutra` che sostituisce `IsNeutra` nel binding
`Button.IsEnabled`. Necessario per disabilitare i bottoni in view-mode senza
cambiare il template XAML.

### Navigazione fra schermate

La `MainWindow` ha tre tab. Dentro la tab Home c'è un `ContentControl` il cui
`Content` viene swappato fra `HomeView`, `QuizView`, `LaboratorioView`, `LaboratorioArchitetturaView`, `LivelloGitView`, `RiepilogoView`. La tab
Cronologia ha `CronologiaView` con swap interno fra lista e
`CronologiaDettaglioView`. La tab Sospesi ha `SospesiView`.

`Ctrl+Tab` / `Ctrl+Shift+Tab` (gestiti in `MainWindow.OnKeyDown`) ciclano fra
le 3 tab principali con re-focus della view attiva.

### Laboratorio di codice (`SessioneLaboratorio`, `LaboratorioView`, interruttore globale e pause)

Formato delle schede, convenzioni e servizi (`LaboratorioService`) sono descritti in `docs/claude/contenuti-e-dati.md`.

#### `SessioneLaboratorio` (`wsa.quiz.app/State/SessioneLaboratorio.cs`)

Macchina a stati dedicata (eredita `ObservableObject`), separata da `SessioneQuiz`. Riceve la lista di coppie
`(SchedaLab, VarianteLab)` selezionata da `LaboratorioService.Prepara` (o `LaboratorioService.CoppieDaId` quando
si avvia da *Ripassa* in Statistiche), il nome del linguaggio e il livello; espone `LivelloCorrente`
(`SchedaCorrente?.Livello ?? Livello`) così ogni scheda usa le forme del proprio livello anche in sessioni miste.

- **Passaggi (`PassoLab`)**: per ogni scheda attraversa `PrevediOutput` → `TrovaBug` → `RompiFunzione` (fino a
  `Concluso`). Metodi di risposta: `RispondiOutput(righe)`, `TentaRigaBug(riga)` + `RispondiBugTipo(riga, tipo)`
  (livello `base`) o `RispondiBugCorrezione(riga, correzione)` (livello `media`), `RispondiBugReview(segni)`
  (livello `alta`), `RispondiInput(indice)`; `Avanti()` passa al passo o alla scheda successivi; `Abbandona()`
  chiude mantenendo i passi già svolti.
- **Seconda possibilità e review completa**:
  - Nel passo 2 di `base` e `media`, un primo click su una riga errata attiva `SecondaPossibilitaInCorso`,
    espone `IndizioCorrente` e salva `PrimaRigaErrata` (disabilitata al secondo tentativo). Se al secondo
    tentativo la riga è giusta e il tipo/correzione scelto è giusto, il dettaglio viene registrato con
    `Corretta = true` e `SecondoTentativo = true` (peso errore ½). Se la riga è giusta ma il tipo o la
    correzione sono sbagliati, il passo è errato senza secondo tentativo.
  - Nel passo 2 di `alta` (review completa su 2–3 difetti, nessuna seconda possibilità),
    `LaboratorioService.PunteggioReview` calcola `(+1 per riga+tipo giusti, +0,5 per riga giusta con tipo sbagliato, -1 per ogni riga sana segnata) / numeroDifetti`,
    limitato a `[0, 1]`. `LaboratorioService.EsitoReview` traduce `1` in corretto, `[0,5, 1)` in
    `Corretta = true, SecondoTentativo = true` (peso ½) e `< 0,5` in errato.
- **Ordine degli assegnamenti e `PropertyChanged`**: `LaboratorioView` si aggiorna in risposta a
  `PropertyChanged` su `IndiceScheda`, `SchedaCorrente`, `VarianteCorrente`, `Passo`, `RigaTrovata` e
  `InAttesaDiAvanti` (`PreparaSchedaSeNecessario` e `PreparaPassoCorrente`). In `SessioneLaboratorio`
  (`CaricaScheda`, `Avanti`, `Concludi`, `RiprendiDa`) gli assegnamenti che fanno scattare `PropertyChanged`
  sulle proprietà osservate dalla vista (`Passo`, `IndiceScheda`) **vanno eseguiti solo dopo** aver preparato
  tutto lo stato letto dalla vista (`ResetStatoPasso2()`, `UltimoEsitoCorretto`, `InAttesaDiAvanti`,
  `SchedaCorrente`, `VarianteCorrente`); invertire l'ordine fa sì che la vista ricostruisca il passo leggendo
  ancora `InAttesaDiAvanti = true` o la variante precedente (righe non cliccabili al passo 2, codice della
  scheda precedente al cambio scheda).
- **Esito e *Ripassa* da Statistiche**: a fine sessione `MainView.OnLaboratorioConcluso` salva `sessione.Risultato`
  in `cronologia.json` (se ha almeno un passo) e apre `RiepilogoView`. In `MainView.OnRipassaRichiesto`, se
  `MateriaCanon` termina con `LaboratorioService.SuffissoMateria` (`" · Laboratorio"`), gli id sbagliati vengono
  convertiti in coppie tramite `LaboratorioService.CoppieDaId(_schedeLab, req.IdDomandeSbagliate)` (al più una
  variante per scheda, scartando schede o varianti non più esistenti) e viene avviata una `SessioneLaboratorio`.

#### `LaboratorioView` (`wsa.quiz.app/Views/LaboratorioView.axaml(.cs)`, item in `State/LaboratorioItems.cs`)

Costruita come `QuizView` (riceve `SessioneLaboratorio` e `StorageService`, avvia la sessione in
`OnAttachedToVisualTree`, solleva `LaboratorioConcluso` e `LaboratorioMessoInPausa`).

- **Struttura**: in testa la barra dei 3 passaggi (`BarraPasso0/1/2Brush`), titolo della scheda, metadati
  (`"Scheda N di M · C# · Livello"`) e riquadro del requisito; nel corpo scorrevole il codice numerato in
  `FontCodice` (`JetBrains Mono NL`) dentro uno `ScrollViewer` con scroll solo orizzontale
  (`TextWrapping="NoWrap"`, così i numeri di riga restano sempre fedeli) e i pannelli del passo attivo
  (`MenuOutputItem` per il passo 1 base; `TesseraOutputItem` + `TesseraCompostaItem` per il passo 1 media/alta;
  `TipoDifettoItem`, `CorrezioneBugItem` o `SegnoBugItem` per il passo 2; `InputCandidatoItem` con confronto
  *atteso*/*effettivo* per il passo 3); in basso la barra azioni (*Conferma* / *Avanti* / *Fine*, *Pausa*, *Esci*).
- **Accorgimenti per il telefono (`AppEnv.TouchMode`)**:
  - Poiché su schermo stretto le righe di codice escono a destra (scroll orizzontale), un indicatore posto solo
    in fondo alla riga (come il badge `EtichettaSegno`) finisce fuori schermo: ciò che segnala una riga
    (`Button.rigaCodice.segnata`) sta quindi **a sinistra**, con una barra verticale di 6 px
    (`BorderThickness="6,0,0,1"`) e il numero di riga in grassetto colorati con `AccentoBrush`.
  - In `TouchMode` il requisito in testa (`RequisitoText`) è compresso a **2 righe** (`MaxLines = 2`,
    `TextTrimming.CharacterEllipsis`) per non sottrarre spazio verticale al codice, e si apre/chiude al tocco
    su `RequisitoBorder`.

#### Interruttore globale `Quiz | Laboratorio`

Un interruttore a due voci in cima a `HomeView`, `CronologiaView`, `StatisticheView`, `SospesiView` e `GestioneContenutiView` governa
l'intera app tramite `PreferenzeUtente.Laboratorio` (affiancato da `LabLivello`, `LabRipassa`, `LabSchede`):

- Ogni vista espone la proprietà `Laboratorio` e l'evento `LaboratorioCambiato`; `MainView.OnLaboratorioCambiato`
  propaga la scelta alle altre quattro viste (protetta dal flag `_propagandoLaboratorio`) e salva `preferenze.json`
  una volta sola.
- **Home**: commuta fra i riquadri dei quiz e `ZonaLaboratorio` (*Linguaggio*, *Livello* Base/Media/Alta con
  conteggio schede, *Schede* nuove o da ripassare + numero di schede per sessione, riepilogo da
  `LaboratorioService.Conteggi`).
- **Cronologia**: imposta `FiltroCronologia.Laboratorio`, che filtra i record con
  `LaboratorioService.ERisultatoLab(r) == Laboratorio` **senza** entrare in `FiltroCronologia.Attivo` (non è un
  filtro del pannello e non accende l'indicatore "filtri attivi"), e popola la tendina delle materie solo dai
  record del modo selezionato.
- **Statistiche**: mostra solo le materie senza `SuffissoMateria` in modalità *Quiz*, e solo quelle con
  `SuffissoMateria` in modalità *Laboratorio*.
- **Sospesi**: mostra le pause di `quiz_in_pausa.json` con *Quiz* e quelle di `laboratorio_in_pausa.json` con
  *Laboratorio*.
- **Gestione contenuti (`GestioneContenutiView`)**: in modalità *Quiz* mostra materie, import domande e download di
  guida + `quiz-engine.js`; in modalità *Laboratorio* aggiorna il sottotitolo col conteggio totale delle schede
  (incluse + proprie) e mostra tre riquadri:
  1. *Le tue schede*: per ogni linguaggio di `LaboratorioService.Linguaggi`, il conteggio `"{n} incluse · {m} tue"`
     (`LinguaggioSchedeItem`) e l'elenco delle schede proprie (`SchedaPropriaItem`: titolo, livello) con *Elimina* e
     conferma inline;
  2. *Importa schede*: file picker JSON con selezione multipla (`AllowMultiple = true`, filtro con `Patterns`,
     `MimeTypes` e `AppleUniformTypeIdentifiers`), validazione del lotto con `ValidatoreImportSchede.ValidaLotto` e
     anteprima in `PannelloAnteprima` (titolo · livello · linguaggio, avviso se sostituisce una scheda propria già
     presente, oppure errori per file; *Conferma* visibile solo se c'è almeno un file valido);
  3. *Genera con l'IA*: download di `GUIDA_GENERAZIONE_SCHEDE.md` e `motore-laboratorio.cs` (incorporati come
     `AvaloniaResource` sotto `Assets/Guida/`) tramite `ScaricaFileSicuro`, che scrive gli eventuali errori nel
     testo d'esito della modalità attiva.
  Cambiando l'interruttore con un'anteprima o una conferma aperta, anteprima e import in sospeso vengono annullati.
  **Passaggio dell'esito dopo il ricaricamento**: poiché `MainView.Caricamento` unisce schede incluse e proprie
  (`LaboratorioService.UnisciSchede(CaricaSchede(...), _contenutiUtente.CaricaSchedeUtente())`) e re-inizializza le
  viste, l'evento `ContenutiCambiati` è tipizzato `EventHandler<string?>?` e trasporta il messaggio d'esito
  (importazione o eliminazione); il gestore in `MainView` salva il testo e, subito dopo `Caricamento()`, invoca
  `_gestioneView.MostraEsito(esito)` così che il messaggio resti visibile nella modalità attiva (`EsitoLabText` in
  Laboratorio, `EsitoNuovaMateria` in Quiz).

#### Pause separate del Laboratorio (`PausaLaboratorio`)

- Persistite in `laboratorio_in_pausa.json` (`StorageService.CaricaPauseLab`, `SalvaPausaLab`, `EliminaPausaLab`),
  separato da `quiz_in_pausa.json` per non toccare le pause dei quiz né la CLI.
- **Granularità per scheda**: `SessioneLaboratorio.CreaPausa()` salva in `PausaLaboratorio` (`SessioneId`,
  `DataOraPausa`, `Linguaggio`, `Livello`, `Coppie` nel formato `"schedaId/varianteId"`, `IndiceScheda`,
  `TempoTrascorso`) solo i `Dettagli` delle schede **già concluse** (`_dettagliSchedeConcluse`), scartando
  i passi eventualmente già risposti sulla scheda in corso.
- **Ripresa**: `SessioneLaboratorio.RiprendiDa(pausa, schede)` delega a `LaboratorioService.RicostruisciPausa(pausa, schede)`
  la risoluzione delle coppie, dell'indice e del nome del linguaggio. Se alcune schede proprie sono state eliminate
  dopo il salvataggio della pausa, le relative voci vengono saltate e ogni voce saltata con indice `< IndiceScheda`
  fa scalare l'indice di 1 (se manca la scheda corrente, la sessione riprende dalla successiva). Se una voce è
  malformata o dopo il ricalcolo non resta alcuna scheda da svolgere (`indice >= coppie.Count`), lancia
  `InvalidOperationException(Strings.Lab_PausaOrfana)`, catturata da `MainView.OnRiprendiSospesaLab` (messaggio in
  `ErrorePanel` ed eliminazione della pausa orfana). Alla conclusione o all'abbandono della sessione ripresa,
  `MainView.OnLaboratorioConcluso` elimina la pausa tramite `sessione.IdSessionePausa`.
- In `SospesiView`, `SessioneSospesaItem` incapsula sia `SessionePausa` sia `PausaLaboratorio` (`ELaboratorio`),
  mostrando per il Laboratorio `"<Linguaggio> · Laboratorio"`, il livello, `"Scheda N di M"` e la durata, e
  sollevando `RiprendiLabRichiesto` alla pressione di *Riprendi*.

### Laboratorio di architettura (`SessioneArchitettura`, `LaboratorioArchitetturaView`, `SchemaArchitettura`)

Seconda famiglia del Laboratorio (`ArchitetturaService.IdTema = "arch"`), con stato, controllo grafico e vista dedicati
che riusano `PausaLaboratorio`, `RisultatoQuiz`, `RiepilogoView`, `CronologiaView`, `StatisticheView` e `SospesiView`.

#### `SessioneArchitettura` (`wsa.quiz.app/State/SessioneArchitettura.cs`)

- **Passaggi (`PassoArch`)**: `Prevedi` → `TrovaDifetto` → `Rompilo` → `Concluso`.
- **Risposte**: `RispondiPercorso(tocchi)`, `TentaElementoDifetto(elementoId)` + `RispondiDifettoTipo(elementoId, tipo)`
  (`base`) / `RispondiDifettoCorrezione(elementoId, indice)` (`media`), `RispondiDifettoReview(segni)` (`alta`),
  `RispondiEvento(indice)`, `Avanti()` e `Abbandona()`.
- **Seconda possibilità e review completa**: al passo 2 di `base`/`media`, il primo errore di elemento imposta
  `SecondaPossibilitaInCorso`, espone `IndizioCorrente` e blocca `PrimoElementoErrato`; un secondo tentativo riuscito
  registra `SecondoTentativo = true` (peso ½). Ad `alta` non c'è seconda possibilità: `RispondiDifettoReview` valuta i
  segni tramite `ArchitetturaService.PunteggioReview`, `LaboratorioService.EsitoReview` e `ArchitetturaService.CategoriaPassoDifetto`.
- **Ordine degli assegnamenti**: in `CaricaScheda`, `Avanti`, `Concludi` e `RiprendiDa` lo stato interno del passo
  (`ResetStatoPasso2()`, `UltimoEsitoCorretto`, `InAttesaDiAvanti`, `SchedaCorrente`, `VarianteCorrente`) viene aggiornato
  prima di `Passo` e `IndiceScheda`, sui cui `PropertyChanged` si ricostruisce la vista.

#### Controllo `SchemaArchitettura` (`wsa.quiz.app/Controls/SchemaArchitettura.cs`)

- `ContentControl` costruito interamente in codice su griglia a **3 colonne** e righe ad altezza calcolata con corsie
  orizzontali e corridoi verticali per frecce ortogonali con punta (`DiagrammaPanel` + `FrecceLayer`), senza
  `ScrollViewer` interno (cresce in altezza e scorre con la pagina).
- Espone `Variante`, `Interattivo`, `ElementoToccato` (su riquadri componente e pillole toccabili al centro delle frecce,
  con area minima `SzTapMin`), `ImpostaStato` / `AzzeraStati` (`StatoElementoArch`: `Normale`, `Selezionato`, `Segnato`,
  `Giusto`, `Sbagliato`), `MostraNumeri` / `NascondiNumeri` e si aggiorna al cambio tema tramite `QuizColors.CollegaCambioTema`.
- Nei riquadri componente, sotto nome e dettaglio opzionale, la riga dei badge (`rigaBadge`) contiene in ordine:
  1. il **numero d'ordine** (`NumeroBadge` con `AccentoBrush`, visibile quando `MostraNumeri` è attivo al passo 1 `alta`,
     posto nella riga dei badge per non coprire il nome del componente);
  2. l'**indicatore di istanze** (`Strings.Lab_Arch_UnNodo` `"1 nodo"` se `Istanze <= 1`, `"×N"` se `> 1`; omesso per `Ruolo == "client"`);
  3. l'**etichetta `"pubblico"`** (`Strings.Lab_Arch_Pubblico`) quando `comp.Esposto == true`.

#### `LaboratorioArchitetturaView` e smistamenti (`HomeView`, `MainView`, `GestioneContenutiView`)

- **`LaboratorioArchitetturaView` (`wsa.quiz.app/Views/LaboratorioArchitetturaView.axaml(.cs)`)**: speculare a `LaboratorioView`
  (avvio in `OnAttachedToVisualTree`, eventi `LaboratorioConcluso` / `LaboratorioMessoInPausa`, `Enter` per Conferma/Avanti,
  `Esc` per Pausa o Esci), con barra dei 3 passi, scenario + operazione in testa, `SchemaArchitettura` e pannelli per
  passo/livello (lista ordinata con *Annulla ultimo* al passo 1 `alta`; chip `TipoDifettoItem`, 3 `CorrezioneArchItem`
  mescolate a `media` o elenco `SegniAggiunti` con rimozione e contatore `ContatoreSegniAlta` ad `alta`; `EventoCandidatoItem` al passo 3).
- **`HomeView`**: in modalità Laboratorio aggiunge `LinguaggioLabItem("arch", Strings.Lab_Arch_Nome, _schedeArch.Count)`
  dopo i linguaggi di codice se `_schedeArch.Count > 0`, salva/ripristina `PreferenzeUtente.LabLinguaggio`, delega
  conteggi e preparazione ad `ArchitetturaService` quando `"arch"` è selezionato e solleva `ArchitetturaAvviata`.
- **`MainView`**: carica e ricarica `_schedeArch` via `ArchitetturaService.CaricaSchede(fonte, _storage.LinguaContenuti)`;
  estende il blocco del cambio lingua a `_homeArea.Content is QuizView or LaboratorioView or LaboratorioArchitetturaView`;
  avvia la vista tramite `AvviaArchitetturaView` (condividendo `ConcludiSessioneLab` e `OnLaboratorioMessoInPausa`);
  in `OnRiprendiSospesaLab` smista su `pausa.Linguaggio == "arch"` (o `"Architettura"`) verso `SessioneArchitettura.RiprendiDa(pausa, _schedeArch)`;
  in `OnRipassaRichiesto` smista su `ArchitetturaService.MateriaNome` tramite `ArchitetturaService.CoppieDaId`.
- **`PausaLaboratorio`, `Sospesi` ed etichette**: le pause usano `laboratorio_in_pausa.json` con `Linguaggio = "arch"`;
  `SessioneSospesaItem` mostra `Strings.Lab_Arch_Nome` per `"arch"`; `EtichetteContenuti.Materia` e `Categoria` traducono
  `"Architettura · Laboratorio"` e le categorie di `TipiDifettoArch`.
- **`GestioneContenutiView`**: somma `_schedeArch.Count` nel sottotitolo della modalità Laboratorio e aggiunge la riga in
  sola lettura `"Architettura"` / `"{0} incluse"` (`soloIncluse: true`, `GestioneLab_ConteggioSoloIncluse`), senza import,
  eliminazione né download di guide/motori.

### Laboratorio di git (`PercorsoGit`, `LivelloGitView`, `GrafoGit`)

Terza famiglia del Laboratorio (`GitLabService.IdTema = "git"`): sentiero a stage/livelli in Home, vista dedicata senza
pausa/ripresa né `RiepilogoView`, e progresso salvato solo in `laboratorio_git.json`.

#### Sentiero in Home, sblocco e "Domande dello stage" (`HomeView`, `PercorsoGit`)

- **Ingresso in `HomeView`**: dopo i linguaggi di codice e `Architettura`, se `_livelliGit.Count > 0` viene aggiunto
  `LinguaggioLabItem("git", Strings.Git_Nome, _livelliGit.Count)` e `PreferenzeUtente.LabLinguaggio = "git"` è persistito.
  Quando `IsGitSelezionato` è true in modalità Laboratorio, `MostraBarraAvvia` diventa `false` (barra `ZonaAvvia` nascosta),
  `ZonaLabLivello` e `ZonaLabSchede` si nascondono e compare `ZonaPercorsoGit` con `PercorsoGit` (`PercorsoGitControl`,
  incluso nelle zone di `HomeView.OnKeyDownTunnel` per la navigazione con le frecce).
- **`PercorsoGit` (`wsa.quiz.app/Views/PercorsoGit.axaml(.cs)`)**: `Inizializza(stage, livelli, progresso, domandePerStage)`
  mostra gli stage ordinati con intestazione (`"{Ordine} · {Nome}"`), badge `"{fatti}/{totale}"`, bottone *Domande dello stage*
  e tappe collegate da un binario verticale. Le tappe completate mostrano `✓` e il record (`"1 comando"` / `"{0} comandi"`),
  quella corrente è evidenziata con *Apri* e le altre sono bloccate (`🔒`).
- **Sblocco (`GitLabService.Sbloccato`)**: i livelli già in `ProgressoGit.Completati` restano sempre apribili; nello stage
  i livelli si aprono in ordine; lo stage successivo si apre solo completando tutti i livelli degli stage precedenti.
  *Domande dello stage* resta cliccabile anche sugli stage bloccati.
- **"Domande dello stage"**: `HomeView.CalcolaConteggioDomandeStageGit` conta le domande attive di `versioncontrol` (al
  netto delle sezioni nascoste) la cui `Categoria` è in `stage.Categorie` o il cui `Id` è in `stage.IdDomande`. `PercorsoGit`
  mostra il bottone solo se il conteggio è **≥ 5**. Al click (`MainView.OnDomandeStageGitRichieste`), `MainView` avvia una
  normale `SessioneQuiz` con `AvviaQuizView` (`RandomizzaOrdineDomande = true`, `Rotazione = false`, `SecondaPossibilita`
  e `Cronometro` dalle preferenze, nessun limite di domande o tempo), salvata poi in `cronologia.json` come quiz.

#### Integrazione in `MainView`, `GestioneContenutiView` e modalità touch

- **Caricamento, apertura e ritorno**: `MainView.Caricamento` carica `_stageGit`, `_livelliGit` e `_progressoGit`, passandoli
  a `HomeView` (e `_livelliGit.Count` a `GestioneContenutiView`, che in Laboratorio li somma al sottotitolo e aggiunge la
  riga in sola lettura `"Git"` / `"{0} livelli"`). `AvviaLivelloGitView(livello)` imposta `_homeArea.Content = LivelloGitView(...)`
  su `IndiceSezione = 0`.
- **Progresso e cambio lingua**: al primo completamento (`LivelloGitView.Completato`, emesso una sola volta),
  `MainView.OnLivelloGitCompletato` chiama `_progressoGit.Registra`, aggiorna il sentiero (`_homeView?.AggiornaProgressoGit`)
  e salva `laboratorio_git.json` via `StorageService.SalvaProgressoGit`. `AvantiRichiesto` apre il livello successivo o torna
  alla Home a fine stage; `Uscito` torna alla Home. Il cambio lingua è bloccato (`QuizInCorso = _homeArea.Content is ... or LivelloGitView`).
- **Modalità touch (`AppEnv.TouchMode`)**: mentre `_homeArea.Content is LivelloGitView`, `MainView.AggiornaStatoLivelloGit`
  nasconde `BottomNav`, imposta `SwipeHost.HorizontalScrollBarVisibility = Disabled` e richiama `ApplicaSafeArea()`, che
  sposta l'inset inferiore su `RootDock.Margin` (`bottomInset = BottomNav.IsVisible ? 0 : s.Bottom / f`); `BloccaDerivaOrizzontale`
  e `FineGesto` tengono bloccato `SwipeHost` sulla pagina 0.

#### `LivelloGitView` (`wsa.quiz.app/Views/LivelloGitView.axaml(.cs)`)

- **Struttura**: testata fissa (*Esci*, `Git · {Stage} · {pos}/{tot}`, *Ricomincia*, titolo), corpo in un unico
  `ScrollViewer` (`CorpoScroll`, layout responsive sotto 540 px per le zone e sotto 460 px per i blocchi di conflitto) e
  riga di comando fissa in basso (`ComandoDock`, fuori dallo scroll). Nel corpo: spiegazione richiudibile, `GrafoCorrente`
  (`GrafoGit`), barra delle 3 zone (*Working directory*, *Staging*, *Repository*, visibile se `MostraZone` o conflitti aperti),
  condizioni con spunte vive e *Vedi esempio* (mostra `GrafoEsempio` dopo `Soluzione`), pannello conflitti a blocchi con
  promemoria operazione e pannello di completamento (*Fatto in N comandi*, eventuale `"Si poteva in M: ..."` se
  `_comandiEseguiti > Soluzione.Count`, bottone *Avanti* / *Torna al percorso*).
- **Tastiera e `InputPane`**: su desktop (`!AppEnv.TouchMode`), all'apertura e su *Ricomincia*, il focus va su `ComandoBox`
  (`Enter` esegue, `↑`/`↓` scorrono i comandi inseriti). In `OnAttachedToVisualTree`, `LivelloGitView` si iscrive a
  `AppEnv.ImeInsetChanged` e sposta `ComandoDock.Margin` sopra la tastiera. Su Android l'altezza della tastiera arriva
  dalla `MainActivity` (`WindowInsets.Type.Ime()`, sotto API 30 differenza fra insets correnti e stabili) in pixel
  fisici: margine = `(ImeInsetPx − SystemBarInsetsPx.Bottom) / (ScalaTouch × RenderScaling)`, perché la navigation bar
  è già riservata dal margine di `RootDock`. **`TopLevel.InputPane` sul Galaxy S21 non riporta nulla** (prova adb
  10/12: la tastiera copriva riga di comando e chip); resta solo come ripiego quando `ImeInsetPx` è 0 (iOS).
  Margine azzerato in `OnDetachedFromVisualTree`.
- **Simboli nel browser**: in WebAssembly ci sono solo Archivo e JetBrains Mono, senza ripiego sui font di sistema.
  Archivo non ha `✓ ○ ▸ ▾`: in `PercorsoGit`/`LivelloGitView` quei simboli usano `FontCodice` (JetBrains Mono li ha);
  il lucchetto dei livelli bloccati è un `Path`, perché l'emoji 🔒 non esiste in nessuno dei due font.
- **Chip dei comandi (`AggiornaChip`)**: mostra prima le forme in `livello.ComandiAmmessi` (i finti `crea`/`modifica`/`elimina`/`risolvi`
  con bordo ambra ed etichetta `sim`; `commit -m` e `commit --amend` inseriscono `-m ""` con cursore tra le virgolette) e poi
  gli argomenti pertinenti (branch con `main` primo, file delle zone, `.` se `add` ammesso, etichette `C` per comandi su
  commit/riferimenti, `--oneline`/`--all`/`--staged`/`--no-edit`, `HEAD~1`/`HEAD~2`, `HEAD@{i}`, `1`/`nostro`/`loro`/`entrambi`
  in conflitto). Il click su un chip comando sostituisce `ComandoBox.Text`; il click su un argomento lo inserisce al cursore
  mantenendo il focus su `ComandoBox`.
- **Comandi fuori stage (`MessaggioComandoNonAmmesso`)**: se un comando valido non è in `ComandiAmmessi`, controlla prima
  se esiste una forma ammessa che inizia con `forma + " "` (`Strings.Git_Cmd_UsaForma`, es. `commit` → `git commit -m`);
  altrimenti cerca il primo stage successivo che ammette `forma` (`Strings.Git_Cmd_StageSuccessivo`, `"lo vedrai nello stage N"`),
  oppure mostra `Strings.Git_Cmd_NonDisponibile`.
- **Conflitti**: mostra una card per file con badge `CONFLITTO`/`RISOLTO`, righe comuni e blocchi in conflitto con le
  etichette `EtichettaLatoNostro`/`EtichettaLatoLoro` e i bottoni *Tieni questo lato* / *Unisci entrambi*; ogni scelta chiama
  `RepoSimulato.RisolviBlocco`, incrementa `_comandiEseguiti` di 1 e registra `risolvi <file> <n> nostro|loro|entrambi` nello storico.

#### Controllo `GrafoGit` (`wsa.quiz.app/Controls/GrafoGit.cs`)

- `ContentControl` costruito in codice senza `ScrollViewer` interno (`MinWidth = 0`, allineato in alto), con `Repo`,
  `MostraIrraggiungibili` (default `true`), `Aggiorna()` e colori aggiornati al cambio tema via `QuizColors.CollegaCambioTema`.
- **Colonne e righe**: commit più recente in alto (`repo.Commit.Values.Reverse()`); `main` sempre a sinistra (`col 0`),
  poi gli altri branch in ordine di creazione seguendo `Genitori[0]`; eventuali commit raggiungibili solo da `HEAD` staccato
  in una colonna dedicata dopo i branch; eventuali commit irraggiungibili nell'ultima colonna a destra; le colonne vuote
  vengono compattate.
- **Nodi, pillole e frecce**: riquadro con `Etichetta` (bordo `AccentoBrush` più spesso su `HEAD`), messaggio su una riga e
  pillole per branch (branch corrente in `RigaForte` seguito da `HEAD` in `AccentoBrush`; se `HeadStaccato` la pillola
  `HEAD` sta direttamente sul commit puntato). I commit non raggiungibili da nessun branch né da `HEAD` appaiono sbiaditi
  (`Opacity = 0.45`) con bordo e frecce tratteggiati (`FrecceLayer`) e pillola `"irraggiungibile"`. Gli archi disegnano
  polilinee ortogonali **dal figlio in alto al genitore in basso** con punta sul genitore, usando corsie inter-riga e
  gutter verticali per evitare attraversamenti dei nodi.

### Style globali (App.axaml)

Due classi, `accent` (azzurro Fluent) e `danger` (rosso), ognuna con i 4
stati default/pointerover/pressed/disabled definiti sul
`ContentPresenter#PART_ContentPresenter` del template del Button. Risolve la
trappola del bottone Fluent disabled (vedi Trappola 6). Per usarle:
`<Button Classes="accent" Content="..." />` invece di `<Button Background="..." />`.

I valori del `:disabled` sono **espliciti in hex** (`#D6D6D6` su `#7A7A7A`),
non `DynamicResource Color`, per evitare problemi di conversione Color→Brush
nei `Setter` (Trappola 7).

`FocusAdorner` globale (bordo giallo `#FFD500` 3px che compare solo per focus
da tastiera, non da click) è applicato su Button/CheckBox/ListBoxItem/TabItem/
NumericUpDown.

### Colori condivisi — `QuizColors.cs`

Centralizzati nel C#:
- Verde `#1F7A4D`, Ambra `#B8860B`, Rosso `#B85450`
- Focus `#FFD500`, Disabilitato sfondo `#D6D6D6`, testo `#7A7A7A`
- API: `QuizColors.Percentuale(double pct)` (verde≥80, ambra≥50, rosso<50)
  e `QuizColors.Esito(bool corretto)`.

Nei `.axaml` gli stessi hex sono ancora hard-coded (XAML non legge facilmente
costanti C# senza risorse). La centralizzazione vera richiederebbe risorse
XAML — fuori scope finché non serve.

### Rendering del testo con codice (TestoConCodice)

Il controllo custom `TestoConCodice` (`wsa.quiz.app/Controls/TestoConCodice.cs`, che eredita
da `ContentControl`) si occupa del rendering di domande, risposte e spiegazioni riconoscendo
automaticamente codice inline e blocchi di codice. È interamente implementato in code-behind
(senza file XAML) e sostituisce i vecchi `TextBlock` semplici in tutte le viste dell'app
(`QuizView`, `RiepilogoView`, `CronologiaDettaglioView`, `StatisticheView`).

Funzionamento:
- Utilizza il parser condiviso in `Wsa.Quiz.Core.Services.TestoConCodice.Analizza(testo)`
  per suddividere la stringa in segmenti (`Testo`, `Inline`, `Blocco`).
- **Blocchi di codice multiriga**: vengono renderizzati all'interno di un `Border` con
  bordo arrotondato, padding e uno `ScrollViewer` configurato con scroll **esclusivamente orizzontale**
  (`VerticalScrollBarVisibility = Disabled`). Questo garantisce che il riquadro non intercetti lo
  scroll verticale della pagina, prevenendo anomalie di scrolling annidato (Trappola 11). All'interno
  del blocco, una `Grid` a due colonne affianca i numeri di riga a sinistra (allineati a destra) e il
  codice a destra (`TextWrapping = NoWrap`).
- **Codice inline**: viene inserito come `Run` con font ridotto al 90% e background semitrasparente
  (`ChipSfondo`), integrato negli inlines di un `TextBlock` wrapped.
- **Supporto dinamico al cambio tema**: per evitare le limitazioni dei Setter cromatici (Trappola 7),
  i controlli collegano i brush mediante `GetResourceObservable(chiave)` (`LegaRisorsa`),
  aggiornandosi reattivamente quando l'utente alterna tema chiaro e tema scuro.

#### Risorse grafiche per il codice (`App.axaml`)

- **`FontCodice`**: `avares://Wsa.Quiz.App/Assets/Fonts#JetBrains Mono NL`. Font a larghezza fissa
  incorporato come risorsa dell'app per assicurare un rendering identico su tutte le piattaforme
  (inclusa WebAssembly, che non dispone di font monospazio di sistema affidabili). La variante **NL**
  ("No Ligatures") è essenziale per il codice didattico: impedisce che operatori come `!=`, `==`, `>=`
  o `=>` vengano uniti in legature tipografiche (es. `≠`), preservando i caratteri esatti del codice.
- **ThemeDictionaries (`Light` e `Dark`)**:
  - `CodiceSfondo`: sfondo del riquadro (`#F3F4F6` Light / `#1E1F24` Dark).
  - `CodiceBordo`: bordo sottile del riquadro (`#DADDE2` Light / `#2E3038` Dark).
  - `CodiceTesto`: colore del testo del codice nel blocco (`#1F1F1F` Light / `#E6E6E6` Dark).
  - `CodiceNumeri`: colore attenuato dei numeri di riga (`#8A8F99` Light / `#6C7080` Dark).
  - `ChipSfondo`: sfondo semitrasparente del codice inline (`#1A000000` Light / `#26FFFFFF` Dark).
    Essendo semitrasparente (nero o bianco con alpha), si fonde con lo sfondo sottostante ed è
    perfettamente leggibile sia sul fondo pagina, sia sui bottoni di risposta colorati di verde o rosso
    nella fase di feedback (Trappola 12).

### Revisione grafica lucafoglia

Spec di riferimento: `docs/superpowers/specs/2026-11-25-revisione-grafica-design.md`. Strato di token e stili sopra `FluentTheme`, con font UI **Archivo** (OFL; variante stretta ExtraBold `Archivo Titoli` per `FontTitoli`) al posto di Inter.

- **Token (`wsa.quiz.app/Themes/Tokens.axaml`)**: inclusi in `App.axaml` via `MergedDictionaries`. Espongono `FontTitoli`, i brush pieni degli esiti (`VerdeBrush` `#40a79b`, `AmbraBrush` `#ebaf00`, `RossoBrush` `#d6414b`) e i `ThemeDictionaries` `Light`/`Dark` (tutti `SolidColorBrush`, mai `Color`, per Trappola 7).
- **Neutri chiaro/scuro (`Tokens.axaml`)**:
  - *Light (Grafite)*: `Sfondo` `#e8e7e3`, `SfondoRialzato` `#f1f0ec`, `TestoPrincipale` `#141413`, `TestoAttenuato` `#57564f`, `RigaForte` `#141413`, `RigaDebole` `#d6d5d0`.
  - *Dark (Arena)*: `Sfondo` `#0c0c0c`, `SfondoRialzato` `#161616`, `TestoPrincipale` `#f4f4f2`, `TestoAttenuato` `#a6a6a6`, `RigaForte` `#f4f4f2`, `RigaDebole` `#212120`.
- **16 inchiostri (`wsa.quiz.core/Services/Inchiostri.cs` e `wsa.quiz.app/Tavolozza.cs`)**:
  - `Inchiostri.Tutti` definisce i 16 inchiostri (`rosso`, `terracotta`, `cacao`, `ocra`, `oliva`, `prato`, `verdeacqua`, `petrolio`, `azzurro`, `blu`, `indaco`, `viola`, `prugna`, `rosaantico`, `ardesia`, `grigio`), con hex, `TestoNero`, `Sceglibile` (12 sceglibili; `rosso`, `ocra`, `verdeacqua`, `grigio` riservati; `grigio` ha `HexChiaro` `#c4c3bd` oltre a `#d7d7d7`), `HexTestoSuChiaro` e calcolo WCAG (`Contrasto`, `VarianteLeggibile`).
  - Migrazione id legacy (`Inchiostri.MigraIdColore`): `blunotte`→`indaco`, `magenta`→`prugna`, `verdeacqua`→`petrolio`, `grafite`→`ardesia`; id sconosciuto/vuoto/non sceglibile → `blu` (`Predefinito`).
  - `Tavolozza` espone i 12 `ColoreAccento` sceglibili (hover +10% bianco, pressed +20% nero, testo nero o bianco da `TestoNero`). `Tavolozza.Applica` (e `Riapplica` al cambio tema) imposta in `Application.Current.Resources` `AccentoBrush`, `AccentoHoverBrush`, `AccentoPressedBrush`, `AccentoTestoBrush`, `AccentoLinkBrush` (reso leggibile sul fondo attivo) e `SystemAccentColor*`.
- **Navigazione (`MainView.axaml` / `MainView.axaml.cs`)**: sei sezioni con inchiostri fissi (`blu` Home, `viola` Cronologia, `ocra` Sospesi, `terracotta` Statistiche, `verdeacqua` Gestione, `grigio` Impostazioni):
  - *Telefono/touch (`BottomNav`, C2)*: barra a tutta larghezza (altezza 56 + padding safe-area, riserva `SzRiservaNav`), angoli vivi e niente ombra; 6 `Button.nav` a campo pieno del colore di sezione (inattivi `1*` solo icona; attivo `2.8*` con classe `attiva`, icona + nome nel colore di contrasto).
  - *Desktop/web (`Tabs`, `TabsStripTheme` + `TabSezioneTheme`)*: ogni `TabItem` ha una fascia inferiore di 4 px (`FasciaSotto`) del colore di sezione (`BorderBrush`); la tab attiva diventa campo pieno con testo bianco o nero (classe `testo-nero`).
- **Colori degli esiti (`wsa.quiz.app/QuizColors.cs`)**: derivati da `verdeacqua` (`#40a79b`), `ocra` (`#ebaf00`) e `rosso` (`#d6414b`, usato anche per `Danger*` e `Button.danger` con testo nero). Riempimenti/bordi usano i brush pieni (`VerdeBrush`, `AmbraBrush`, `RossoBrush`, `Percentuale`, `Esito`, `HeatmapBordo`); i testi su fondo neutro usano `VerdeTestoBrush`, `AmbraTestoBrush`, `RossoTestoBrush` (`PercentualeTesto`, `EsitoTesto`, `HeatmapTesto`, `TempoRimanente`), pari a `HexTestoSuChiaro` (`#2b7168`, `#836100`, `#b83740`) in chiaro e a `VarianteLeggibile` su `#161616` (`#40a79b`, `#ebaf00`, `#d9535c`) in scuro, ricalcolati via `QuizColors.CollegaCambioTema`.
- **Colore utente su intestazione e titoli**: `HeaderBorder` (`MainView.axaml`) ha fondo neutro `Sfondo`, marchio vettoriale `MarchioQuaestio` (a6-2, anima `TestoPrincipale`) e bordo inferiore di 3 px in `AccentoBrush`; i titoli dei riquadri usano `Border.trattino` (`App.axaml`, bordo sinistro di 4 px in `AccentoBrush`, padding sinistro 7 px).
- **Angoli vivi e niente `BoxShadow`**: in `App.axaml` `ControlCornerRadius` e `OverlayCornerRadius` valgono `0`; rimossi `BoxShadow` e raggi dalle viste, con riquadri bordati da 1 px (`RigaDebole`/`RigaForte`) ed elenchi (Cronologia, Sospesi, Statistiche) a righe separate da filetti di 1 px.

## Decisioni UX consolidate

- **Home unificata** ("Caso A"): materie a sinistra (checkbox), categorie
  filtrate dinamicamente a destra in base alle materie selezionate, opzioni
  in basso (rotazione, cronometro, randomizza, limita a N). Una sola
  schermata copre Quizzone (più materie spuntate), quiz singola materia, per
  categorie, di N domande.
- **Home — barra "Avvia" sticky in alto** (DockPanel.Dock="Top"); resto
  della pagina è una colonna unica scrollabile (Materie, Categorie, Opzioni).
  Solo Categorie ha scroll interno con `MaxHeight=240` (Materie ha 5 voci,
  non serve cap). Niente `BoxShadow` (Trappola 10).
- **Multi-materia con categorie**: chiave `"NomeMateria/Categoria"`. Categorie
  con stesso nome su materie diverse non si confondono.
- **Feedback risposta**: il bottone cliccato si colora rosso/verde, e quello
  con la risposta giusta si colora sempre verde. Pannello con titolo + spiegazione,
  bottone "Prossima domanda".
- **Anti doppio-click**: appena risposto, tutti i bottoni risposta vengono
  disabilitati (`IsEnabled = PuoCliccare`).
- **Cronologia con striscia colorata** a sinistra di ogni riga. Doppio click
  apre il dettaglio domanda-per-domanda; bottone "← Cronologia" per tornare.
  Cronologia auto-refresh dopo un quiz GUI (`MainWindow.OnQuizConcluso`
  chiama `_cronologiaView?.Ricarica()`).
- **Dettaglio cronologia**: bordo verde sulle corrette, rosso sulle sbagliate.
  Per le sbagliate mostra anche la risposta corretta. Per le rotazioni mostra
  "Risposta corretta dopo N tentativi" se >1.
- **Eliminazione cronologia** (step 5):
  - Bottone "Elimina" inline su ogni riga, conferma in-place (max una alla volta).
  - "Svuota cronologia" nell'header con dialog modale (pattern
    `ChiediConfermaAbbandono`, ESC=Annulla, bottone "Sì, cancella tutto"
    `Classes="danger"`, disabilitato quando la lista è vuota).
  - "Elimina questa partita" nel `CronologiaDettaglioView` con conferma
    inline ed evento `EliminazioneRichiesta` che la `CronologiaView` gestisce
    eseguendo l'eliminazione, chiudendo il dettaglio e ricaricando.
- **Conferma Elimina inline (no dialog modali)** sui sospesi: primo click →
  riga mostra "Sicuro? [Sì, elimina] [Annulla]"; secondo conferma. In Avalonia
  12 i `MessageBox.Show` non esistono nativamente.
- **Pausa unificata** (step 6): bottone in alto a destra del Quiz si chiama
  "**Pausa**". Stesso bottone e `ESC` aprono la stessa modale. Tre voci:
  Annulla / Abbandona (`danger`, a sinistra) / Salva e esci (`accent`, a destra).
  Modale 480×210, CenterOwner, no resize, no taskbar. Annulla è il focus di
  default. ESC dentro la modale = Annulla.
- **Tastiera nel quiz** (step 4 + 7):
  - `A/B/C/D` → risponde direttamente (solo se `InAttesaRisposta`).
  - `↑/↓` → highlight su una risposta in attesa (giallo `#FFD500` 3px;
    iterazione UX rispetto alla spec originale che usava bordo accent 2px,
    poco visibile in test pratico).
  - `Invio` → conferma highlight (se presente) o avanza (in feedback).
  - `←/→` → scorre passate già date (banner crema `#FFF8E1` + bottone
    "Torna alla corrente"; i 4 bottoni A/B/C/D ricostruiti con colorazione
    verde/rosso/neutra e `IsEnabled=false`).
  - `Esc` → modale pausa (anche in view-mode).
  - Override `OnKeyDown` con `Focusable=true` e `this.Focus()` in
    `OnAttachedToVisualTree`. Tutti i branch settano `e.Handled = true`.
- **Focus dopo click mouse**: in `QuizView.OnRispostaClick` /
  `OnAvanzaClick` / `OnTornaACorrenteClick` chiama esplicitamente `Focus()`,
  altrimenti dopo un click del mouse il focus resta sul bottone che diventa
  invisibile/disabilitato e i tasti non arrivano più al `OnKeyDown` del Quiz.
- **Modalità "ripasso punti deboli"** (categorie ≥60% errore): **scartata**.

## Note per i prossimi step

### Cronologia + Sospesi
- I wrapper observable in `State/` (`RisultatoCronologiaItem`,
  `SessioneSospesaItem`, `DettaglioRispostaItem`) tengono i colori e la
  formattazione fuori dalla XAML.
- `CronologiaView.Ricarica()` è idempotente e thread-safe nel singolo
  dispatcher; viene chiamata al boot, al click di "Aggiorna", e dalla
  `MainWindow` dopo `SalvaRisultato`.
- `SessioneSospesaItem.InAttesaConfermaEliminazione` è observable; la
  SospesiView toggla questo flag per swappare i bottoni. `OnEliminaClick`
  azzera prima eventuali altre conferme aperte (al massimo una alla volta).
- L'`App.axaml` espone le classi `accent` e `danger`. Per usarle:
  `<Button Classes="accent" Content="..." />`.

### Storage atomico (post code-review PR #1)
- `StorageService` valida i path (anti directory-traversal) tramite
  `Path.GetFullPath` + check `StartsWith`.
- Scritture su file (`SalvaRisultato`, `SalvaPausa`, `SvuotaCronologia`,
  `EliminaRisultato`, `EliminaPausa`) usano `ScriviAtomico` (temp + Move
  con `overwrite:true`).
- Letture (`LeggiFileCondiviso`) usano `FileShare.Read` per consentire letture
  concorrenti.
- `JsonSerializerOptions` ha `MaxDepth=64`. Niente `UnsafeRelaxedJsonEscaping`.
- `Random.Shared` (.NET 6+) sostituisce le istanze statiche `Random` non
  thread-safe in `QuizService` e `SessioneQuiz`.

## Per ripartire

1. Leggi questa pagina (in particolare il riquadro in cima a "Stato attuale",
   che è il riassunto aggiornato).
2. Conferma lo stato: si lavora su **`main`** (nessun branch feature aperto —
   `feature/android` e `feature/preferenze-utente` sono già mersati e
   cancellati), repo GitHub `lufo-336/quaestio`.
3. Candidati per il prossimo step, in ordine di utilità. **La roadmap numerata è
   finita**: quel che resta sono verifiche e rifiniture.
   - **Giro di verifiche a mano sulla GUI desktop**: Step 8 (tastiera vera),
     Step 11 (filtri + export), Step 13 (preferenze), Step 14 (About, icona).
     Sono quattro step chiusi ma mai toccati con le mani. Su Fedora l'app parte,
     quindi si può fare senza Windows.
   - **Bug bottom-nav dopo cold start** (serve device Android collegato) —
     l'unico difetto che l'utente finale vede; sospetta radice `RenderScaling`
     1→3 al boot, cfr. Trappola 17. Nella stessa sessione col telefono si guarda
     anche lo **splash** (fatto il 09/09, mai visto in esecuzione).
   - **Verifiche a mano ancora scoperte**, in ordine di importanza: una
     **partita intera** (risposte, feedback, pausa/ripresa, navigazione fra le
     passate, modalità a tempo, riepilogo) — è il cuore dell'app e non è mai
     stata provata a mano in questa fase; poi **Gestione contenuti** (import,
     nascondi/ripristina sezione) e **Statistiche** (heatmap, drill-down).
   - **Debito minore**: le sezioni "Layout repo" e "Stack" parlano ancora di
     *tre* progetti (da M1 sono cinque); 5 warning di build innocui
     (`TextBox.Watermark` obsoleto, un evento mai usato in `RiepilogoView`,
     tre `AVLN3001`); il binario Mac va firmato **su** un Mac.
4. Nota PR #2 (Facundo Fanti, 14 mag 2026): refactor che ha estratto
   `TabellaViewBase<TItem>`, `PausaDialog`, `ConfermaDialog`, fixato il bug
   timestamp UTC tornando a `DateTime.Now` ovunque, e tentato (senza
   successo) di chiudere Step 8 con `handledEventsToo: true`.
