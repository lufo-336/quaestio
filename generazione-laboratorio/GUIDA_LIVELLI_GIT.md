# Guida alla generazione dei livelli di Git

> **A cosa serve.** È la guida per chi (persona o IA) scrive nuovi livelli giocabili del
> **Laboratorio di git** in `laboratorio/git/<stage>-<nn>-<id>.json` e configura gli stage in
> `laboratorio/git/stage.json`.
>
> Riferimenti nel repo:
> - Modelli JSON: `wsa.quiz.core/Models/Laboratorio/Git/LivelloGit.cs` (`LivelloGit`, `StageGit`, `CondizioneGit`, `TraduzioneLivelloGit`, `TraduzioneStageGit`)
> - Caricamento e verifica: `wsa.quiz.core/Services/Git/GitLabService.cs`
> - Condizioni: `wsa.quiz.core/Services/Git/ValutatoreCondizioni.cs`
> - Parser e simulatore: `wsa.quiz.core/Services/Git/ParserComandiGit.cs`, `wsa.quiz.core/Models/Laboratorio/Git/RepoSimulato.cs`
> - Test di coerenza e confronto con git vero: `wsa.quiz.core.tests/Git/GitCoerenzaTests.cs`, `GitVeroTests.cs`
> - Specifica di design: `docs/superpowers/specs/2026-12-03-laboratorio-git-design.md`

---

## 1. Struttura della cartella e nomi dei file

La cartella `laboratorio/git/` è **piatta** (il caricamento non è ricorsivo) e contiene:

- `laboratorio/git/stage.json` — array ordinato dei 4 `StageGit`.
- `laboratorio/git/<stage>-<nn>-<id>.json` — un file per livello:
  - `<stage>`: `1`, `2`, `3` o `4` (uguale al campo `"stage"` nel JSON).
  - `<nn>`: numero a due cifre (`01`, `02`, …) coerente con `"ordine"`.
  - `<id>`: identificativo **kebab-case ASCII** (`^[a-z0-9]+(-[a-z0-9]+)*$`), uguale al campo `"id"` e **univoco** in tutto `laboratorio/git/`.

Le traduzioni inglesi sono obbligatorie (verificate da `GitCoerenzaTests`) e stanno in `traduzioni/en/laboratorio/git/<id>.json` e `traduzioni/en/laboratorio/git/stage.json`.

### Schema e vincoli di `stage.json` (`StageGit`)

`laboratorio/git/stage.json` è un array JSON di oggetti `StageGit` con:

| Campo | Tipo | Vincoli (`GitCoerenzaTests`) |
|---|---|---|
| `id` | `string` | Non vuoto e univoco (`"1"`..`"4"`). |
| `ordine` | `int` | `>= 1` e univoco fra tutti gli stage. |
| `nome` | `string` | Non vuoto. |
| `categorie` | `string[]` | Ogni voce deve corrispondere a una categoria esistente in `domande/versioncontrol/versioncontrol_domande.json`. |
| `idDomande` | `string[]` | Ogni id deve esistere fra quelli calcolati da `StorageService.GeneraId` (hash SHA256 esadecimale a 12 caratteri; gli `id` numerici nel JSON delle domande sono ignorati). |

Ogni stage deve avere **almeno 5 domande esistenti collegate** fra `categorie` e `idDomande` (`StageJson_DomandeCollegateEsistono` in `GitCoerenzaTests`).

### Traduzioni inglesi (`traduzioni/en/laboratorio/git/`)

- **Livelli** (`traduzioni/en/laboratorio/git/<id>.json`, modello `TraduzioneLivelloGit`):
  - `titolo` (`string`): non vuoto.
  - `spiegazione` (`string`): non vuoto.
  - `condizioni` (`string[]`, opzionale ma consigliato se ci sono `"testo"` personalizzati): testi delle condizioni **nello stesso ordine** e con lo **stesso numero di elementi** di `LivelloGit.Condizioni` (nessuna stringa vuota), verificato da `Livello_HaTraduzioneEnAllineata` in `GitCoerenzaTests`.
  - Non devono esistere file `.json` senza un livello corrispondente (`TraduzioniEnGit_NessunFileSenzaLivello`).
