# Laboratorio di architettura — design

Data: 2026-12-03 · Stato: bozza, in attesa di approvazione
Mockup: `assets/2026-12-03-lab-architettura/schema-telefono.html` (scelta: variante **A**, diagramma a riquadri e frecce).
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
- Una nuova famiglia di schede, **Architettura**, dentro il Laboratorio esistente: scenario + architettura
  disegnata con difetti, attraversata in tre passaggi (§5.2).
- Tre livelli (base, media, alta), varianti per la ripetibilità, risultati in Cronologia e Statistiche come oggi.
- Interfaccia it/en come il resto (traduzione sovrapposta per scheda).

**Non-obiettivi (v1)**
- Laboratorio git e laboratori misti (fasi successive).
- Disegnare o modificare l'architettura (drag & drop, editor): l'utente **giudica**, non costruisce.
- Simulatore che calcola gli esiti a partire dalle proprietà dei componenti (§6.2: idea per dopo).
- Import di schede di architettura proprie (`ContenutiUtente`) e motore scaricabile: dopo. *(Mia scelta.)*
- Architettura nella console (`wsa.quiz.cli`): solo tollerare i record in cronologia, come per il Lab di codice.
- Refactoring del Laboratorio di codice su "passaggi generici" (approccio 2, scartato: §4).

**Anti-obiettivi**
- "Un quiz con un altro nome": la risposta si dà **toccando lo schema**, non scegliendo fra 4 frasi.
  (Cloud Services ha già domande a scelta multipla di tipo "scenario architetturale".)
- **Chiavi di risposta sbagliate o discutibili**: qui non c'è codice da eseguire, quindi è il rischio principale.
  Un difetto che un architetto esperto contesterebbe ("dipende") insegna il falso.
- Rompere le 45 schede di codice, la cronologia o le pause già salvate.
- IA o internet a runtime (vincolo invariato: tutto precalcolato, offline).

## 3. Vincoli

Gli stessi del Lab di codice (§3 della sua spec): risposte precalcolate e confronto esatto, Avalonia 12,
code-behind + `INotifyPropertyChanged`, compiled bindings con `x:DataType`, angoli vivi, token di `Tokens.axaml`,
trappole in `docs/claude/trappole.md`, dati letti via `IFonteDati`. In più: lo schema deve stare **su un telefono
in verticale** (larghezza ~320–400 dp) senza zoom a pizzico.

## 4. Approcci considerati

1. **Seconda famiglia di schede dentro il Laboratorio — scelto (Luca).** Nuovo formato `SchedaArchitettura`,
   "Architettura" come voce accanto a C#/Python/C/C++; ingresso, pausa, punteggio, Cronologia e Statistiche del
   Laboratorio riusati; vista del passaggio nuova (schema disegnato, tocco su riquadri e frecce). Le schede di
   codice non si toccano. I misti, più avanti, saranno schede che concatenano passaggi di famiglie diverse.
2. **Rifondare prima il Laboratorio su passaggi generici.** Misti gratis, ma riscrive formato e sessione di 45
   schede appena verificate per un bisogno che oggi non c'è. Scartato (fix minimi, YAGNI).
3. **Modalità separata** (Quiz | Laboratorio | Architettura). Isolata ma crea un terzo mondo e rende i misti
   più difficili. Scartato.

## 5. Come funziona

### 5.1 Ingresso
In Home, con l'interruttore su **Laboratorio**, il riquadro Linguaggio diventa **Linguaggio / Tema** e offre
"Architettura" dopo C#, Python, C/C++ *(mia scelta: zero schermate nuove)*. Livello e "solo non viste / ripassa
sbagliate" restano identici. Una sessione contiene schede di una sola famiglia (niente misti in v1).
In Statistiche la voce è "Architettura · Laboratorio".

