# Laboratorio di architettura — design

Data: 2026-12-03 · Stato: bozza rivista dopo la review di agy (Hydrogen XHigh), in attesa di approvazione
Mockup: `assets/2026-12-03-lab-architettura/schema-telefono.html` (scelta: variante **A**, diagramma a riquadri e
frecce; per la resa di istanze e client vale §5.2, non il bozzetto).
Si appoggia a: `2026-11-26-laboratorio-codice-design.md` (formato, sessione, archivio del Laboratorio di codice).

## 1. Perché

Il Laboratorio di codice allena a **giudicare codice altrui**. Questo fa lo stesso un livello più su: giudicare
**l'architettura di un sistema** (componenti, servizi, collegamenti) come in una review fra colleghi. Contenuti
**universali, "da lavoro"** (decisione di Luca): pattern di scalabilità, resilienza e accoppiamento validi
ovunque, non il programma di un corso specifico.

Direzione lunga (Luca): accanto arriverà un Laboratorio di **git / version control**, e poi **laboratori misti**
(codice + architettura + git nella stessa esercitazione). Questo design non li costruisce, ma non deve chiudergli
la strada.

## 2. Obiettivi, non-obiettivi, anti-obiettivi

**Obiettivi**
- Una nuova famiglia di schede, **Architettura**, dentro il Laboratorio: scenario + architettura disegnata con
  difetti, attraversata in tre passaggi (§5.2).
- Tre livelli (base, media, alta), varianti per la ripetibilità, risultati in Cronologia e Statistiche come oggi.
- Interfaccia e contenuti it/en (traduzione sovrapposta per scheda).

**Non-obiettivi (v1)**
- Laboratorio git e laboratori misti (fasi successive).
- Disegnare o modificare l'architettura (drag & drop, editor): l'utente **giudica**, non costruisce.
- Simulatore che calcola gli esiti dalle proprietà dei componenti (§6.2: idea per dopo).
- Import di schede di architettura proprie e motore/guida scaricabili dall'app. *(Mia scelta.)*
- Architettura nella console (`wsa.quiz.cli`): solo tollerare i record in cronologia, come per il Lab di codice.
- Refactoring del Laboratorio di codice su "passaggi generici" (approccio 2, scartato: §4).

**Anti-obiettivi**
- "Un quiz con un altro nome": dove possibile la risposta si dà **toccando lo schema**, e le scelte testuali
  rimaste (correzioni, eventi) sono azioni o situazioni concrete dello scenario, non frasi generiche.
- **Chiavi di risposta sbagliate o discutibili**: qui non c'è codice da eseguire, è il rischio principale.
  Un difetto che un architetto esperto contesterebbe ("dipende") insegna il falso.
- Rompere le 45 schede di codice, la cronologia o le pause già salvate.
- IA o internet a runtime (vincolo invariato: tutto precalcolato, offline).

## 3. Vincoli

Gli stessi del Lab di codice (§3 della sua spec): risposte precalcolate e confronto esatto, Avalonia 12,
code-behind + `INotifyPropertyChanged`, compiled bindings con `x:DataType`, angoli vivi, token di `Tokens.axaml`,
trappole in `docs/claude/trappole.md`, dati letti via `IFonteDati`. In più: lo schema deve stare **su un telefono
in verticale** (~320–400 dp, con `AppEnv.ScalaTouch` e tocco minimo 44) **senza scorrimento orizzontale** (andrebbe in
conflitto con lo swipe fra sezioni, trappole 18 e 30) e senza zoom a pizzico.

## 4. Approcci considerati

1. **Seconda famiglia di schede dentro il Laboratorio — scelto (Luca).** "Architettura" compare accanto a
   C#/Python/C/C++; archivio (RisultatoQuiz, Cronologia, Statistiche, Riepilogo, Sospesi) riusato; formato,
   sessione e vista **propri** (§5.5), così le schede di codice non cambiano comportamento. I misti, più avanti,
   saranno schede che concatenano passaggi di famiglie diverse.
2. **Rifondare prima il Laboratorio su passaggi generici.** Misti gratis, ma riscrive formato e sessione di 45
   schede appena verificate per un bisogno che oggi non c'è. Scartato (fix minimi, YAGNI).
3. **Modalità separata** (Quiz | Laboratorio | Architettura). Isolata ma crea un terzo mondo e rende i misti
   più difficili. Scartato.

## 5. Come funziona