- **Stage** (`traduzioni/en/laboratorio/git/stage.json`, array di `TraduzioneStageGit`):
  - Ogni voce ha `id` (uguale allo `StageGit.Id`) e `nome` (tradotto, diverso dal `nome` italiano); il numero di stage tradotti deve coincidere con `laboratorio/git/stage.json` (`StageJson_ValidoSePresente`).

---

## 2. Formato JSON di un livello (esempio completo)

```json
{
  "id": "risolvi-conflitto-merge",
  "stage": "2",
  "ordine": 4,
  "titolo": "Risolvi un conflitto",
  "spiegazione": "Entrambi i branch hanno modificato la stessa riga di menu.txt.\nUnisci feature in main, tieni il prezzo aggiornato di feature (14 €) per risolvere il conflitto e chiudi il merge.",
  "preparazione": [
    "crea menu.txt \"Titolo: Menu del giorno|Pizza: 10 €|Coperto: incluso\"",
    "git add menu.txt",
    "git commit -m \"Menu iniziale\"",
    "git switch -c feature",
    "modifica menu.txt 2 \"Pizza: 14 €\"",
    "git add menu.txt",
    "git commit -m \"Aggiorna prezzo\"",
    "git switch main",
    "modifica menu.txt 2 \"Pizza: 12 €\"",
    "git add menu.txt",
    "git commit -m \"Prezzo provvisorio\""
  ],
  "comandiAmmessi": [
    "merge",
    "merge --abort",
    "risolvi",
    "add",
    "commit",
    "commit -m",
    "status"
  ],
  "condizioni": [
    { "tipo": "SuBranch", "argomenti": ["main"] },
    { "tipo": "BranchContieneModifiche", "argomenti": ["main", "C2", "C3"] },
    {
      "tipo": "FileContiene",
      "argomenti": ["menu.txt", "Titolo: Menu del giorno\nPizza: 14 €\nCoperto: incluso", "HEAD"],
      "testo": "menu.txt in HEAD contiene esattamente le 3 righe con Pizza: 14 €"
    },
    { "tipo": "NessunaOperazioneInCorso", "argomenti": [] },
    { "tipo": "Pulito", "argomenti": [] }
  ],
  "soluzione": [
    "git merge feature",
    "risolvi menu.txt 1 loro",
    "git add menu.txt",
    "git commit"
  ],
  "mostraZone": false
}
```

### Campi di `LivelloGit`

| Campo | Tipo | Note |
|---|---|---|
| `id` | `string` | Kebab-case ASCII (`[a-z0-9-]`), unico fra tutti i livelli. |
| `stage` | `string` | Id di uno stage esistente in `stage.json` (`"1"`..`"4"`). |
| `ordine` | `int` | Posizione 1-based dentro lo stage; la coppia `(stage, ordine)` deve essere unica. |
| `titolo` | `string` | Titolo breve (2–5 parole), leggibile anche nella lista compatta su telefono. |
| `spiegazione` | `string` | Testo introduttivo di **2–4 righe** su cosa si impara e sull'obiettivo. Nel primo livello (`1-01`) deve spiegare che nel grafo **la freccia indica il genitore**. |
| `preparazione` | `string[]` | Comandi eseguiti da repository vuoto per costruire lo stato iniziale (ignora `comandiAmmessi`). |
| `comandiAmmessi` | `string[]` | Forme canoniche ammesse nel livello (generano anche i chip sopra la riga di comando). |
| `condizioni` | `CondizioneGit[]` | Tutte valutate insieme: **almeno una falsa all'inizio** e **tutte vere** dopo `soluzione`. |
| `soluzione` | `string[]` | Soluzione di riferimento (1–6 comandi); ogni comando deve avere forma compresa in `comandiAmmessi`. |
| `mostraZone` | `bool` | `true` negli stage 1 e 3 (working directory / staging / HEAD visibili); `false` negli stage 2 e 4 (durante un conflitto la UI mostra comunque le zone). |

---

## 3. Regole progettuali e limiti del simulatore

