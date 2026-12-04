# Laboratorio di git — design

Data: 2026-12-03 · Stato: rivista dopo la review di agy (Hydrogen XHigh), in attesa di approvazione ·
Release di riferimento: **v2.4.0** (esce con questo).
Mockup: `assets/2026-12-03-lab-git/mockup-git.html` — scelte di Luca: percorso **1B** (sentiero unico), livello
**2A** (grafo + condizioni ripiegabili + riga di comando fissa), conflitto **3**. Dove questo documento e il mockup
divergono (grafo verticale, ingresso in Home, etichette del conflitto, tastiera) vale il documento.
Si appoggia a: `2026-11-26-laboratorio-codice-design.md`, `2026-12-03-laboratorio-architettura-design.md`.

## 1. Perché

Far **capire visivamente come funziona git e cosa fa ogni comando** (Luca). Le 236 domande a scelta multipla di
Version Control spiegano a parole; qui si **scrivono comandi veri e si vede il grafo cambiare**. Il percorso è a
**stage e livelli consecutivi**; dentro ogni stage ci sono anche le domande dello stesso argomento.

Direzione lunga: stage e situazioni aggiunti un po' alla volta (remote per primo), poi laboratori misti.

## 2. Obiettivi, non-obiettivi, anti-obiettivi

**Obiettivi (v2.4.0)**
- Quattro stage locali: **1 Zone e commit**, **2 Branch e merge** (con conflitti), **3 Annullare**, **4 Rebase e
  storia**; 4–5 livelli ciascuno (≈ 18), it/en.
- Un **git simulato** nell'app (tutte le piattaforme, offline) che esegue i comandi dell'utente e aggiorna il grafo,
  **fedele a git** per i comandi supportati (§5.3).
- Livelli superati con **condizioni sullo stato**, non con una sequenza di comandi (§5.4).
- "Domande dello stage": quiz sulle domande di Version Control collegate allo stage.
- Progresso con sblocco in sequenza, salvato nel percorso Git (§5.6).

**Non-obiettivi (v2.4.0)**
- Remote (`clone`, `fetch`, `pull`, `push`, `origin/*`): stage 5, dopo.
- `stash`, `rebase -i`, `tag`, `bisect`, `rm`, sottomoduli, hook, configurazione, editor di messaggi.
- Modalità sandbox libera; pausa/ripresa di un livello (dura pochi minuti, uscendo si ricomincia). *(Mie scelte.)*
- **Livelli in Cronologia e Statistiche** (decisione di Luca): il progresso sta solo nel percorso Git; in Cronologia
  e Statistiche vanno solo i quiz "Domande dello stage", come qualunque quiz.
- Git nella console (`wsa.quiz.cli`).
- Schede-scenario nuove oltre alle domande esistenti: dopo.

**Anti-obiettivi**
- **Il simulatore insegna il falso** (effetti, rifiuti, nomi dei lati di un conflitto diversi da git vero). È il
  rischio principale → verifica contro git vero (§6.2).
- Frustrazione da tastiera su telefono.
- Livelli "a indovinare il comando" invece che a capire lo stato.
- Rompere gli altri Laboratori, i quiz, la cronologia o le preferenze.

## 3. Vincoli

- Nessun git sul dispositivo, nessuna libreria nativa (WebAssembly e iOS).
- Stack e regole del progetto (Avalonia 12, code-behind, compiled bindings con `x:DataType`, angoli vivi, token).
- Su telefono: **nessuno scorrimento orizzontale** (conflitto con lo swipe fra sezioni, trappole 18 e 30), tastiera
  di sistema che non copre la riga di comando (§5.2).
- Trappole da tenere presenti nella UI: 5, 6, 8, 10, 11, 12, 19, 20, 25, 26, 27, 30 (`docs/claude/trappole.md`).

## 4. Approcci considerati

**Simulatore**: (1) **git simulato in C# nel Core — scelto**: modello puro + interprete, testabile, verificabile
contro git vero sul PC di sviluppo; (2) LibGit2Sharp: nativo, niente WebAssembly/iOS, scartato; (3) stati
precalcolati: contraddice "scrivo io i comandi", scartato.

**Dove sta** (Luca: 1): (1) **voce "Git" nel Laboratorio — scelta**, accanto a C#, Python, C/C++, Architettura;
(2) sezione nuova nella barra di navigazione: 7 voci strette, Git isolato, scartata.