### 5.2 La scheda e i tre passaggi
Una scheda = uno **scenario** (servizio reale con numeri: utenti, picchi, volumi, requisiti tipo "non deve mai
fermarsi", "nessun ordine perso") e una **variante** = l'architettura disegnata con i suoi difetti. Tutti e tre i
passaggi lavorano sulla stessa variante.

Lo schema (mockup A): riquadri su una **griglia di 3 colonne** e frecce fra riquadri. Ogni riquadro ha nome e una
riga di dettaglio ("1 nodo", "×2", "in memoria"); ogni freccia può avere un'etichetta breve ("sincrono", "coda").
Sono **toccabili sia i riquadri sia le frecce** (molti difetti stanno sui collegamenti). L'app disegna lo schema
dai dati, niente immagini. Al livello alto lo schema può superare lo schermo: scorre in verticale con la pagina.

1. **Prevedi** — dallo scenario, un evento ("Black Friday: traffico ×10", "cade un nodo", "rete lenta fra A e B").
   *(Mia proposta, ricalca la progressione del Lab di codice:)*
   - *Base:* tocca il componente che cede per primo.
   - *Media:* tocca il componente + scegli il sintomo visibile all'utente (es. "sito lento", "sito fermo",
     "ordini persi", "dati incoerenti"; vocabolario fisso).
   - *Alta:* tocca i componenti **nell'ordine** in cui cedono (cascata), come le tessere del Lab di codice.
   - Nessun secondo tentativo; se sbagli si vede la risposta giusta con una spiegazione breve.
2. **Trova il difetto** — come nel Lab di codice, ma su riquadri/frecce.
   - *Base:* elemento + **tipo di difetto** (vocabolario §5.4).
   - *Media:* elemento + **correzione** fra 3 (una giusta, due trappole plausibili: es. "scala in verticale" quando
     serve una coda).
   - *Alta:* **review completa**, 2–3 difetti, si segnano più elementi col tipo; contatore dei difetti; falsi allarmi
     tolgono punti.
   - Seconda possibilità a base e media (indizio + secondo tentativo), poi l'elemento giusto si illumina.
   - **Difetti che coinvolgono più elementi** (catena sincrona, DB condiviso, doppia scrittura) *(mia scelta)*: il
     difetto dichiara un **insieme di elementi accettati**; toccarne uno qualsiasi vale come trovato. Se si sbaglia,
     si illumina tutto l'insieme. Nella review completa conta come **un** difetto: un secondo tocco nello stesso
     insieme non dà punti e non è un falso allarme.
3. **Rompilo** — 3–4 eventi candidati; scegli quello che fa emergere il difetto (al livello alto: almeno uno).
   Dopo la risposta, per ogni evento: cosa succede davvero (testo breve precalcolato) e se espone il difetto.
   Scelta singola a tutti i livelli; se più eventi espongono, ognuno è una risposta giusta, come nel Lab di codice.
   *(Mia scelta.)*

### 5.3 Punteggio e archivio
Identici al Lab di codice (§5.3 della sua spec): 1 / ½ / 0 per passo, review completa normalizzata 0..1, una
sessione = un `RisultatoQuiz` con `Modalita` "Laboratorio", un `DettaglioRisposta` per passaggio.
- `MateriaNome` = "Architettura · Laboratorio"; `Categoria` = etichetta canonica (it) del tipo di difetto;
- `IdDomanda` = `lab:arch:<scheda>:<variante>:<passo>`;
- testi leggibili in Cronologia: l'elemento toccato si descrive per nome ("Database (1 nodo)",
  "Server web → Database").
- Pausa per scheda come oggi, nello stesso file `laboratorio_in_pausa.json` (campi additivi).

### 5.4 Vocabolario dei difetti di architettura
Lista fissa separata da `TipiDifetto` del codice (etichette `Lab_DifettoArch_*` in `Strings.resx`/`.en.resx`).
Bozza approvata da Luca come punto di partenza:

1. Punto singolo di guasto
2. Collo di bottiglia
3. Catena di chiamate sincrone
4. Database condiviso fra servizi
5. Manca una coda / buffer
6. Stato sul singolo nodo (non scala orizzontalmente)
7. Cache assente o nel posto sbagliato
8. Niente timeout / retry
9. Doppia scrittura incoerente
10. Componente esposto direttamente su internet

Il builder può affinarla dopo il primo lotto, come è successo con `FlussoControllo` nel codice.

### 5.5 Volume e ripetibilità
- Obiettivo come gli altri linguaggi: **15 schede** (5 per livello), 2–4 varianti ciascuna, con traduzione en.
- **Primo lotto** per provare tutto: 3 schede (una per livello) con 2 varianti. *(Mia scelta.)*
- Dimensioni indicative: base 4–6 componenti e 1 difetto netto; media 6–8 e 1 difetto meno evidente; alta 8–10
  e 2–3 difetti.