1. **Una sola cosa nuova per livello.** Non introdurre due concetti o due flussi nuovi insieme; costruisci i livelli in progressione.
2. **Preparazione minima.** Metti nei commit iniziali solo i file e i branch strettamente necessari al concetto del livello: un grafo piccolo sta bene anche su schermo da 320 dp.
3. **Testi brevi.** Titolo corto; `spiegazione` di 2–4 righe che orienti allo stato da raggiungere senza ridurre il livello a copiare un comando alla cieca.
4. **Condizioni selettive (niente scorciatoie).** Scegli le condizioni in modo che risultino tutte vere **solo** raggiungendo l'obiettivo didattico previsto:
   - usa `ModificaAnnullata` per distinguere `git revert` da `git reset`;
   - usa `CommitInStoria` quando serve il commit originale (non una copia `C′`), `BranchContieneModifiche` quando vanno bene anche copie da `rebase`/`cherry-pick` o commit uniti con squash;
   - usa `StoriaLineare` dopo `rebase` o fast-forward per evitare che un `merge` a 3 vie superi il livello;
   - usa `BranchNonContieneModifiche` o `BranchPuntaA` per impedire che vengano portati commit indesiderati o mossi altri branch;
   - nei livelli con **conflitto**, controlla il **contenuto intero** del file atteso con `FileContiene` (tutte le righe unite da `\n`) e il campo `"testo"`, perché `FileContiene` cerca una sottostringa: controllare una sola riga accetterebbe anche la scelta `"entrambi"` o marcatori di conflitto residui;
   - nei livelli di **merge** o **rebase**, blocca la direzione invertita con `BranchPuntaA` sull'altro branch (es. `BranchPuntaA(feature, C2)` o `BranchPuntaA(main, C4)`).
5. **Soluzioni corte.** In genere 1–6 comandi, tutti in `comandiAmmessi`.
6. **Righe tutte diverse nei file (regola obbligatoria).** Il simulatore usa un diff LCS a blocchi mentre `git` vero usa il diff histogram: con righe ripetute dentro lo stesso file `merge` o `rebase` possono allineare diversamente. **Ogni file creato in `preparazione` o modificato nei livelli deve avere righe tutte diverse fra loro.**
7. **Messaggi di commit sempre con `-m` (tranne merge/cherry-pick in conflitto).** **Mai usare `git commit --amend --no-edit` nelle soluzioni** (né nella `preparazione`): `git` vero manterrebbe la vecchia etichetta `C<k>` nel messaggio mentre il simulatore avanza a `C<k+1>`, rompendo il confronto automatico. Usa sempre `git commit --amend -m "..."`.
8. **Conflitti nelle soluzioni.** Nei livelli con conflitto la `soluzione` usa il finto comando `risolvi <file> <n> nostro|loro|entrambi` (dove `<n>` è il numero 1-based del blocco **ancora aperto** nel file), seguito da `git add <file>` e dal comando di chiusura (`git commit` per merge, `git rebase --continue` per rebase, `git cherry-pick --continue` per cherry-pick). Ricorda di includere `"risolvi"` in `comandiAmmessi` e di verificare il file risolto per intero con `FileContiene` + `"testo"`.

---

## 4. Comandi finti e forme di `comandiAmmessi`

### Comandi finti sui file (senza prefisso `git`)

| Comando | Sintassi | Effetto |
|---|---|---|
| `crea` | `crea <file>` oppure `crea <file> "r1|r2|..."` | Crea un nuovo file nella working directory (`|` separa le righe). |
| `modifica` | `modifica <file>` oppure `modifica <file> <n> "testo"` | Senza testo appende `"modifica n. k su <branch>"`; con `<n>` (1-based) sostituisce la riga `<n>`. |
| `elimina` | `elimina <file>` | Elimina `<file>` dalla working directory. |
| `risolvi` | `risolvi <file> <n> nostro|loro|entrambi` | Risolve l'`<n>`-esimo blocco in conflitto **ancora aperto** di `<file>` (equivale ai bottoni del pannello conflitti). |

### Forme valide per `comandiAmmessi` (`GitLabService.FormeComandiValide`)

