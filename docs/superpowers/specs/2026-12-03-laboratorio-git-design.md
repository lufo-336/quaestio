# Laboratorio di git — design

Data: 2026-12-03 · Stato: bozza, in attesa di approvazione · Release di riferimento: **v2.4.0** (uscirà con questo)
Mockup: `assets/2026-12-03-lab-git/mockup-git.html` — scelte di Luca: percorso **1B** (sentiero unico), livello
**2A** (grafo + condizioni ripiegabili + riga di comando fissa), conflitto **3**.
Si appoggia a: `2026-11-26-laboratorio-codice-design.md` e `2026-12-03-laboratorio-architettura-design.md`.

## 1. Perché

Far **capire visivamente come funziona git e cosa fa ogni comando** (Luca). Le 236 domande a scelta multipla di
Version Control spiegano a parole; qui si **danno comandi veri e si vede il grafo cambiare**. Il percorso è a
**stage e livelli consecutivi**, non a schede pescate a caso; dentro ogni stage ci sono anche le domande dello stesso
argomento.

Direzione lunga: stage e situazioni aggiunti un po' alla volta (remote per primo), poi laboratori misti con codice e
architettura.

## 2. Obiettivi, non-obiettivi, anti-obiettivi

**Obiettivi (v2.4.0)**
- Quattro stage locali: **1 Zone e commit**, **2 Branch e merge** (con conflitti), **3 Annullare**, **4 Rebase e
  storia**; 4–5 livelli ciascuno (≈ 18 livelli), it/en.
- Un **git simulato** nell'app (tutte le piattaforme, offline) che esegue i comandi scritti dall'utente e aggiorna il
  grafo.
- Livelli superati controllando **condizioni sullo stato**, non la sequenza di comandi (§5.4).
- "Domande dello stage": quiz sulle categorie di Version Control collegate allo stage.
- Progresso con sblocco in sequenza; livelli completati in Cronologia e Statistiche.

**Non-obiettivi (v2.4.0)**
- Remote (`clone`, `fetch`, `pull`, `push`, `origin/*`): stage 5, dopo.
- `stash`, `rebase -i`, `tag`, `bisect`, sottomoduli, hook, configurazione.
- Merge **riga per riga**: il simulatore fonde **per file** (§5.3); i livelli evitano i casi in cui git vero
  fonderebbe senza conflitto due modifiche allo stesso file.
- Modalità "sandbox" libera (un livello senza condizioni): facile da aggiungere dopo, non ora. *(Mia scelta.)*
- Pausa/ripresa di un livello: un livello dura pochi minuti; uscendo si perde, si ricomincia. *(Mia scelta.)*
- Git nella console (`wsa.quiz.cli`): solo tollerare i record in cronologia.
- Schede-scenario nuove (oltre alle domande esistenti): dopo.

**Anti-obiettivi**
- **Il simulatore insegna il falso**: un comando che si comporta diversamente da git vero (messaggi, effetti,
  rifiuti). È il rischio principale → verifica contro git vero (§6.2).
- Frustrazione da tastiera su telefono (errori di battitura che bloccano).
- Livelli "a indovinare il comando" invece che a capire lo stato.
- Rompere gli altri Laboratori, la cronologia o le preferenze.

## 3. Vincoli

- Nessun git sul dispositivo; nessuna libreria nativa (deve girare in WebAssembly e su iOS).
- Stack e regole del progetto (Avalonia 12, code-behind, compiled bindings, token, trappole). Su telefono la tastiera
  virtuale non deve coprire la riga di comando.
- Il grafo segue lo stile dello schema di architettura (riquadri, angoli vivi, token).

## 4. Approcci considerati

**Simulatore**
1. **Git simulato scritto in C# nel Core — scelto.** Modello puro (commit, branch, HEAD, indice, file, conflitti) +
   interprete dei comandi. Testabile; verificabile contro git vero sul PC di sviluppo.
2. Libreria git vera (LibGit2Sharp): codice nativo, niente WebAssembly, problemi su iOS. Scartato.
3. Stati precalcolati per ogni comando: contraddice "do io i comandi". Scartato.

**Dove sta nell'app** (scelta di Luca: 1)
1. **Voce "Git" nel Laboratorio — scelta.** Accanto a C#, Python, C/C++, Architettura. Con Git selezionato, in Home al
   posto dei riquadri Livello/Schede compare il percorso degli stage. Riusa interruttore, Cronologia, Statistiche.
2. Sezione nuova nella barra di navigazione: 7 voci strette su telefono, Git isolato dagli altri Laboratori. Scartato.

**Correzione** (scelta di Luca: 2)
1. Grafo finale identico all'obiettivo: rifiuta strade legittime (merge vs rebase). Scartato.
2. **Condizioni sullo stato — scelto** (§5.4).

## 5. Come funziona