**Correzione** (Luca: 2): (1) grafo identico all'obiettivo: rifiuta strade legittime, scartato; (2) **condizioni
sullo stato — scelto**.

**Archivio** (Luca: A): (A) **progresso solo nel percorso — scelto**; (B) un record per stage: dati poveri; (C) un
record per livello: 18+ sessioni spingono i quiz fuori dalla finestra "ultime 30" di Statistiche e il "troppi
comandi" diventerebbe "sbagliata".

## 5. Come funziona

### 5.1 Ingresso e percorso (mockup 1B)
- **Home, Laboratorio**: "Git" è una voce in più nell'elenco dei linguaggi (dopo Architettura), solo se ci sono
  livelli. Con Git selezionato, le zone Livello e Schede e la barra **Inizia** si nascondono e compare il **sentiero**.
  Le tre linguette in cima al mockup non si fanno. *(Mia scelta.)* `PreferenzeUtente.LabLinguaggio = "git"` ricordato.
- **Sentiero verticale unico**: intestazione per stage (nome, avanzamento "2/5", bottone **Domande dello stage**),
  sotto i livelli come tappe con titolo: ✓ fatto (con il record "3 comandi"), **corrente** evidenziato con **Apri**,
  🔒 bloccato. Niente dicitura "in corso" (non c'è ripresa).
- **Sblocco** *(mia scelta)*: nello stage i livelli si aprono in ordine; lo stage successivo quando il precedente è
  completo; i livelli fatti si rigiocano. Le **Domande dello stage** sono disponibili anche negli stage bloccati (la
  teoria è libera).
- **Domande dello stage**: avvia un normale quiz (`QuizView`, opzioni predefinite: ordine casuale, seconda
  possibilità come da preferenze, senza limite di tempo) su un elenco di domande Version Control definito per stage
  in `stage.json` (§6.1): per categorie e/o per id esplicito. Mappatura iniziale *(mia scelta)*: stage 1 → "Git:
  architettura e zone", "Git: comandi base", "Appendice: commit atomici"; stage 2 → "Branching e merging"; stage 3 →
  "Git: annullare modifiche"; stage 4 → **elenco esplicito di id** delle domande su rebase/storia (oggi ~8, sparse
  fra "Branching e merging" e "Git: annullare modifiche"); se un elenco ha meno di 5 domande il bottone non compare.
  ("Appendice: version history" parla di Google Docs: esclusa.)

### 5.2 Il livello (mockup 2A)
- **Intestazione**: titolo, "Git · Stage 2 · 3/5"; all'apertura una **spiegazione** di 2–4 righe (cosa si impara),
  richiudibile.
- **Grafo**, **verticale** *(mia scelta: orizzontale non sta in 320 dp)*: il commit più recente in alto, come
  `git log --graph`; i branch in colonne nell'ordine di creazione. Commit = riquadro con etichetta **C1, C2…** (niente
  hash) e messaggio breve; **frecce dal figlio al genitore** (decisione di Luca; nel primo livello una riga lo spiega:
  "la freccia indica il genitore"); branch come etichette accanto al commit, **HEAD** come etichetta distinta (sul
  branch, o sul commit se staccata). Commit **irraggiungibili** (es. dopo `reset --hard`) restano visibili **sbiaditi
  e tratteggiati** con la scritta "irraggiungibile" *(mia scelta: mostra che non sono spariti; si recuperano col
  reflog)*. Cresce solo in altezza; scorre con la pagina.
- **Barra delle zone** (da 2C, *mia scelta*): working directory / staging / repository con i file e il loro stato
  (non tracciato, modificato, in staging, in conflitto); visibile negli stage 1 e 3 e durante un conflitto,
  configurabile per livello (`mostraZone`).
- **Condizioni** ripiegabili con spunte che si accendono appena vere + **Vedi esempio** (grafo del risultato della
  soluzione di riferimento, etichettato "un esempio").
- **Riga di comando** fissa in basso: ultime righe di storico (comando + risposta breve, es. "Ora sei su main"),
  campo di testo, **chip** sopra il campo: prima i comandi ammessi nel livello, poi gli argomenti pertinenti (branch,
  file, etichette C, opzioni). Toccare un chip **inserisce** testo senza eseguire e lascia il focus nel campo (per
  `-m ""` il cursore va fra le virgolette). Invio (`Key.Enter`, trappola 8) esegue. **Ricomincia** riporta allo stato
  iniziale. Tasti della vista (Esc ecc.) non devono interferire con la digitazione.