Il parser (`ParserComandiGit`) assegna a ogni comando una forma canonica; `comandiAmmessi` accetta **solo** queste stringhe esatte (la divisione per stage qui sotto è orientativa: per esempio `restore --staged` compare già nello stage 1):

- **Finti sui file:** `crea`, `modifica`, `elimina`, `risolvi`
- **Stage 1 (base):** `status`, `add`, `commit`, `commit -m`, `log`, `diff`
- **Stage 2 (branch e merge):** `branch`, `branch -d`, `branch -D`, `switch`, `switch -c`, `checkout`, `checkout -b`, `merge`, `merge --abort`
- **Stage 3 (annullare):** `restore`, `restore --staged`, `revert`, `reset`, `reset --soft`, `reset --mixed`, `reset --hard`, `reflog`
- **Stage 4 (storia e riscrittura):** `commit --amend`, `switch --detach`, `rebase`, `rebase --continue`, `rebase --skip`, `rebase --abort`, `cherry-pick`, `cherry-pick --continue`, `cherry-pick --abort`

> **Nota su `commit` vs `commit -m`:** fuori da merge/cherry-pick usa `"commit -m"`; per chiudere un merge con conflitto usa `"commit"`.
> **Nota su `reset` vs `reset --mixed`:** `git reset HEAD~1` produce la forma `"reset"`, mentre `git reset --mixed HEAD~1` produce `"reset --mixed"`. Se vuoi accettare entrambe, mettile entrambe in `comandiAmmessi`.

---

## 5. Vocabolario delle condizioni (`ValutatoreCondizioni`)

Ogni condizione ha `{ "tipo": "<Nome>", "argomenti": [...] }` e il campo opzionale `"testo": "..."`. Gli argomenti sono sempre stringhe (anche i numeri, es. `"3"`).

- **`testo` (opzionale):** se valorizzato, sostituisce il testo generato automaticamente da `ValutatoreCondizioni.Testo`. Va messo **sempre** quando `FileContiene` controlla un testo su più righe (`\n`), altrimenti lo studente vedrebbe la stringa grezza con i ritorni a capo.

| Tipo | Argomenti | Significato |
|---|---|---|
| `SuBranch` | `[b]` | `HEAD` non è staccato ed è sul branch `b`. |
| `HeadStaccato` | `[]` | `HEAD` punta direttamente a un commit. |
| `BranchEsiste` | `[b]` | Il branch `b` esiste. |
| `BranchNonEsiste` | `[b]` | Il branch `b` non esiste. |
| `BranchPuntaA` | `[b, C]` | Il branch `b` punta esattamente al commit `C`. |
| `StessoCommit` | `[r1, r2]` | I due riferimenti (`HEAD`, branch, `C`) risolvono allo stesso commit. |
| `BranchContieneModifiche` | `[b, C1, ...]` | Tutti gli id di modifica elencati sono attivi nella storia raggiungibile da `b` (valgono anche le copie `C′` e gli squash). |
| `BranchNonContieneModifiche` | `[b, C1, ...]` | Nessuna delle modifiche elencate è attiva nella storia raggiungibile da `b`. |
| `CommitInStoria` | `[b, C]` | Il commit esatto `C` (non una copia `C′`) è raggiungibile da `b`. |
| `ModificaAnnullata` | `[b, C]` | Un `revert` attivo delle modifiche di `C` è raggiungibile da `b` (distingue `revert` da `reset`). |
| `StoriaLineare` | `[b]` | Nessun commit raggiungibile da `b` ha più di un genitore (nessun merge commit). |
| `NumeroCommit` | `[b, "n"]` | I commit raggiungibili da `b` (seguendo tutti i genitori) sono esattamente `n`. |
| `Pulito` | `[]` | Nessun conflitto, nessun file non tracciato, modificato o in staging. |
| `InStaging` | `[f]` | Il file `f` ha modifiche in staging (`InStaging` o `ModificatoEInStaging`). |
| `ModificatoNonInStaging` | `[f]` | Il file `f` ha modifiche non ancora in staging (`Modificato` o `ModificatoEInStaging`). |
| `NonTracciato` | `[f]` | Il file `f` esiste solo nella working directory (`NonTracciato`). |
| `FileNonEsiste` | `[f]` | Il file `f` non esiste nella working directory. |
| `FileContiene` | `[f, testo, zona]` | Verifica come sottostringa (`string.Join('\n', righe).Contains(testo)`) che il file `f` nella `zona` (`"lavoro"`, `"staging"` o `"HEAD"`) contenga `testo`. Per controllare l'intero file (es. dopo un conflitto) passa tutte le righe unite da `\n` e imposta `"testo"` sulla condizione. |
| `NessunaOperazioneInCorso` | `[]` | Nessun merge, rebase o cherry-pick aperto né file in conflitto. |