### 5.1 Ingresso
In Home, con l'interruttore su **Laboratorio**, il riquadro Linguaggio offre "Architettura" dopo C#, Python,
C/C++ *(mia scelta: zero schermate nuove)*. Livello e "solo non viste / ripassa sbagliate" restano identici. Una
sessione contiene schede di una sola famiglia. In Statistiche la voce è "Architettura · Laboratorio".
**Gestione contenuti**, modalità Laboratorio: riga in sola lettura "Architettura · N incluse", senza import,
eliminazione né "Genera con l'IA". *(Mia scelta.)*

### 5.2 La scheda, lo schema, i tre passaggi
Una scheda = uno **scenario** (servizio reale con numeri: utenti, picchi, volumi, requisiti tipo "non deve mai
fermarsi", "nessun ordine perso") e una **variante** = l'architettura disegnata con i suoi difetti. Tutti e tre i
passaggi lavorano sulla stessa variante.

**Lo schema** (mockup A). Riquadri su una **griglia di 3 colonne**, una casella per componente; frecce fra
riquadri. Ogni riquadro: nome, una riga di dettaglio libero ("in memoria", "Redis") e un **indicatore di istanze**
scritto dall'app dal campo `istanze` ("×2", "1 nodo"; niente indicatore sui componenti di ruolo `client`). Un
componente con più istanze è **un solo riquadro**, non più riquadri affiancati come nel bozzetto. Frecce
**ortogonali o su corsie** fra le righe, che non attraversano i riquadri; ogni freccia ha una **pillola
toccabile** al centro con l'etichetta breve ("sincrono", "coda") e area di tocco ≥ 44. Sono **toccabili riquadri e
frecce** (molti difetti stanno sui collegamenti). Al livello alto lo schema scorre in verticale con la pagina.
Prima di scrivere la vista: **mockup a 10 componenti** su telefono (§6.4).

1. **Prevedi — su un'operazione normale** (decisione di Luca). Nessun guasto qui: l'equivalente del tracciare il
   codice. Lo scenario nomina un'operazione ("un cliente completa un ordine").
   - *Base:* tocca il componente dove l'operazione **salva** il dato (o un altro punto unico e netto del percorso).
   - *Media:* tocca **tutti** i componenti che l'operazione attraversa (insieme esatto).
   - *Alta:* tocca i componenti **nell'ordine** in cui l'operazione li attraversa (come le tessere del Lab di codice).
   - Il percorso deve essere **disegnato senza ambiguità** nello schema (frecce dell'operazione). Nessun secondo
     tentativo; se sbagli si vede il percorso giusto illuminato con una spiegazione breve.
2. **Trova il difetto** — come nel Lab di codice, ma su riquadri e frecce.
   - *Base:* elemento + **tipo di difetto** (vocabolario §5.4).
   - *Media:* elemento + **correzione** fra 3, scritte come **azioni sullo schema** ("+ coda fra Ordini ed Email",
     "sposta le sessioni su Redis", "aggiungi una replica del DB"): una giusta, due trappole plausibili.
   - *Alta:* **review completa**, 2–3 difetti; si segnano più elementi, ognuno col tipo; contatore dei difetti. Sullo
     schema l'elemento segnato ha solo un bordo/segno d'accento; **l'elenco dei segni** (nome elemento + tipo +
     "Rimuovi") sta sotto lo schema, come nel Lab di codice.
   - Seconda possibilità a base e media (indizio + secondo tentativo), poi l'elemento giusto si illumina.
   - **Difetti su più elementi** (catena sincrona, DB condiviso, doppia scrittura): il difetto dichiara un
     **insieme di elementi accettati**; toccarne uno qualsiasi vale come trovato; se si sbaglia si illumina tutto
     l'insieme. Gli insiemi di difetti diversi della stessa variante sono **disgiunti** (verificato dai test).
     Review completa: il difetto conta **una volta**; un secondo segno nello stesso insieme è neutro **solo se ripete
     lo stesso tipo**, con un tipo diverso è un falso allarme. Il contatore conta i segni messi dall'utente.
3. **Rompilo** — 3–4 eventi candidati, legati a **situazioni concrete dello scenario** ("Black Friday, traffico ×10",
   "il servizio Pagamenti risponde in 30 s", "cade un nodo del DB"). Scegli quello che fa emergere il difetto.
   Scelta singola a tutti i livelli; se più eventi espongono, ognuno è giusto, come nel Lab di codice. Dopo la
   risposta, per ogni evento: cosa succede davvero (testo breve precalcolato) e se espone il difetto. Al livello
   alto basta **un** evento che non ne espone nessuno, su un ramo chiaramente sano.

### 5.3 Punteggio e archivio
Come il Lab di codice (§5.3 della sua spec): 1 / ½ / 0 per passo, review completa normalizzata 0..1 (formula al
builder, "segna tutto" non deve convenire), una sessione = un `RisultatoQuiz` con `Modalita` "Laboratorio", un
`DettaglioRisposta` per passaggio.
- `MateriaNome` = "Architettura · Laboratorio"; `Categoria` = etichetta canonica (it) del tipo di difetto;
- `IdDomanda` = `lab:arch:<scheda>:<variante>:<passo>`;
- testi leggibili in Cronologia: l'elemento si descrive per nome ("Database", "Server web → Database").
- **Categoria nelle schede alte** *(mia scelta)*: nel passo 2 la categoria è quella del **primo difetto mancato o
  sbagliato** (se tutti giusti, il più grave); nei passi 1 e 3 il più grave (`difetti[0]`), come nel codice.
- Pausa per scheda come oggi, nello stesso `laboratorio_in_pausa.json` (campi additivi, pause esistenti leggibili).

### 5.4 Vocabolario dei difetti di architettura
Lista fissa **separata** da `TipiDifetto` (es. `TipiDifettoArch`, etichette `Lab_DifettoArch_*` in
`Strings.resx`/`.en.resx`). Rivista dopo la review: niente sintomi (via "collo di bottiglia"), solo cause.

1. **Punto singolo di guasto** — componente non client con una sola istanza da cui dipende un requisito di
   disponibilità.
2. **Chiamate sincrone a catena fra servizi** — un servizio aspetta un altro servizio che ne aspetta un terzo.
3. **Database condiviso fra servizi** — servizi di domini diversi scrivono/leggono lo stesso archivio.
4. **Manca una coda (lavoro asincrono)** — lavoro differibile o a picchi fatto dentro la richiesta.
5. **Stato sul singolo nodo** — sessioni/file/cache locali in un servizio che deve scalare.
6. **Cache assente, mal posizionata o non invalidata.**
7. **Timeout, retry o idempotenza mancanti** — attese infinite, retry che duplicano ordini o pagamenti.
8. **Doppia scrittura incoerente** — un servizio scrive su due archivi/code senza garanzia (es. senza outbox).
9. **Componente interno esposto su internet** — archivio, coda, cache o servizio interno raggiungibile da fuori.
10. **Nessun limite di traffico / contropressione** — niente rate limit né modo di rallentare chi produce.

Confini fra coppie vicine (da scrivere nella guida di generazione con esempi): 2 vs 4 (attesa di un servizio vs
lavoro che non serve fare subito), 1 vs 10 (guasto vs sovraccarico), 4 vs 10, 6 vs 3. Una scheda non usa uno
scenario dove due tipi siano entrambi difendibili per lo stesso elemento.

### 5.5 Integrazione nel codice (lavoro da non dimenticare)
Verificato sul codice il 3/12. **"arch" non entra in `LaboratorioService.Linguaggi`**: quella lista governa anche
caricamento di `SchedaLab`, import utente (`ContenutiUtenteService`, `ValidatoreImportSchede`) e Gestione
contenuti. Serve una voce propria (es. `LaboratorioService.Temi` o un servizio `ArchitetturaService`) e **sessione e
vista separate** (es. `SessioneArchitettura`, `LaboratorioArchitetturaView`). Punti da smistare su "arch":
- `HomeView` (elenco linguaggi del Laboratorio, conteggi, avvio);
- `MainView`: avvio, `OnRiprendiSospesaLab` (oggi una pausa "arch" verrebbe cancellata come orfana),
  `OnRipassaRichiesto` da Statistiche, blocco del cambio lingua (`is QuizView or LaboratorioView`);
- `SessioneSospesaItem` (nome "arch" grezzo in Sospesi);
- `EtichetteContenuti.Categoria` (oggi cerca solo in `TipiDifetto`: le categorie arch resterebbero in italiano);
- `GestioneContenutiView` (riga in sola lettura, §5.1).
Quanto codice condividere (interfaccia comune per `Prepara`/`Conteggi`/ripresa pausa, o duplicazione piccola) è
del builder, purché le schede di codice non cambino comportamento (i test esistenti restano verdi).

### 5.6 Volume e ripetibilità
- Obiettivo come gli altri linguaggi: **15 schede** (5 per livello), 2–4 varianti ciascuna, con traduzione en.
- Dimensioni indicative: base 4–6 componenti e 1 difetto netto; media 6–8 e 1 difetto meno evidente; alta 8–10
  e 2–3 difetti.
- Scenari vari per dominio (e-commerce, streaming, prenotazioni, IoT, pagamenti, social…) e per tipo di difetto:
  nei brief chiedere esplicitamente di non ripetere lo stesso tipo.

## 6. Contenuti: formato, generazione, verifica

### 6.1 Formato
Cartella `laboratorio/arch/`, un JSON per scheda, incorporata/copiata come le altre cartelle del Laboratorio.
Contenuto minimo:
- scheda: `id`, `titolo`, `livello`, `scenario`, `operazione` (testo del passo 1);
- per variante:
  - `componenti`: `id`, `nome`, `dettaglio`, `riga`, `colonna`, `ruolo` (`client`, `ingresso`, `servizio`,
    `archivio`, `coda`, `cache`), `istanze`, `conStato`, `esposto`;
  - `collegamenti`: `id`, `da`, `a`, `etichetta`, `sincrono`, `operazione` (`richiesta`, `lettura`, `scrittura`,
    `pubblicazione`);
  - passo 1: `percorso` (id dei componenti in ordine; base usa il punto indicato, media l'insieme, alta l'ordine),
    `spiegazione`;
  - `difetti` (dal più grave): `elementi` (id componenti/collegamenti accettati), `tipo`, `indizio`,
    `spiegazione`; al livello media `correzioni` (3, una `giusta`);
  - `eventi` (passo 3): `testo`, `esito`, `espone`.

Traduzione: `traduzioni/en/laboratorio/arch/<id>.json` sovrappone **tutti** i testi in linguaggio naturale:
`titolo`, `scenario`, `operazione`, nomi e dettagli dei componenti, etichette dei collegamenti, spiegazioni,
indizi, testi delle correzioni, testi ed esiti degli eventi. Id, ruoli, numeri e struttura restano identici.
*Nomi esatti dei campi al builder.*

### 6.2 Verifica (contro le chiavi sbagliate)
Non c'è un motore che esegue. Tre livelli:
1. **Coerenza strutturale** (unit test in `wsa.quiz.core.tests`): riferimenti esistenti, griglia senza
   sovrapposizioni, tipi e ruoli nei vocabolari, insiemi di difetti disgiunti, esattamente una correzione giusta,
   almeno un evento che espone e uno che non espone, `percorso` fatto di componenti collegati da frecce nell'ordine
   dato, id unici, traduzioni allineate.
2. **Regole di plausibilità** sui ruoli e le operazioni *(mia scelta, riformulate dopo la review)*:
   - punto singolo di guasto → l'elemento ha `istanze: 1` e ruolo diverso da `client`;
   - chiamate sincrone a catena → l'insieme contiene ≥ 2 frecce sincrone consecutive **fra servizi distinti**
     (esclusi client, ingresso e l'ultimo salto verso un archivio);
   - DB condiviso → un `archivio` con frecce entranti da ≥ 2 componenti `servizio` distinti;
   - stato sul nodo → `conStato: true` su un `servizio`;
   - componente interno esposto → `esposto: true` su ruolo `archivio`, `coda`, `cache` o `servizio` non di bordo;
   - doppia scrittura → un `servizio` con ≥ 2 frecce `scrittura`/`pubblicazione` verso archivi o code distinti.
   Coda mancante, cache, timeout/retry/idempotenza e limite di traffico non hanno regola: li copre la review.
   Le regole controllano che il difetto dichiarato sia coerente con lo schema, non che lo schema sia giusto.
3. **Review di un secondo modello** per lotto, con domanda esplicita: "un architetto esperto contesterebbe questo
   difetto, questa correzione o questo esito?" Le schede contestabili si riscrivono, non si difendono.

Un vero simulatore (esiti calcolati dalle proprietà) è un'idea per dopo.

### 6.3 Generazione
Come per il Lab di codice: agy scrive le bozze da un brief e da una guida in `generazione-laboratorio/`
(file dedicato all'architettura, con vocabolario, confini fra tipi e regole), Claude verifica (test + review),
Luca prova a mano. Budget: solo abbonamento Pro / agy, niente API.

### 6.4 Ampiezza del primo piano *(mia scelta)*
Il piano copre, in ordine: mockup a 10 componenti da far vedere a Luca → formato e test → servizio, sessione,
vista e smistamenti (§5.5) → guida di generazione → **primo lotto** (3 schede, una per livello, 2 varianti + en) →
prova a mano di Luca. Le altre 12 schede sono lotti successivi, come per C/C++.

## 7. Lasciato al builder
- Nomi di classi/file e campi JSON; quanto codice condividere con il Lab di codice (§5.5).
- Disegno delle frecce su griglia in Avalonia (instradamento a corsie, incroci), entro i vincoli di §5.2.
- Formula della review completa (come nel codice: "segna tutto" non deve convenire).
- Layout desktop/tablet (il mockup è telefono), nello stile della revisione grafica.
- Come Cronologia e Riepilogo mostrano un passo di architettura (testo; niente schema disegnato in v1).