### 5.1 Percorso (mockup 1B)
Con il Laboratorio su **Git**, Home mostra un **sentiero verticale unico**: intestazione per ogni stage (nome,
avanzamento "2/5", bottone **Domande dello stage**), sotto i livelli come tappe con titolo: ✓ fatto, evidenziato quello
corrente con **Apri**, 🔒 bloccato.
- **Sblocco** *(mia scelta)*: dentro uno stage i livelli si aprono in ordine; lo stage successivo si apre quando il
  precedente è completo. I livelli fatti si rigiocano quando si vuole.
- **Domande dello stage**: avvia un normale quiz (QuizView esistente) sulle domande di Version Control delle categorie
  collegate allo stage. Mappatura iniziale *(mia scelta, da verificare sulle domande)*: stage 1 → "Git: architettura e
  zone", "Git: comandi base", "Appendice: commit atomici"; stage 2 → "Branching e merging"; stage 3 → "Git: annullare
  modifiche", "Appendice: version history"; stage 4 → le domande che parlano di rebase/storia (filtrate per id o parola
  chiave; se troppo poche, lo stage 4 non mostra il bottone).

### 5.2 Il livello (mockup 2A)
- **Intestazione**: titolo del livello, "Git · Stage 2 · 3/5".
- **Grafo** in alto: commit come riquadri etichettati **C1, C2…** (niente hash), **frecce dal figlio al genitore**
  (decisione di Luca: è come funziona git; nel primo livello una riga lo spiega: "la freccia indica il genitore"),
  branch come etichette accanto al commit, **HEAD** come etichetta distinta (attaccata al branch, o al commit se
  staccata). Sotto ogni commit il messaggio breve.
- **Barra delle zone** (da 2C, *mia scelta*): working directory / staging / repository con i file e il loro stato;
  visibile negli stage 1 e 3 e quando c'è un conflitto, nascosta altrove (attivabile dal livello).
- **Condizioni** (ripiegabili) con spunte che si accendono appena soddisfatte + link **Vedi esempio** (grafo del
  risultato della soluzione di riferimento, etichettato "un esempio").
- **Riga di comando** fissa in basso: ultime righe di storico (comando + risposta breve del simulatore, es. "Ora sei su
  main"), campo di testo, **chip di suggerimento** sopra la tastiera (comandi ammessi nel livello, poi argomenti
  pertinenti: nomi di branch, file, C-etichette, opzioni). Invio esegue. **Ricomincia** riporta allo stato iniziale.
- Comandi sbagliati: il simulatore risponde come git (errore spiegato in breve, es. "branch 'feture' inesistente"),
  lo stato non cambia.
- **Comandi finti sui file** (non git, segnati come tali nei chip): `modifica <file>`, `crea <file>`,
  `elimina <file>` — sostituiscono l'editor.
- **Fine livello**: appena tutte le condizioni sono vere → pannello di esito: "Fatto in N comandi"; se N > lunghezza
  della soluzione di riferimento: "si poteva in M: `…` → `…`". Avanti → livello successivo.

### 5.3 Il git simulato (Core)
Modello: commit (etichetta, messaggio, genitori, istantanea dei file, **id di modifica** per riconoscere le copie),
branch, HEAD (branch o commit staccato), indice (staging), working directory, stato di merge/rebase in corso con file
in conflitto. File = nome + contenuto breve (poche righe di testo).

Comandi v2.4.0 *(mia proposta, il builder può limare le opzioni)*:
- Stage 1: `git status`, `git add <file>|.`, `git commit -m "…"`, `git log [--oneline]`, `git diff [--staged]`;
  finti `modifica`/`crea`/`elimina`.
- Stage 2: `git branch [<nome>]`, `git branch -d|-D <nome>`, `git switch [-c] <nome>`, `git checkout [-b] <nome>`,
  `git merge <branch>` (fast-forward, merge a 3 vie, conflitto), `git merge --abort`.
- Stage 3: `git restore [--staged] <file>`, `git revert <commit>`, `git reset [--soft|--mixed|--hard] <rif>`;
  riferimenti `HEAD`, `HEAD~n`, `HEAD^`, etichette C, nomi di branch.
- Stage 4: `git rebase <branch>`, conflitto durante il rebase con `git rebase --continue|--abort`,
  `git cherry-pick <commit>`, `git commit --amend`, `git reflog`, `git switch --detach <commit>` / `git checkout <commit>`.

**Merge per file**: per ogni file, se è cambiato da un solo lato rispetto all'antenato comune si prende quel lato; se è
cambiato in modo diverso da entrambi → conflitto. Semplificazione dichiarata (§2): i livelli non mettono modifiche di
righe diverse dello stesso file su due rami.

**Copie di commit** (rebase, cherry-pick, revert crea un commit nuovo con modifica inversa): la copia di C3 si
chiama **C3′** e mantiene l'id di modifica di C3.