- **Tastiera**: quella di sistema *(mia scelta)*. Durante il livello su telefono la barra di navigazione in basso si
  nasconde e la riga di comando si sposta sopra la tastiera usando l'area occupata riportata da Avalonia
  (`TopLevel.InputPane`); se una piattaforma non la riporta, ripiego al builder (es. `adjustResize` su Android).
- **Comandi finti sui file** (non git, segnati come tali nei chip): `crea <file>`, `modifica <file>`,
  `elimina <file>` (§5.3).
- Comandi sbagliati o fuori stage: il simulatore risponde come git (errore breve e spiegato) o "lo vedrai nello
  stage N"; lo stato non cambia.
- **Fine livello**: appena tutte le condizioni sono vere → pannello "Fatto in N comandi"; se N > soluzione di
  riferimento: "si poteva in M: `…` → `…`". **Avanti** → livello successivo (o torna al sentiero a fine stage).
  Si salva il progresso (§5.6). Niente Riepilogo. Il cambio lingua è bloccato mentre un livello è aperto.

### 5.3 Il git simulato (Core)
**Modello**: commit (etichetta, messaggio, genitori ordinati, istantanea dei file, **insieme di id di modifica**),
branch, HEAD (branch o commit staccato), indice, working directory, **reflog** di HEAD, operazione in corso (merge,
rebase, cherry-pick) con file in conflitto. File = nome + poche righe di testo.

**Contenuto dei file e comandi finti** *(mia scelta)*: i file iniziali e le loro modifiche nella `preparazione` sono
scritti nel JSON del livello (`crea menu.txt "riga1|riga2"`, `modifica menu.txt 2 "Prezzo: 14 €"` = sostituisce la
riga 2). Per l'utente `modifica <file>` senza testo **aggiunge in coda** una riga deterministica
("modifica n. k su <branch>"); `crea <file>` crea un file con una riga; `elimina <file>` lo cancella. Così ogni
modifica dell'utente è riproducibile su git vero. `risolvi <file> <n> nostro|loro|entrambi` (4/12) equivale ai bottoni
del pannello conflitti (§5.5) e serve alle `soluzione` dei livelli con conflitto: `n` = n-esimo blocco **ancora
aperto** del file, da 1.

