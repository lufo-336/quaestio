# Laboratorio di git — piano di implementazione

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** aggiungere al Laboratorio la voce "Git": un git simulato nel Core, ~18 livelli in 4 stage su un sentiero con sblocco, condizioni sullo stato, conflitti risolvibili, domande dello stage; poi release v2.4.0.

**Architecture:** simulatore puro in `wsa.quiz.core` (`RepoSimulato` + parser + diff a blocchi), livelli JSON in `laboratorio/git/` caricati da `GitLabService`, progresso in `laboratorio_git.json`; UI: controllo `GrafoGit` (verticale), vista `LivelloGitView`, sentiero `PercorsoGit` dentro `HomeView`. Nessun `RisultatoQuiz` per i livelli.

**Tech Stack:** .NET 10, Avalonia 12.0.2, xUnit 2.9; git vero solo nei test di sviluppo.

**Spec:** `docs/superpowers/specs/2026-12-03-laboratorio-git-design.md` (§n qui sotto rimanda lì: leggerla prima di ogni task).

**Branch:** `feature/lab-git` da `main`. Commit e push a ogni task.

## Global Constraints

- I test esistenti restano verdi a ogni task (`dotnet test wsa.quiz.core.tests`, oggi 313).
- Id tema `"git"` (`GitLabService.IdTema`), nome "Git"; cartella **piatta** `laboratorio/git/` (`stage.json` + `<stage>-<nn>-<id>.json`); traduzioni `traduzioni/en/laboratorio/git/`.
- Il simulatore deve comportarsi come git vero per i comandi di spec §5.3 (effetti, rifiuti, nomi dei lati): nel dubbio, git vero vince.
- Etichette dei commit `C1, C2…`, copie `C3′`/`C3″` (carattere U+2032/U+2033); niente hash.
- Frecce del grafo **dal figlio al genitore**; grafo verticale, più recente in alto; nessuno scorrimento orizzontale.
- Ogni stringa visibile in `Strings.resx` + `Strings.en.resx`, prefisso `Git_`.
- Nessun `RisultatoQuiz` per i livelli; nessun tocco a `EtichetteContenuti`, `OnRipassaRichiesto`, Statistiche.
- Trappole UI: 5, 6, 8, 10, 11, 12, 19, 20, 25, 26, 27, 30 (`docs/claude/trappole.md`).

## Review Focus

- **Rebase in conflitto:** lati etichettati "base: main (HEAD)" / "commit riapplicato: C3"; `git commit` rifiutato; `--continue` scarta il commit quando la risoluzione non lascia differenze (come git 2.56). → test in Task 4.
- **Riga di comando sporca** (virgolette non chiuse, spazi doppi, maiuscole `Git`, comando vuoto, opzioni sconosciute): messaggio d'errore, nessuna eccezione, stato invariato. → test in Task 1 (`Parser_InputSporco_*`).
- **File di progresso rovinato** o assente: percorso da capo, nessun crash; su WebAssembly il progresso sopravvive al ricaricamento. → test in Task 6, prova nel browser in Task 11.
- **Telefono con tastiera aperta:** la riga di comando e i chip restano visibili; la barra in basso è nascosta durante il livello. → prova `adb` in Task 11.
- **Livelli contro git vero:** ogni soluzione dà su git vero lo stesso stato del simulatore. → Task 7.

---

### Task 1: Modello del repository, parser, comandi dello stage 1
- [x] Fatto 2026-12-03 (agy): file `wsa.quiz.core/Models/Laboratorio/Git/CommitSim.cs`, `wsa.quiz.core/Models/Laboratorio/Git/EsitoComando.cs`, `wsa.quiz.core/Models/Laboratorio/Git/RepoSimulato.cs`, `wsa.quiz.core/Services/Git/ParserComandiGit.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx`, `wsa.quiz.core.tests/Git/ParserComandiGitTests.cs`, `wsa.quiz.core.tests/Git/SimulatoreStage1Tests.cs` — verifica (Claude): `dotnet test wsa.quiz.core.tests` 359/359 verdi (46 nuovi Git)

**Files:**
- Create: `wsa.quiz.core/Models/Laboratorio/Git/RepoSimulato.cs` (stato + `Esegui`), `CommitSim.cs`, `EsitoComando.cs`
- Create: `wsa.quiz.core/Services/Git/ParserComandiGit.cs`
- Modify: `Strings.resx`/`.en.resx` (messaggi `Git_Msg_*`)
- Test: `wsa.quiz.core.tests/Git/SimulatoreStage1Tests.cs`, `ParserComandiGitTests.cs`