---

## 6. Verifica automatica

Dalla radice del repository esegui tutti i test Git (coerenza strutturale, unicità, risolubilità, confronto con `git` vero e, se presenti, allineamento traduzioni):

```powershell
dotnet test wsa.quiz.core.tests --filter "FullyQualifiedName~Git"
```

---

## 7. Elenco dei livelli dei 4 stage

### Stage 1 — Zone e commit (`mostraZone: true`)
1. `1-01-primo-commit.json` — **Il primo commit** (`add`, `commit -m`; spiega la freccia verso il genitore)
2. `1-02-staging-parziale.json` — **Staging parziale** (`add` selettivo lasciando un file non tracciato)
3. `1-03-correggi-staging.json` — **Correggi lo staging** (`restore --staged` per togliere un file sensibile prima del commit)
4. `1-04-modifica-e-rimuovi.json` — **Rimuovi un file obsoleto** (`elimina`, `diff`, `status`, `add`, `commit -m` atomico)

### Stage 2 — Branch e merge (`mostraZone: false`)
1. `2-01-crea-e-cambia-branch.json` — **Crea e cambia branch** (`switch -c`, `crea`, `add`, `commit -m`)
2. `2-02-merge-fast-forward.json` — **Merge fast-forward** (`switch`, `merge` senza nuovo commit)
3. `2-03-merge-tre-vie.json` — **Merge a tre vie** (`switch`, `merge` pulito con commit di merge)
4. `2-04-risolvi-conflitto-merge.json` — **Risolvi un conflitto** (`merge`, `risolvi`, `add`, `commit`)
5. `2-05-elimina-branch-fuso.json` — **Elimina i branch (-d e -D)** (`branch -d` su fuso e `branch -D` su non fuso)

### Stage 3 — Annullare (`mostraZone: true`)
1. `3-01-scarta-modifiche-restore.json` — **Scarta modifiche con restore** (`restore --staged` + `restore`)
2. `3-02-reset-soft.json` — **Reset --soft: rifai il commit** (`reset --soft HEAD~1`, `add`, `commit -m`)
3. `3-03-reset-mixed.json` — **Reset --mixed: separa il commit** (`reset --mixed HEAD~1`, `restore`, `add`, `commit -m`)
4. `3-04-revert-commit.json` — **Annulla con revert** (`revert` su commit condiviso senza riscrivere la storia)
5. `3-05-recupero-reflog.json` — **Recupera dal reflog** (`reflog` + `reset --hard <rif>` su commit irraggiungibile)

### Stage 4 — Rebase e storia (`mostraZone: false`)
1. `4-01-rebase-lineare.json` — **Rebase lineare** (`switch`, `rebase` su `main`)
2. `4-02-rebase-conflitto.json` — **Rebase con conflitto** (`rebase`, `risolvi`, `add`, `rebase --continue`)
3. `4-03-cherry-pick.json` — **Copia un commit con cherry-pick** (`switch`, `cherry-pick C3`)
4. `4-04-commit-amend.json` — **Correggi con --amend** (`add`, `commit --amend -m`)
5. `4-05-squash-commit.json` — **Squash di più commit** (`reset --soft HEAD~2`, `commit -m`)
6. `4-06-head-staccato.json` — **HEAD staccato e nuovo branch** (stato iniziale già in HEAD staccato su `C3`, salvato con `switch -c hotfix`)