**Merge riga per riga** (3 vie, rispetto all'antenato comune, a blocchi come diff3): modifiche a righe diverse si
fondono; modifiche diverse alle stesse righe → conflitto su quel blocco. Coincide con git vero.

**Comandi v2.4.0**, con le regole di git da rispettare:
- Stage 1: `git status`; `git add <file>|.`; `git commit -m "…"` (senza `-m` fuori da un merge/cherry-pick in corso
  → errore "specifica -m"); `git log [--oneline] [--all]` (senza `--all` solo la storia raggiungibile da HEAD);
  `git diff [--staged]`.
- Stage 2: `git branch [<nome>]`; `git branch -d <nome>` (rifiuta il branch corrente e quelli non uniti) / `-D`;
  `git switch [-c] <nome>`, `git checkout [-b] <nome>` (rifiutano se modifiche non committate verrebbero perse);
  `git merge <branch>` (fast-forward, merge a 3 vie con commit di merge, conflitto; rifiuta con modifiche locali in
  conflitto); in conflitto: `git add` dei file risolti e `git commit` (senza `-m`, messaggio di merge automatico),
  `git merge --abort`.
- Stage 3: `git restore <file>` (rifiuta i file non tracciati), `git restore --staged <file>` (rifiuta prima del
  primo commit); `git revert <commit>` → **commit nuovo** (etichetta progressiva, messaggio `Revert "…"`) che applica
  la modifica inversa: il commit originale resta nella storia; `git reset [--soft|--mixed|--hard] <rif>` (`--hard`
  non tocca i file non tracciati); riferimenti `HEAD`, `HEAD~n`, `HEAD^`, `HEAD^2` (secondo genitore di un merge),
  etichette C, nomi di branch, `HEAD@{n}`.
- Stage 4: `git rebase <branch>`, in conflitto `git rebase --continue|--skip|--abort` (`git commit` **rifiutato**
  durante un rebase, con l'indicazione di `--continue`); `git cherry-pick <commit>`, in conflitto
  `git cherry-pick --continue|--abort`; `git commit --amend -m "…"` / `--no-edit`; `git reflog` (righe
  `HEAD@{n}: <etichetta> <azione>`); `git switch --detach <commit>` / `git checkout <commit>`.

**Copie**: `rebase` e `cherry-pick` creano copie con etichetta **C3′** (C3″ alla seconda) che **ereditano gli id di
modifica** dell'originale. `revert` **non** è una copia: il commit nuovo registra la modifica annullata. Uno squash
fatto con `reset --soft` + `commit` produce un commit con **l'unione** degli id di modifica; `--amend` conserva gli id
del commit corretto e aggiunge quelli delle nuove modifiche.

**Conflitto durante il rebase**: HEAD è staccato sulla base; i commit successivi non esistono ancora finché non si
continua; se la risoluzione non lascia differenze, `--continue` scarta il commit e prosegue (git 2.56, backend merge: verificato il 4/12; la spec diceva "chiede `--skip`", che era il vecchio backend apply). `rebase` salta anche i commit la cui patch è già nell'upstream (patch-id, "skipped previously applied commit"). `cherry-pick` invece, se la risoluzione non lascia differenze, rifiuta `--continue` come git.

### 5.4 Condizioni
Vocabolario fisso *(il builder può aggiungere voci, sempre con test)*, valutato sullo stato del simulatore, ognuna con
testo leggibile it/en:
- `SuBranch(b)`, `HeadStaccato`, `BranchEsiste(b)`, `BranchNonEsiste(b)`, `BranchPuntaA(b, C)`, `StessoCommit(b1, b2)`;
- `BranchContieneModifiche(b, [C3, C4])` — commit raggiungibili da `b` portano quegli id di modifica, e non annullati
  da un revert successivo raggiungibile (C3 o C3′ valgono uguale);
- `BranchNonContieneModifiche(b, [C5])` — né raggiungibile né presente come modifica attiva;
- `CommitInStoria(b, C)` — il commit stesso (non una copia) è raggiungibile; `ModificaAnnullata(b, C)` — un revert di C
  è raggiungibile (distingue revert da reset);
- `StoriaLineare(b)` — nessun commit di merge raggiungibile; `NumeroCommit(b, n)` — commit raggiungibili da `b`
  seguendo **tutti** i genitori (`rev-list --count`);
- `Pulito` — niente in staging, niente modificato, niente non tracciato; `InStaging(f)`; `ModificatoNonInStaging(f)`;
  `NonTracciato(f)`; `FileNonEsiste(f)`;
- `FileContiene(f, testo, zona)` con zona `lavoro` | `staging` | `HEAD`;
- `NessunaOperazioneInCorso` — nessun merge, rebase o cherry-pick aperto.

Regola di coerenza: **almeno una condizione è falsa all'inizio** (il livello non parte già risolto) e **tutte vere**
dopo la soluzione.

### 5.5 Conflitto (mockup 3)
Banner "Conflitto su N file"; per ogni file in conflitto un pannello con il file intero, le righe comuni una volta
sola e **ogni blocco in conflitto** con i due lati affiancati e i bottoni **Tieni questo lato** (per ciascun lato) e
**Unisci entrambi** (le righe dei due lati del blocco, una sotto l'altra). Etichette dei lati **fedeli al comando**:
- merge: "la tua (main, HEAD)" / "quella di feature";
- rebase: "base: main (HEAD)" / "commit riapplicato: C3 da feature";
- cherry-pick: "la tua (HEAD)" / "commit scelto: C5".
Risolti tutti i blocchi, il file va nella working directory; sotto, il promemoria del passo successivo giusto per
l'operazione (`git add <file>` poi `git commit` / `git rebase --continue` / `git cherry-pick --continue`).

### 5.6 Progresso
File `laboratorio_git.json` nella cartella utente, scritto con le funzioni di `StorageService` che già gestiscono la
persistenza su WebAssembly (`localStorage`) e il controllo dei percorsi: per ogni livello completato il miglior numero
di comandi e la data. Illeggibile o assente → percorso da capo (nessuna ricostruzione dalla Cronologia: i livelli non
ci sono). Nessun `RisultatoQuiz` per i livelli.

### 5.7 Integrazione nel codice (checklist)
- `HomeView` (voce Git, sentiero al posto di Livello/Schede/Inizia, navigazione da tastiera: i nuovi contenitori
  vanno aggiunti all'elenco delle zone di `OnKeyDownTunnel`, trappola 25; niente `GroupName` fisso, trappola 19);
- `MainView`: caricamento dei livelli accanto a `_schedeLab`/`_schedeArch`, apertura della vista del livello,
  ritorno al sentiero, blocco del cambio lingua (`is QuizView or LaboratorioView or LaboratorioArchitetturaView or …`),
  avvio del quiz "Domande dello stage", barra di navigazione nascosta durante un livello su telefono;
- `GestioneContenutiView`: riga in sola lettura "Git · N livelli";
- `StorageService`: lettura/scrittura di `laboratorio_git.json`;
- test esistenti che scorrono `laboratorio/` e `traduzioni/en/laboratorio/` (`LaboratorioCoerenzaTests`,
  `MotoreLaboratorioTests`): escludere `git` come già `arch`;
- niente da fare in `EtichetteContenuti`, `OnRipassaRichiesto`, Statistiche (i livelli non vanno in archivio).

## 6. Contenuti: formato, generazione, verifica

### 6.1 Formato
Cartella **piatta** `laboratorio/git/` (il caricamento non è ricorsivo): `stage.json` (per stage: id, ordine, nome
it/en, domande collegate per categoria e/o id) e un file per livello `<stage>-<nn>-<id>.json` con: `id`, `stage`,
`ordine`, `titolo`, `spiegazione`, `preparazione` (comandi del simulatore, finti compresi, da repository vuoto: stessa
sorgente per stato iniziale e verifica su git vero), `comandiAmmessi` (forme di comando, es. `switch`, `switch -c`,
`commit -m`, `commit --amend`: guidano chip e messaggi "fuori stage"; la `preparazione` li ignora), `condizioni`,
`soluzione`, `mostraZone`. Traduzioni `traduzioni/en/laboratorio/git/`: titolo, spiegazione, testi delle condizioni,
nomi degli stage in `stage.json`.

### 6.2 Verifica
1. **Test unitari del simulatore** per ogni comando e regola di §5.3 (fast-forward, 3 vie, conflitto per blocco,
   reset nei tre modi, revert, rebase con/senza conflitto e `--skip`, cherry-pick, amend, squash, HEAD staccato,
   reflog e `HEAD@{n}`, rifiuti di `branch -d`, `switch`, `restore`, `commit` senza `-m`).
2. **Coerenza dei livelli**: la `preparazione` gira senza errori; almeno una condizione falsa all'inizio, tutte vere
   dopo la `soluzione`; ogni comando della soluzione è in `comandiAmmessi`; id unici; traduzioni allineate.
3. **Confronto con git vero** (test solo-sviluppo): per ogni livello `preparazione` + `soluzione` su un repository
   temporaneo con git vero, **isolato** dalla configurazione dell'utente (`GIT_CONFIG_GLOBAL`/`GIT_CONFIG_NOSYSTEM`,
   `user.name`/`user.email` locali, `init.defaultBranch=main`); i comandi finti diventano scritture di file; i
   messaggi di commit portano l'etichetta C. Si confrontano: branch → etichetta del commit puntato, HEAD, file in
   staging/modificati/non tracciati, contenuto dei file, linearità, conflitti. Più sequenze di comandi di prova oltre
   alle soluzioni. Se git manca il test **fallisce con un messaggio chiaro** (non passa in silenzio: xUnit 2.9 non ha
   skip dinamico); si può escludere con un filtro di categoria in CI.

### 6.3 Generazione
agy scrive i livelli da un brief e da una guida (`generazione-laboratorio/GUIDA_LIVELLI_GIT.md`); Claude verifica con i
test e una review di un secondo modello ("un docente di git troverebbe questo livello fuorviante?"); traduzioni en.

## 7. Lasciato al builder
- Nomi di classi/file, schema JSON esatto, struttura del simulatore, del parser e del diff a blocchi.
- Disposizione del grafo verticale (colonne dei branch, incroci) entro §5.2; layout desktop/tablet.
- Testi esatti dei messaggi del simulatore (brevi, fedeli a git, localizzati).
- Elenco esatto dei livelli per stage entro §5.3 e la guida; elenco esatto degli id delle domande dello stage 4.