**Interfaces — Produces:**
- `CommitSim { string Etichetta; string Messaggio; IReadOnlyList<string> Genitori; IReadOnlyDictionary<string, IReadOnlyList<string>> File; IReadOnlySet<string> Modifiche; IReadOnlySet<string> Annullate }` (id di modifica: uno nuovo per ogni commit con cambiamenti; `Annullate` li usa il revert del Task 3).
- `EsitoComando { bool Ok; string Messaggio; bool StatoCambiato }`.
- `RepoSimulato`: `EsitoComando Esegui(string riga)`; letture `IReadOnlyDictionary<string, CommitSim> Commit`, `IReadOnlyDictionary<string, string> Branch` (nome → etichetta), `string? HeadBranch`, `string? HeadCommit` (risolto), `bool HeadStaccato`, `IReadOnlyDictionary<string, IReadOnlyList<string>> Lavoro`, `Indice`, `StatoFile(string f) → StatoFileGit { NonTracciato, Modificato, InStaging, ModificatoEInStaging, InConflitto, Pulito }`, `IReadOnlyList<string> Raggiungibili(string rif)`, `string? Risolvi(string rif)` (etichetta o null), `IReadOnlyList<string> Reflog`, `OperazioneGit Operazione { Nessuna, Merge, Rebase, CherryPick }`.
- Repository nuovo = già inizializzato, branch `main` senza commit (niente `git init` in v2.4.0).
- `ParserComandiGit.Analizza(string riga) → ComandoGit? { string Verbo; IReadOnlyList<string> Opzioni; IReadOnlyList<string> Argomenti; string Forma }` (+ errore); `Forma` = verbo + opzione che lo qualifica (`"commit -m"`, `"switch -c"`, `"switch"`, `"modifica"`), usata da `comandiAmmessi`. Accetta `git` iniziale obbligatorio per i comandi git, virgolette doppie, spazi multipli; comandi finti `crea|modifica|elimina` senza `git`.
- Comandi: `status`, `add <file>|.`, `commit -m`, `log [--oneline] [--all]`, `diff [--staged]`; finti: `crea <file> ["r1|r2"]`, `modifica <file> [<n> "testo"]` (senza testo aggiunge in coda "modifica n. k su <branch>"), `elimina <file>` (spec §5.3).

- [ ] **Step 1: Test che falliscono**, almeno: `Commit_PrimoCommit_CreaC1SuMain`, `Add_FileNonTracciato_VaInStaging`, `Commit_SenzaM_FuoriDaMerge_Errore`, `Commit_NienteInStaging_Errore`, `Log_SenzaAll_SoloRaggiungibili`, `Status_DescriveZone`, `Modifica_SenzaTesto_AggiungeRigaDeterministica`, `Parser_InputSporco_VirgoletteAperte_Errore`, `Parser_InputSporco_SpaziEMaiuscole`, `Parser_ComandoVuoto_Errore`, `Parser_Forma_CommitM`.
- [ ] **Step 2:** `dotnet test wsa.quiz.core.tests --filter "FullyQualifiedName~Git"` → FAIL.
- [ ] **Step 3:** implementare.
- [ ] **Step 4:** verde; suite intera verde.
  - Da riprendere (7/12, Fedora senza memoria per la build wasm): browser — Lab → Git → livello 1 (`git add README.md`, `git commit -m "Primo commit"`), F5, il record "2 comandi ✓" deve restare e il livello 2 essere aperto; adb con tastiera aperta — la riga di comando deve stare subito sopra la tastiera (dubbio di agy: margine contato due volte, `RootDock.Margin` + `ComandoDock.Margin`; se sì azzerare il margine in basso di RootDock quando `InputPane` è aperto), controllare come appare il lucchetto 🔒 sul telefono, swipe intatto fuori dal livello.
- [ ] **Step 5:** Commit `feat(git): modello del repository simulato e comandi base`.

### Task 2: Branch, merge riga per riga, conflitti (stage 2)
- [x] Fatto 2026-12-03 (agy): file `wsa.quiz.core/Services/Git/FusioneRighe.cs`, `wsa.quiz.core/Models/Laboratorio/Git/RepoSimulato.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx`, `wsa.quiz.core.tests/Git/FusioneRigheTests.cs`, `wsa.quiz.core.tests/Git/SimulatoreStage2Tests.cs`, `wsa.quiz.core.tests/Git/SimulatoreStage1Tests.cs` — verifica (Claude): `FusioneRighe` corretto (unione dei conflitti separati da ≤3 righe, confronto con `git merge-file` su 12.000 casi), test dei conflitti vicini/lontani; `dotnet test wsa.quiz.core.tests` 388/388 verdi