### 5.4 Condizioni
Vocabolario fisso *(mia proposta, il builder può aggiungere voci)*, valutato sullo stato del simulatore:
- `SuBranch(b)`, `HeadStaccato`, `BranchEsiste(b)`, `BranchNonEsiste(b)`;
- `BranchContieneModifiche(b, [C3, C4])` — il branch raggiunge commit con quegli id di modifica (C3 o C3′ vale uguale);
- `BranchNonContieneModifiche(b, [C5])`;
- `StoriaLineare(b)` — nessun commit di merge raggiungibile da b;
- `BranchPuntaA(b, C)`; `StessoCommit(b1, b2)`;
- `Pulito` — niente in staging né modifiche nella working directory; `InStaging(f)`; `ModificatoNonInStaging(f)`;
- `FileContiene(f, testo)` (es. dopo un conflitto risolto); `NessunMergeInCorso`;
- `NumeroCommit(b, n)` (es. dopo un reset).
Ogni condizione ha un testo leggibile it/en mostrato nella lista ("main contiene le modifiche di C3 e C4").

### 5.5 Conflitto (mockup 3)
Quando `merge`/`rebase`/`cherry-pick` va in conflitto: banner "Conflitto su N file", per ogni file pannello con le due
versioni affiancate (la tua / quella di …) e i bottoni **Tieni la mia**, **Tieni la loro**, **Unisci entrambe**
(concatena le due versioni). Scegliere scrive il file nella working directory; poi servono `git add` e
`git commit` (o `git rebase --continue`), come promemoria sotto i bottoni. `--abort` annulla.

### 5.6 Archivio e progresso
- Livello completato → un `RisultatoQuiz` con `Modalita` "Laboratorio" e un `DettaglioRisposta`:
  `MateriaNome` = "Git · Laboratorio"; `Categoria` = nome canonico (it) dello stage; `IdDomanda` =
  `lab:git:<stage>:<livello>`; `Corretta` = true; `SecondoTentativo` = true se i comandi superano di oltre il doppio la
  soluzione di riferimento *(mia scelta: così Statistiche segnala dove si va a tentoni)*; testo = comandi usati.
  Uscire senza finire non registra nulla.
- **Progresso** in `laboratorio_git.json` nella cartella utente (livelli completati con miglior numero di comandi);
  se manca o è illeggibile si ricostruisce dalla Cronologia (id `lab:git:*`).
- "Ripassa" da Statistiche su "Git · Laboratorio": apre il percorso con evidenziati i livelli con `SecondoTentativo`.

## 6. Contenuti: formato, generazione, verifica

### 6.1 Formato dei livelli
`laboratorio/git/<stage>/<nn>-<id>.json` (oppure un file per stage, al builder). Ogni livello:
`id`, `stage`, `ordine`, `titolo`, `spiegazione` (2–4 righe: cosa si impara, mostrata all'apertura),
`preparazione` (lista di comandi del simulatore, finti compresi, che costruiscono lo stato iniziale da repository
vuoto — così stato iniziale e verifica su git vero usano la stessa sorgente), `comandiAmmessi` (per i chip e per
rifiutare comandi fuori stage con un messaggio "lo vedrai nello stage 4"), `condizioni`, `soluzione` (comandi della
soluzione più corta), `mostraZone` (bool). Traduzioni sovrapposte `traduzioni/en/laboratorio/git/...` per titolo,
spiegazione e testi delle condizioni. Stage: nome, ordine, categorie di domande collegate (in un file `stage.json`).

### 6.2 Verifica (contro il simulatore che insegna il falso)
1. **Test unitari del simulatore** per comando (fast-forward, merge a 3 vie, conflitto, reset tre modi, revert,
   rebase con e senza conflitto, cherry-pick, amend, HEAD staccato, errori).
2. **Coerenza dei livelli**: la `preparazione` gira senza errori, le condizioni sono **false** all'inizio e **vere**
   dopo la `soluzione`, ogni comando della soluzione è in `comandiAmmessi`.
3. **Confronto con git vero** (test solo-sviluppo, saltato se git manca): per ogni livello si eseguono `preparazione`
   + `soluzione` su un repository temporaneo con git vero (i comandi finti diventano scritture di file; i messaggi di
   commit portano l'etichetta C) e si confrontano: branch → messaggio del commit puntato, HEAD, file in staging e
   modificati, contenuto dei file, linearità. Più un insieme di sequenze di comandi di prova oltre le soluzioni.

### 6.3 Generazione
agy scrive i livelli da un brief e da una guida (`generazione-laboratorio/GUIDA_LIVELLI_GIT.md`); Claude verifica con
i test e una review di un secondo modello ("un docente di git troverebbe questo livello fuorviante?"); traduzioni en.
Prima del codice della vista: il mockup è già approvato.

## 7. Lasciato al builder
- Nomi di classi/file, schema JSON esatto, struttura interna del simulatore e del parser.
- Disegno del grafo (disposizione per corsie dei branch, da sinistra a destra in ordine di creazione) nel rispetto
  di §5.2.
- Testi esatti dei messaggi del simulatore (brevi, fedeli a git, localizzati).
- Layout desktop/tablet.
- Elenco esatto dei livelli per stage, entro §5.3 e la guida.