- Scenari vari per dominio (e-commerce, streaming, prenotazioni, IoT, pagamenti, social…) e per tipo di difetto:
  nei brief chiedere esplicitamente di non ripetere lo stesso tipo (lezione dei "Confine" del Lab di codice).

## 6. Contenuti: formato, generazione, verifica

### 6.1 Formato
Cartella `laboratorio/arch/`, un JSON per scheda, incorporata/copiata come le altre cartelle del Laboratorio.
Contenuto minimo: id, titolo, livello, scenario; per variante: componenti (id, nome, dettaglio, riga, colonna,
**istanze**, **conStato**, **esposto**), collegamenti (id, da, a, etichetta, **sincrono**), evento del passo 1 con risposta (componente / sintomo / ordine) e spiegazione,
difetti (elemento = id componente o id collegamento, tipo, indizio, spiegazione, correzioni per il livello media),
eventi del passo 3 con esito ed `espone`. Traduzione: `traduzioni/en/laboratorio/arch/<id>.json` sovrappone i
testi (titolo, scenario, nomi/dettagli, spiegazioni, eventi); id e struttura restano identici.
*Schema esatto al builder.*

### 6.2 Verifica (contro le chiavi sbagliate)
Non c'è un motore che esegue. Tre livelli:
1. **Coerenza strutturale** (unit test in `wsa.quiz.core.tests`, come per le schede di codice): riferimenti a
   componenti/collegamenti esistenti, griglia senza sovrapposizioni, tipi nei vocabolari, esattamente una
   correzione giusta, almeno un evento che espone e uno che non espone, id unici, traduzioni allineate.
2. **Regole di plausibilità** *(mia scelta)*: le proprietà di §6.1 (istanze, conStato, esposto, sincrono) sono
   **obbligatorie**. Il numero di istanze lo mostra l'app ("×2", "1 nodo") dal campo `istanze`; il `dettaglio` è
   testo libero e non ripete il conteggio, così testo e dato non possono contraddirsi. Regole nei test solo dove il
   criterio è netto:
   - punto singolo di guasto → l'elemento ha `istanze: 1` ed è sul percorso dal client;
   - catena sincrona → l'insieme contiene ≥ 2 frecce sincrone consecutive;
   - DB condiviso → un componente dati con frecce entranti da ≥ 2 servizi diversi;
   - stato sul nodo → `conStato: true` e `istanze > 1` (o dietro un load balancer);
   - esposto su internet → `esposto: true` e freccia diretta dal client;
   - doppia scrittura → un servizio con ≥ 2 frecce di scrittura verso archivi diversi.
   Collo di bottiglia, manca una coda, cache, timeout/retry non hanno una regola: li copre solo la review (punto 3).
3. **Review di un secondo modello** per lotto, con domanda esplicita: "un architetto esperto contesterebbe questo
   difetto o questa correzione?" Le schede contestabili si riscrivono, non si difendono.

Un vero simulatore (esiti calcolati dalle proprietà) è un'idea per dopo, se le regole al punto 2 si rivelano
utili.

### 6.3 Generazione
Come per il Lab di codice: agy scrive le bozze da un brief e da una guida in `generazione-laboratorio/`
(nuova sezione o file dedicato all'architettura), Claude verifica (test + review), Luca prova a mano.
Budget: solo abbonamento Pro / agy, niente API.

### 6.4 Ampiezza del primo piano *(mia scelta)*
Il piano di implementazione copre l'infrastruttura (formato, test, sessione, vista, ingresso, archivio), la guida di
generazione e il **primo lotto** (3 schede × 2 varianti + en), e si ferma alla prova a mano di Luca. Le altre 12
schede sono lotti successivi, come per C/C++.

## 7. Lasciato al builder
- Nomi di classi/file; quanto riusare di `SessioneLaboratorio` (estenderla o affiancarle una sessione per
  l'architettura) e di `LaboratorioView`, purché le schede di codice non cambino comportamento.
- Come disegnare frecce su griglia in Avalonia (Canvas + `Line`/`Path` sopra una `Grid`), area di tocco delle
  frecce abbastanza grande per il dito, frecce che si incrociano.
- Schema JSON esatto, formula della review completa (come nel codice: "segna tutto" non deve convenire).
- Layout desktop/tablet (il mockup è telefono), nello stile della revisione grafica.
- Come Cronologia/Riepilogo mostrano un passo di architettura (testo; niente schema disegnato in v1).