**Files:**
- Create: `wsa.quiz.core/Services/Git/FusioneRighe.cs` (diff3 a blocchi)
- Modify: `RepoSimulato.cs`
- Test: `wsa.quiz.core.tests/Git/FusioneRigheTests.cs`, `SimulatoreStage2Tests.cs`

**Interfaces — Produces:**
- `FusioneRighe.Fondi(IReadOnlyList<string> base, IReadOnlyList<string> nostro, IReadOnlyList<string> loro) → RisultatoFusione { bool Conflitto; IReadOnlyList<BloccoFusione> Blocchi }`, `BloccoFusione { IReadOnlyList<string>? Comune; IReadOnlyList<string>? Nostro; IReadOnlyList<string>? Loro }` (comune oppure conflitto).
- `RepoSimulato.FileInConflitto : IReadOnlyDictionary<string, IReadOnlyList<BloccoFusione>>`; `EtichettaLatoNostro`, `EtichettaLatoLoro` (testi di spec §5.5 per l'operazione corrente); `RisolviBlocco(string file, int indiceBlocco, SceltaBlocco scelta)` con `SceltaBlocco { Nostro, Loro, Entrambi }` → quando tutti risolti il file va nella working directory.
- Comandi: `branch [<n>]`, `branch -d|-D`, `switch [-c]`, `checkout [-b]`, `merge <b>`, `merge --abort`; `commit` senza `-m` ammesso solo con merge in corso (messaggio "Merge branch '<b>'").

- [ ] **Step 1: Test che falliscono**, almeno: `Fondi_RigheDiverse_NessunConflitto`, `Fondi_StesseRighe_Conflitto`, `Fondi_UnLatoSolo_PrendeQuelLato`, `Merge_FastForward_SpostaSoloEtichetta`, `Merge_TreVie_CommitConDueGenitori`, `Merge_Conflitto_FileInConflittoEOperazioneMerge`, `Merge_Conflitto_RisoltoAddCommit_Chiude`, `Merge_Abort_RipristinaStato`, `BranchD_SuBranchCorrente_Rifiuta`, `BranchD_NonUnito_Rifiuta_DMaiuscola_Cancella`, `Switch_ModificheCheSiPerderebbero_Rifiuta`, `RisolviBlocco_Entrambi_RigheComuniUnaVolta`.
- [ ] **Step 2–4:** FAIL → implementare → verde (anche suite intera).
- [ ] **Step 5:** Commit `feat(git): branch, merge a 3 vie riga per riga e conflitti`.

### Task 3: Annullare (stage 3)
- [x] Fatto 2026-12-04 (agy): file `wsa.quiz.core/Models/Laboratorio/Git/RepoSimulato.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx`, `wsa.quiz.core.tests/Git/SimulatoreStage3Tests.cs` — verifica (Claude): diff di RepoSimulato letto (merge a 3 vie estratto in `FondiAlberiTreVie` senza cambi); `dotnet test wsa.quiz.core.tests` 407/407 verdi (19 nuovi). Revert in conflitto rifiutato (non in spec)

**Files:** Modify `RepoSimulato.cs`; Test `wsa.quiz.core.tests/Git/SimulatoreStage3Tests.cs`

**Interfaces — Produces:** riferimenti `HEAD`, `HEAD~n`, `HEAD^`, `HEAD^2`, etichette C (anche `C3′`), branch, `HEAD@{n}` in `Risolvi`; comandi `restore <f>`, `restore --staged <f>`, `revert <c>` (commit nuovo, `Annullate` = modifiche di c, messaggio `Revert "<msg>"`), `reset --soft|--mixed|--hard <rif>` (default `--mixed`), `reflog`. Commit irraggiungibili restano in `Commit` (servono al grafo "irraggiungibile").

- [ ] **Step 1: Test che falliscono**, almeno: `Restore_FileNonTracciato_Rifiuta`, `RestoreStaged_PrimaDelPrimoCommit_Rifiuta`, `Revert_CreaCommitNuovo_OriginaleResta`, `ResetSoft_LasciaInStaging`, `ResetMixed_LasciaInLavoro`, `ResetHard_NonToccaNonTracciati`, `Risolvi_HeadTildeECaret2`, `Reflog_ElencaMovimentiEHeadAt`, `ResetHard_PoiResetHeadAt1_Recupera`.
- [ ] **Step 2–4:** FAIL → implementare → verde.
- [ ] **Step 5:** Commit `feat(git): restore, revert, reset e reflog`.

### Task 4: Rebase, cherry-pick, amend, HEAD staccato (stage 4)
- [x] Fatto 2026-12-04 (agy): file `wsa.quiz.core/Models/Laboratorio/Git/RepoSimulato.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx`, `wsa.quiz.core.tests/Git/SimulatoreStage4Tests.cs` — verifica (Claude): aggiunti `git branch <nome> <partenza>`, salto delle patch già nell'upstream (patch-id) e `rebase --continue` senza differenze = commit scartato (git 2.56, non "chiede --skip"); corretto `FusioneRighe` (una modifica di un lato fra due conflitti li tiene separati); confronto casuale col rebase di git vero: 0/300 e 6/1800 differenze, tutte con righe ripetute (git usa il diff histogram); `dotnet test wsa.quiz.core.tests` 434/434 verdi

**Files:** Modify `RepoSimulato.cs`; Test `wsa.quiz.core.tests/Git/SimulatoreStage4Tests.cs`

**Interfaces — Produces:** `rebase <b>` (copie `C′` con le stesse `Modifiche`), `rebase --continue|--skip|--abort`; `cherry-pick <c>` + `--continue|--abort`; `commit --amend -m "…"` / `--no-edit` (spec §5.3: id del commit corretto + nuove modifiche); `switch --detach <c>`, `checkout <c>`; squash via `reset --soft` + `commit` = unione degli id.

- [ ] **Step 1: Test che falliscono**, almeno: `Rebase_SenzaConflitto_StoriaLineareECopieConStesseModifiche`, `Rebase_Conflitto_HeadStaccatoSullaBase`, `Rebase_Conflitto_EtichetteLati` (Nostro = "base: main (HEAD)", Loro = "commit riapplicato: C3 da feature"), `Rebase_Conflitto_CommitRifiutato`, `Rebase_RisoluzioneSenzaDifferenze_ContinueChiedeSkip`, `Rebase_Abort_RipristinaTutto`, `CherryPick_CopiaC5Primo`, `CherryPick_Conflitto_ContinueAbort`, `Amend_NoEdit_ConservaModifiche`, `Squash_ResetSoftCommit_UnioneModifiche`, `Detach_HeadStaccato`.
- [ ] **Step 2–4:** FAIL → implementare → verde.
- [ ] **Step 5:** Commit `feat(git): rebase, cherry-pick, amend e HEAD staccato`.

### Task 5: Condizioni, livelli, stage, servizio di caricamento
- [x] Fatto 2026-12-04 (agy): file `wsa.quiz.core/Models/Laboratorio/Git/ProgressoGit.cs`, `wsa.quiz.core/Models/Laboratorio/Git/LivelloGit.cs`, `wsa.quiz.core/Services/Git/ValutatoreCondizioni.cs`, `wsa.quiz.core/Services/Git/GitLabService.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx`, `wsa.quiz.core.tests/LaboratorioCoerenzaTests.cs`, `wsa.quiz.core.tests/MotoreLaboratorioTests.cs`, `wsa.quiz.core.tests/Git/GitCoerenzaTests.cs`, `wsa.quiz.core.tests/Git/ValutatoreCondizioniTests.cs`, `wsa.quiz.core.tests/Git/GitLabServiceTests.cs` — verifica (Claude): diff letto (test esistenti: solo esclusione di `git` come `arch`; condizioni conformi a §5.4, revert di revert compreso); aggiunto il finto comando `risolvi <file> <n> nostro|loro|entrambi` per le soluzioni con conflitto (spec §5.3); `ProgressoGit` (solo modello) anticipato dal Task 6; `dotnet test wsa.quiz.core.tests` 471/471 verdi (un primo giro lento aveva 1 fallimento non riprodotto)

**Files:**
- Create: `wsa.quiz.core/Models/Laboratorio/Git/LivelloGit.cs` (`LivelloGit`, `StageGit`, `CondizioneGit`, `TraduzioneLivelloGit`)
- Create: `wsa.quiz.core/Services/Git/ValutatoreCondizioni.cs`, `wsa.quiz.core/Services/Git/GitLabService.cs`
- Modify: `wsa.quiz.core.tests/LaboratorioCoerenzaTests.cs`, `MotoreLaboratorioTests.cs` (escludere `git` come `arch`)
- Create: `wsa.quiz.core.tests/Git/GitCoerenzaTests.cs` (Theory su `laboratorio/git/*.json`, vuota finché non ci sono livelli), `ValutatoreCondizioniTests.cs`, `GitLabServiceTests.cs`

**Interfaces — Produces:**
- `LivelloGit { Id, Stage, Ordine, Titolo, Spiegazione, List<string> Preparazione, List<string> ComandiAmmessi, List<CondizioneGit> Condizioni, List<string> Soluzione, bool MostraZone }`; `StageGit { Id, Ordine, Nome, List<string> Categorie, List<string> IdDomande }`; `CondizioneGit { string Tipo; List<string> Argomenti }` con i tipi di spec §5.4 (nomi esatti come lì).
- `ValutatoreCondizioni.Vera(RepoSimulato r, CondizioneGit c) → bool`; `Testo(CondizioneGit c) → string` localizzato.
- `GitLabService`: `const IdTema = "git"`; `CaricaLivelli(IFonteDati, string lingua) → List<LivelloGit>` (scarta i file rotti o con `Verifica` non vuoto); `CaricaStage(IFonteDati, string lingua) → List<StageGit>`; `List<string> Verifica(LivelloGit)` (regole di spec §6.2.2: preparazione senza errori, almeno una condizione falsa all'inizio, tutte vere dopo la soluzione, soluzione dentro `ComandiAmmessi`, tipi validi); `RepoSimulato StatoIniziale(LivelloGit)` (preparazione senza filtro `ComandiAmmessi`); `bool Ammesso(LivelloGit, string riga)`; `bool Sbloccato(LivelloGit, ProgressoGit, IReadOnlyList<LivelloGit> tutti, IReadOnlyList<StageGit> stage)`.

- [ ] **Step 1: Test che falliscono**, almeno uno per ogni tipo di condizione (vera/falsa), `BranchContieneModifiche_CopiaC3Primo_Vale`, `BranchContieneModifiche_DopoRevert_Falsa`, `ModificaAnnullata_DistingueRevertDaReset`, `Verifica_LivelloGiaRisolto_Errore`, `Verifica_SoluzioneFuoriAmmessi_Errore`, `CaricaLivelli_SaltaFileRotto`, `CaricaLivelli_TraduzioneEn`, `Sbloccato_PrimoLivello_SempreVero`, `Sbloccato_StageSuccessivo_SoloAStageCompleto`.
- [ ] **Step 2–4:** FAIL → implementare → verde (suite intera).
- [ ] **Step 5:** Commit `feat(git): condizioni, livelli e servizio di caricamento`.

### Task 6: Progresso
- [x] Fatto 2026-12-04 (agy): file `wsa.quiz.core/Services/StorageService.cs`, `wsa.quiz.core.tests/Git/ProgressoGitTests.cs` — verifica (Claude): diff di StorageService letto (solo aggiunte, stesso schema delle preferenze; WebAssembly ha la reflection JSON attiva); `dotnet test --filter Git|Storage` 168/168 verdi; suite intera 481/481 verde (rilanciata 2026-12-04)

**Files:** Create `wsa.quiz.core/Models/Laboratorio/Git/ProgressoGit.cs`; Modify `wsa.quiz.core/Services/StorageService.cs`; Test `wsa.quiz.core.tests/Git/ProgressoGitTests.cs`

**Interfaces — Produces:** `ProgressoGit { Dictionary<string, RecordLivelloGit> Completati }`, `RecordLivelloGit { int MiglioriComandi; DateTime Data }`; `StorageService.CaricaProgressoGit() → ProgressoGit` (file assente o illeggibile → vuoto, nessuna eccezione), `SalvaProgressoGit(ProgressoGit)` via `ScriviAtomico` (così passa da `OnFilePersisted` su WebAssembly), file `laboratorio_git.json`.

- [ ] **Step 1: Test:** `Progresso_FileAssente_Vuoto`, `Progresso_FileRotto_Vuoto`, `Progresso_SalvaECarica`, `Progresso_RecordMigliore_NonPeggiora` (helper `ProgressoGit.Registra(id, comandi, data)`).
- [ ] **Step 2–4:** FAIL → implementare → verde.
- [ ] **Step 5:** Commit `feat(git): progresso del percorso`.

### Task 7: Confronto con git vero
- [x] Fatto 2026-12-04 (agy): file `wsa.quiz.core.tests/Git/EsecutoreGitVero.cs`, `wsa.quiz.core.tests/Git/GitVeroTests.cs` — verifica (Claude): 21 test GitVero verdi; mutazione di prova (reset --mixed trattato come --soft) rilevata; aggiunto controllo sui comandi finti rifiutati; suite intera 502/502

**Files:** Create `wsa.quiz.core.tests/Git/GitVeroTests.cs` (+ helper `EsecutoreGitVero.cs`), `[Trait("Categoria", "GitVero")]`

**Interfaces — Consumes:** Task 1–5. Traduce i comandi finti in scritture di file e i `commit` in commit con messaggio prefissato dall'etichetta C; esegue `git` con `GIT_CONFIG_GLOBAL=/dev/null` (o file vuoto temporaneo), `GIT_CONFIG_NOSYSTEM=1`, `user.name`/`user.email` locali, `init.defaultBranch=main`. Confronta (spec §6.2.3): branch → etichetta, HEAD, stato dei file, contenuti, linearità, file in conflitto. Se `git` non è nel PATH il test **fallisce** con messaggio chiaro.

- [ ] **Step 1:** Theory sulle sequenze di prova (almeno 15: una per comportamento chiave dei Task 1–4, conflitti compresi) + Theory su `laboratorio/git/*.json` (preparazione + soluzione).
- [ ] **Step 2:** eseguire; ogni differenza si corregge **nel simulatore** (git vero vince), con un test unitario nel Task di competenza.
  Limite noto (4/12): con **righe ripetute** nei file il diff LCS del simulatore può allineare diversamente dal diff histogram di git (merge/rebase) → nelle sequenze di prova e nei livelli usare righe tutte diverse. Harness di confronto casuale del rebase: `/tmp/fuzzrebase/fuzz.cs` (da ricreare se serve, vedi memoria).
- [ ] **Step 3:** suite intera verde.
- [ ] **Step 4:** Commit `test(git): confronto del simulatore con git vero`.

### Task 8: Guida, stage e livelli (it + en)
- [x] Fatto 2026-12-04 (agy + Claude): file `generazione-laboratorio/GUIDA_LIVELLI_GIT.md`, `laboratorio/git/stage.json`, `laboratorio/git/*.json` (20 livelli), `traduzioni/en/laboratorio/git/` — verifica (Claude): review di Gemini Neon (6 ALTA verificate e corrette: conflitti vinti committando i marcatori, rebase invertito, spiegazioni di reset --mixed e reflog, guida; 11 MEDIA corrette); nuovo test `StageJson_DomandeCollegateEsistono`; filtro Git 247/247, suite intera 560/560

**Files:** Create `generazione-laboratorio/GUIDA_LIVELLI_GIT.md`, `laboratorio/git/stage.json`, `laboratorio/git/*.json` (≈ 18), `traduzioni/en/laboratorio/git/*.json`

- [x] **Step 1:** Guida: formato con esempio completo, condizioni, regole di spec §5.3–5.5 (nei file dei livelli **righe tutte diverse**, vedi Task 7), una cosa nuova per livello, preparazione minima, testi brevi; elenco proposto dei livelli (4–5 per stage) coerente con il mockup 1B.
- [x] **Step 2:** `stage.json` con la mappatura di spec §5.1 e l'elenco esplicito degli id dello stage 4 (cercati in `domande/versioncontrol/versioncontrol_domande.json`: rebase, storia, reflog, cherry-pick).
- [x] **Step 3:** livelli con agy; `dotnet test wsa.quiz.core.tests --filter "FullyQualifiedName~Git"` (coerenza **e** git vero) verde.
- [x] **Step 4:** review di un secondo modello ("un docente di git troverebbe questo livello fuorviante?"); correzioni; test.
- [x] **Step 5:** traduzioni en; test verdi. Commit `feat(git): guida e livelli dei 4 stage`.

### Task 9: Controllo `GrafoGit`
- [x] Fatto 2026-12-04 (agy): file `wsa.quiz.app/Controls/GrafoGit.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx` — verifica (Claude): build desktop verde; rendering headless a 320 e 390 px degli stati finali dei 20 livelli (merge, rebase con irraggiungibili, HEAD staccato) e del repo vuoto; corretto l'allineamento verticale (era centrato)

**Files:** Create `wsa.quiz.app/Controls/GrafoGit.cs`

**Interfaces — Produces:** `RepoSimulato? Repo { get; set; }`, `void Aggiorna()`, `bool MostraIrraggiungibili` (default true). Layout di spec §5.2: verticale, più recente in alto, colonne per branch, riquadri `Cn` + messaggio, frecce figlio → genitore con punta, etichette branch e HEAD, irraggiungibili sbiaditi/tratteggiati con "irraggiungibile"; colori dalle risorse del tema come `SchemaArchitettura`; nessuna larghezza minima che forzi lo scorrimento orizzontale.

- [x] **Step 1:** implementare.
- [x] **Step 2:** `dotnet build Wsa.Quiz.sln` verde; rendering senza finestra (programma usa e getta come per `SchemaArchitettura`) a 320 e 390 px sugli stati finali di 3 livelli, merge e rebase compresi.
- [x] **Step 3:** Commit `feat(git): controllo che disegna il grafo dei commit`.

### Task 10: `LivelloGitView`
- [x] Fatto 2026-12-04 (agy): file `wsa.quiz.app/Views/LivelloGitView.axaml`, `wsa.quiz.app/Views/LivelloGitView.axaml.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx` — verifica (Claude): build desktop verde; rendering headless di 7 livelli (tutti gli stage, conflitti di merge e rebase, 320/390 px, it/en, comando fuori stage, "si poteva in M"), Completato una volta sola; suite intera 560/560

**Files:** Create `wsa.quiz.app/Views/LivelloGitView.axaml` + `.axaml.cs`; Modify `Strings.resx`/`.en.resx`

**Interfaces — Consumes:** Task 2 (`FileInConflitto`, `RisolviBlocco`, etichette lati), Task 5, Task 6, Task 9. **Produces:** `LivelloGitView(LivelloGit livello, IReadOnlyList<LivelloGit> tutti, IReadOnlyList<StageGit> stage, StorageService? storage)`; eventi `Completato(LivelloGit, int comandi)`, `AvantiRichiesto(LivelloGit? prossimo)`, `Uscito`.

Comportamento: spec §5.2 e §5.5 per intero (spiegazione richiudibile, grafo, barra zone se `MostraZone` o conflitto, condizioni con spunte vive e "Vedi esempio" — stato dopo la soluzione disegnato con `GrafoGit`, storico ultime righe, campo comando con chip che inseriscono testo e lasciano il focus, cursore fra le virgolette per `-m ""`, Invio esegue, Ricomincia, pannello conflitto a blocchi con i tre bottoni e il promemoria giusto per l'operazione, pannello di fine con "si poteva in M"). Comandi non ammessi → messaggio "lo vedrai nello stage N". Spostamento sopra la tastiera con `TopLevel.InputPane` (`OccludedRect`), ripiego documentato se una piattaforma non lo riporta.

- [x] **Step 1:** implementare.
- [x] **Step 2:** build verde; rendering senza finestra di un livello per stage, guidato chiamando `Esegui` dei comandi della soluzione, e di un conflitto aperto.
- [x] **Step 3:** Commit `feat(git): vista del livello`.

### Task 11: Sentiero in Home, integrazione, Domande dello stage
- [x] Fatto 2026-12-06 (agy): Step 1–3 — file `wsa.quiz.app/Views/PercorsoGit.axaml`, `wsa.quiz.app/Views/PercorsoGit.axaml.cs`, `wsa.quiz.app/Views/HomeView.axaml`, `wsa.quiz.app/Views/HomeView.axaml.cs`, `wsa.quiz.app/MainView.axaml.cs`, `wsa.quiz.app/Views/GestioneContenutiView.axaml.cs`, `wsa.quiz.app/Views/LivelloGitView.axaml.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx` — verifica (Claude): build desktop verde; MainView headless in modalità telefono con cartella dati finta (percorso, sblocco, record dopo un livello, laboratorio_git.json scritto, barra in basso nascosta nel livello, Domande dello stage = quiz da 53 domande); suite intera 560/560. Step 4 (browser, adb con tastiera) ancora da fare

**Files:** Create `wsa.quiz.app/Views/PercorsoGit.axaml` + `.axaml.cs`; Modify `HomeView.axaml(.cs)`, `MainView.axaml.cs`, `GestioneContenutiView.axaml.cs`, Strings

**Interfaces — Consumes:** Task 5, 6, 10. `PercorsoGit`: `Inizializza(IReadOnlyList<StageGit>, IReadOnlyList<LivelloGit>, ProgressoGit)`; eventi `LivelloRichiesto(LivelloGit)`, `DomandeStageRichieste(StageGit)`.

- [x] **Step 1: HomeView** — voce "git" dopo Architettura se ci sono livelli; con Git selezionato nascondere zone Livello/Schede e la barra Inizia e mostrare `PercorsoGit` (mockup 1B, spec §5.1); `LabLinguaggio = "git"` ricordato; navigazione da tastiera (trappola 25), niente `GroupName` fisso (trappola 19).
- [x] **Step 2: MainView** — caricare livelli e stage accanto a `_schedeArch` (stessa lingua, stessi punti di ricarica); aprire `LivelloGitView`; `Completato` → `ProgressoGit.Registra` + `SalvaProgressoGit`; `AvantiRichiesto`/`Uscito` → livello successivo o Home aggiornata; blocco cambio lingua anche con `LivelloGitView`; barra di navigazione nascosta durante il livello su telefono (`AppEnv.TouchMode`); `DomandeStageRichieste` → `SessioneQuiz` sulle domande Version Control filtrate per `Categorie`/`IdDomande` (opzioni di spec §5.1) e `AvviaQuizView`.
- [x] **Step 3: Gestione contenuti** — riga in sola lettura "Git · N livelli".
- Prova browser 2026-12-10 (Claude, Chrome sul Mac): livello 1-01 risolto, `wsaquiz:/WsaQuiz/laboratorio_git.json` in `localStorage`, dopo la ricarica sentiero 1/4, record "2 comandi" e livello 2 sbloccato → **ok**. **Da correggere:** sul web i simboli fuori da Archivo escono come quadratini (nessun ripiego sui font di sistema in WebAssembly): `🔒` e `✓` in `PercorsoGit.axaml` (righe ~241, ~279), `✓`/`○` delle condizioni e `▸`/`▾` della spiegazione in `LivelloGitView.axaml.cs` (righe ~126, ~676, ~1272). Su desktop non si vede (ripiego di sistema). Da fare: icone disegnate (Path) o testo, poi riprovare nel browser. Resta la prova adb con tastiera.
- Prova adb 2026-12-10 (Claude, Galaxy S21, APK Release da build pulita): sentiero, lucchetto disegnato, livello 1-01 risolto scrivendo da tastiera, Avanti, Esci, progresso 1/4 col record, swipe bloccato nel livello e intatto fuori, Domande dello stage (53 domande) → **ok** dopo una correzione: la tastiera copriva riga di comando e chip (`InputPane` non riporta nulla sul device) → altezza dalla `MainActivity` (`WindowInsets.Type.Ime()` → `AppEnv.ImeInsetPx`). Simboli: `✓ ○ ▸ ▾` con `FontCodice`, lucchetto `Path`. Build desktop+browser verdi, suite 561/561.
- Prova desktop 2026-12-10 (Luca): tutto ok; nota: esperienza un po' macchinosa, da migliorare nel tempo.
- [x] **Step 4:** build e `dotnet test wsa.quiz.core.tests` verdi; prova desktop (un livello per stage, conflitto, Domande dello stage, inglese, progresso dopo riavvio); browser (`wsa.quiz.browser`: progresso dopo ricarica); telefono o emulatore con tastiera aperta (`adb`), swipe intatto.
- [x] **Step 5:** Commit `feat(git): sentiero in Home, domande dello stage e integrazione`.

### Task 12: Documentazione, review, merge
- [x] Fatto 2026-12-10 (agy + Claude): Step 1–2 — doc in `CLAUDE.md`, `docs/claude/contenuti-e-dati.md`, `docs/claude/architettura-gui.md` (agy, controllate da Claude); review Hydrogen XHigh: ALTA=0 MEDIA=2 BASSA=2, verificate tutte; corretti messaggio "lo vedrai nello stage N" per comandi già visti, `commit -m` ammesso in 2-04, focus di `LivelloGitView` con Ctrl+Tab, merge che cancellava un non tracciato omonimo di un file eliminato da entrambi i lati (test nuovo); MEDIA tastiera Android resta per la prova su device — verifica (Claude): build desktop+browser verdi, suite intera 561/561. Step 3 fatto il 2026-12-10: prova di Luca ok, merge su `main`

- [x] **Step 1:** Aggiornare `CLAUDE.md` (stato, layout), `docs/claude/contenuti-e-dati.md` (livelli git, verifica con git vero), `docs/claude/architettura-gui.md` (`GrafoGit`, `LivelloGitView`, `PercorsoGit`, tastiera).
- [x] **Step 2:** Review del branch (agy, Hydrogen XHigh); correzioni.
- [x] **Step 3:** Prova a mano di Luca; merge su `main` dopo il suo ok. Commit `docs: Laboratorio di git`.

### Task 13: Release v2.4.0 (dopo l'ok di Luca)
- [x] Fatto 2026-12-10 (Claude): versione 2.4.0 / Android 9 / iOS 7 (`15a8863`), APK da build pulita con la stessa firma della v2.3.2, provato sul Galaxy S21 (parte, dati conservati), GitHub Release `v2.4.0` con `Quaestio-2.4.0.apk`; deploy web dal merge riuscito.

- [x] **Step 1:** Seguire `docs/claude/piattaforme-e-distribuzione.md`: versione `2.4.0`, Android `ApplicationVersion` 9, iOS `ApplicationVersion` 7, note di rilascio (Laboratorio a 45 schede di codice, Laboratorio di architettura, Laboratorio di git).
- [x] **Step 2:** APK Release da build pulita (trappola 29), pacchetti desktop, GitHub Release `v2.4.0`, deploy web.
- [x] **Step 3:** Aggiornare `CLAUDE.md` (versione e release corrente).
