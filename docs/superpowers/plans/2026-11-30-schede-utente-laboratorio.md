# Schede proprie del Laboratorio e motore in un file — piano

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** chiunque può scaricare dall'app guida e motore del Laboratorio, generare schede proprie fuori dal repo,
importarle in Gestione contenuti (modalità Laboratorio), giocarle ed eliminarle.

**Architecture:** controlli e caricamento in `Wsa.Quiz.Core` (validatore delle schede, cartella utente, unione con
le incluse, ricostruzione delle pause), testati con xUnit. Il motore diventa un'app file-based .NET 10
(`motore-laboratorio.cs`) indipendente dal repo, con una modalità `--verifica` che i test lanciano come processo.
`GestioneContenutiView` segue l'interruttore globale Quiz | Laboratorio come Cronologia/Sospesi/Statistiche.

**Tech Stack:** .NET 10, Avalonia 12.0.2, xUnit, Roslyn Scripting 5.12.0, Python 3 (per le schede `py`).

**Spec:** `docs/superpowers/specs/2026-11-30-schede-utente-laboratorio-design.md` (approvata il 2026-11-30).
Leggere spec e piano insieme: la spec dice il perché, il piano le decisioni di costruzione.

## Global Constraints

- `net10.0` ovunque; Avalonia 12.0.2; code-behind con `INotifyPropertyChanged`, niente MVVM.
- Compiled bindings: ogni `DataTemplate`/vista nuova ha `x:DataType` (trappola 5).
- Ogni stringa visibile in `wsa.quiz.core/Risorse/Strings.resx` **e** `Strings.en.resx`; chiavi nuove con prefisso
  `ImportLab_` (validatore) e `GestioneLab_` (vista).
- Id di scheda e di variante: `^[a-z0-9]+(-[a-z0-9]+)*$`.
- Schede proprie in `<cartella utente>/ContenutiUtente/laboratorio/<ling>/<id>.json`; scritture ed eliminazioni
  **solo** con `StorageService.ScriviAtomico` / `StorageService.EliminaFile`.
- Linguaggi ammessi: quelli di `LaboratorioService.Linguaggi` (oggi `cs`, `py`).
- Motore: un solo file, nessun riferimento al repo, intestazione con
  `#:package Microsoft.CodeAnalysis.CSharp.Scripting@5.12.0` e `#:property PublishAot=false` (le app file-based
  hanno AOT acceso di default: disattiverebbe il JSON per riflessione e Roslyn Scripting).
- Handler di picker e download: `async void` con `try/catch` attorno a tutto il corpo (trappola 27).
- Commenti e messaggi in italiano, come il resto del codice.

## Review Focus

1. **File che non è una scheda** (un JSON di domande, `{}`, testo vuoto): errore leggibile nell'anteprima, mai
   eccezione → test `Valida_FileNonScheda_ErroreSenzaEccezione` (Task 1).
2. **JSON con BOM** (salvato da Blocco note o da un'IA su Windows): accettato → test `Valida_ConBom_Accettata` (Task 1).
3. **Reimport della stessa scheda propria**: la sostituisce, non la duplica in elenco né in Home → test
   `SalvaSchedaUtente_DueVolte_UnaSolaScheda` (Task 2).
4. **Scheda propria eliminata mentre una pausa la usa alla posizione corrente**: la pausa riprende dalla scheda
   successiva → test `RicostruisciPausa_MancaCorrente_RiprendeDallaSuccessiva` (Task 3).
5. **Motore fuori dal repo con bozza già chiamata `<id>.json`**: `--write` non la sovrascrive → test
   `Motore_FuoriRepo_NonSovrascriveLaBozza` (Task 4).

---

### Task 1: Campo `linguaggio` e validatore delle schede

- [x] Fatto (2026-11-30, agy — build e test da eseguire fuori sessione)

**Files:**
- Modify: `wsa.quiz.core/Models/Laboratorio/SchedaLab.cs:60-65` (`Linguaggio`: da `[JsonIgnore]` a
  `[JsonPropertyName("linguaggio")]`; nuova `[JsonIgnore] public bool Propria { get; set; }`)
- Create: `wsa.quiz.core/Services/ValidatoreImportSchede.cs`
- Modify: `wsa.quiz.core/Risorse/Strings.resx`, `Strings.en.resx`
- Modify: `wsa.quiz.core.tests/LaboratorioCoerenzaTests.cs` (`Scheda_ECoerente` usa il validatore)
- Test: `wsa.quiz.core.tests/ValidatoreImportSchedeTests.cs`

**Interfaces:**
- Produces:
  - `public static class ValidatoreImportSchede`
  - `public static (SchedaLab? Scheda, List<string> Errori) Valida(string json, IEnumerable<(string Linguaggio, string Id)> idInclusi, string? linguaggioCartella = null)`
    — `Scheda` è `null` se `Errori.Count > 0`; con `linguaggioCartella` il campo `linguaggio` può mancare e la
    scheda restituita ha `Linguaggio = linguaggioCartella`.
  - `public sealed record EsitoFileScheda(string NomeFile, string Json, SchedaLab? Scheda, List<string> Errori, bool Sostituisce)`
    — `Json` è il testo letto (senza BOM), quello che `SalvaSchedaUtente` scrive su disco
  - `public static List<EsitoFileScheda> ValidaLotto(IReadOnlyList<(string NomeFile, string Json)> file, IEnumerable<(string Linguaggio, string Id)> idInclusi, IEnumerable<(string Linguaggio, string Id)> idPropri)`
  - `public static bool IdValido(string id)` (regex dei vincoli globali)

- [x] **Step 1: Scrivi i test che falliscono** in `ValidatoreImportSchedeTests.cs`. Base: una scheda valida
  costruita in un helper `JsonValido(string id = "prova-scheda", string? linguaggio = "cs")` serializzando una
  `SchedaLab` di livello `base` con 2 varianti, 1 difetto ciascuna, 2 esche, 3 input (uno con
  `atteso != effettivo`). Test:
  - `Valida_SchedaValida_NessunErrore` → `Errori` vuoto, `Scheda.Linguaggio == "cs"`.
  - `Valida_FileNonScheda_ErroreSenzaEccezione` con `InlineData` `"[{\"domanda\":\"x\"}]"`, `"{}"`, `""`,
    `"non json"` → `Scheda == null`, `Errori` non vuoto.
  - `Valida_ConBom_Accettata` → `"﻿" + JsonValido()` senza errori.
  - `Valida_LinguaggioMancante_Errore`; `Valida_LinguaggioMancanteConCartella_Accettata` (`linguaggioCartella: "py"`
    → `Scheda.Linguaggio == "py"`); `Valida_LinguaggioSconosciuto_Errore` (`"js"`).
  - `Valida_IdNonKebab_Errore` con `InlineData` `"../../preferenze"`, `"a/b"`, `"a:b"`, `"Maiuscola"`, `"a--b"`;
    stesso controllo su un id di variante.
  - `Valida_IdDiUnaInclusa_Errore` (`idInclusi: [("cs","prova-scheda")]`);
    `Valida_IdDiUnaInclusaAltroLinguaggio_Accettata` (`[("py","prova-scheda")]`).
  - `Valida_RigaDifettoFuoriRange_Errore`, `Valida_TipoDifettoSconosciuto_Errore`, `Valida_EscaUgualeOutput_Errore`,
    `Valida_NessunInputEspone_Errore`, `Valida_LivelloSconosciuto_Errore`.
  - `ValidaLotto_IdPropria_Sostituisce` → `Sostituisce == true`, nessun errore.
  - `ValidaLotto_DuplicatoNelLotto_SecondoInErrore` → primo valido, secondo con errore.

- [ ] **Step 2: Esegui e verifica che falliscano**
  Run: `dotnet test wsa.quiz.core.tests --filter ValidatoreImportSchede`
  Expected: build error, `ValidatoreImportSchede` non esiste.

- [x] **Step 3: Implementa** `SchedaLab` (modifiche sopra) e `ValidatoreImportSchede`. Deserializza con
  `StorageService.OpzioniLettura` dopo `json.TrimStart('﻿')`; `JsonException` e risultato `null` → un errore.
  I controlli sono **tutti** quelli di `LaboratorioCoerenzaTests.Scheda_ECoerente` (righe 70-160 di oggi: campi non
  vuoti, livello, 2–4 varianti, id variante unici, esche ≥ 2 non vuote/uniche/non nell'output, 1 difetto per
  `base`/`media` e 2–3 per `alta`, riga in range, tipo valido, indizio/spiegazione, per `media` correzione e
  2 trappole distinte fra loro e da correzione e riga, 3–4 input, almeno uno espone e uno no) più quelli della
  spec §5.2. Ogni messaggio inizia con `<id scheda>` o `<id scheda> <id variante>:`. Le schede caricate dal JSON
  non portano `Propria`: resta `false`.

- [x] **Step 4: `LaboratorioCoerenzaTests.Scheda_ECoerente`** diventa: leggi il file, ricava `ling` dalla cartella,
  `Valida(json, [], ling)` e `Assert.True(errori.Count == 0, string.Join("\n", errori))`. Restano com'erano
  `IdSchede_UniciNelLinguaggio` e i test delle traduzioni.

- [ ] **Step 5: Esegui tutti i test**
  Run: `dotnet test wsa.quiz.core.tests`
  Expected: tutti verdi (155 di oggi + i nuovi).

- [ ] **Step 6: Commit** — `feat(core): validatore delle schede del Laboratorio e campo linguaggio`

### Task 2: Schede proprie su disco e unione con le incluse

- [x] Fatto (2026-11-30, agy — build e test da eseguire fuori sessione)

**Files:**
- Modify: `wsa.quiz.core/Services/ContenutiUtenteService.cs`
- Modify: `wsa.quiz.core/Services/LaboratorioService.cs`
- Test: `wsa.quiz.core.tests/SchedeUtenteTests.cs`

**Interfaces:**
- Consumes: `ValidatoreImportSchede.Valida`, `SchedaLab.Propria` (Task 1).
- Produces (in `ContenutiUtenteService`):
  - `public List<SchedaLab> CaricaSchedeUtente()` — legge `ContenutiUtente/laboratorio/<ling>/*.json` per ogni
    linguaggio supportato, valida con `Valida(json, [], ling)`, salta (con `Console.Error`) file rotti o non validi,
    imposta `Propria = true`.
  - `public void SalvaSchedaUtente(string linguaggio, string id, string json)` — scrive il JSON così com'è
    (sovrascrive se esiste).
  - `public void EliminaSchedaUtente(string linguaggio, string id)`
  - Entrambi lanciano `ArgumentException` se `linguaggio` non è supportato, se `!ValidatoreImportSchede.IdValido(id)`
    o se il percorso risolto (`Path.GetFullPath`) non sta sotto la cartella `laboratorio` dell'utente.
- Produces (in `LaboratorioService`):
  - `public static List<SchedaLab> UnisciSchede(IEnumerable<SchedaLab> incluse, IEnumerable<SchedaLab> proprie)` —
    incluse prima; una propria con lo stesso `(Linguaggio, Id)` di un'inclusa viene scartata (`Console.Error`).

- [x] **Step 1: Scrivi i test che falliscono** (cartella temporanea per test, cancellata in `Dispose`):
  - `SalvaECarica_SchedaPropria_TornaConPropriaTrue`
  - `SalvaSchedaUtente_DueVolte_UnaSolaScheda` (seconda volta con titolo diverso → `CaricaSchedeUtente()` ha 1
    scheda col titolo nuovo)
  - `EliminaSchedaUtente_LaToglie`
  - `CaricaSchedeUtente_FileRotto_Saltato` (un `.json` con `"{ rotto"` accanto a uno valido → 1 scheda)
  - `SalvaSchedaUtente_IdNonValido_Eccezione` con `InlineData` `"../x"`, `"a/b"`; `LinguaggioSconosciuto_Eccezione`
  - `UnisciSchede_StessoIdDiUnaInclusa_VinceLInclusa`; `UnisciSchede_StessoIdAltroLinguaggio_TieneEntrambe`

- [ ] **Step 2: Esegui e verifica che falliscano**
  Run: `dotnet test wsa.quiz.core.tests --filter SchedeUtente`
  Expected: build error sui metodi mancanti.

- [x] **Step 3: Implementa** i metodi sopra. `ScriviAtomico` non crea cartelle: `SalvaSchedaUtente` chiama
  `Directory.CreateDirectory` sulla sottocartella `<ling>` prima di scrivere (come `ScriviDomande`, riga 223), e
  `CaricaSchedeUtente` salta le sottocartelle che non esistono ancora.
- [ ] **Step 4: Esegui** `dotnet test wsa.quiz.core.tests` → tutto verde.
- [ ] **Step 5: Commit** — `feat(core): schede proprie del Laboratorio nella cartella utente`

### Task 3: Ripresa delle pause con schede mancanti

- [x] Fatto (2026-11-30, agy — build e test da eseguire fuori sessione)

**Files:**
- Modify: `wsa.quiz.core/Services/LaboratorioService.cs`
- Modify: `wsa.quiz.app/State/SessioneLaboratorio.cs:594-656` (`RiprendiDa` usa il nuovo metodo)
- Test: `wsa.quiz.core.tests/RipresaPausaLabTests.cs`

**Interfaces:**
- Produces: `public static (List<(SchedaLab Scheda, VarianteLab Variante)> Coppie, int Indice, string NomeLinguaggio) RicostruisciPausa(PausaLaboratorio pausa, IReadOnlyList<SchedaLab> schede)`
  — lancia `InvalidOperationException(Strings.Lab_PausaOrfana)` nei casi orfani. Contiene la risoluzione del
  linguaggio che oggi sta in `RiprendiDa` (righe 602-613): `NomeLinguaggio` è il nome visibile (`"C#"`, `"Python"`)
  che `RiprendiDa` passa al costruttore (riga 642) e che finisce in cronologia come `"C# · Laboratorio"`.

- [x] **Step 1: Scrivi i test che falliscono.** Pausa con `Coppie = ["a/v1","b/v1","c/v1","d/v1"]`,
  `IndiceScheda = 2`, schede `a b c d` di linguaggio `cs`:
  - `RicostruisciPausa_TuttePresenti_Invariata` → 4 coppie, indice 2, `NomeLinguaggio == "C#"`
  - `RicostruisciPausa_MancaSvolta_IndiceScala` (manca `a`) → 3 coppie, indice 1, coppia corrente `c`
  - `RicostruisciPausa_MancaCorrente_RiprendeDallaSuccessiva` (manca `c`) → 3 coppie, indice 2, corrente `d`
  - `RicostruisciPausa_MancanoTutteLeDaSvolgere_Orfana` (mancano `c` e `d`) → `InvalidOperationException`
  - `RicostruisciPausa_NessunaPresente_Orfana`; `RicostruisciPausa_VoceMalformata_Orfana` (`"senzaslash"`)
- [ ] **Step 2: Esegui** `dotnet test wsa.quiz.core.tests --filter RipresaPausaLab` → build error.
- [x] **Step 3: Implementa** con la regola della spec §5.5: si saltano le voci senza scheda; ogni voce saltata con
  indice `< IndiceScheda` fa scalare l'indice di 1; orfana se nessuna coppia o indice `>=` coppie rimaste. Le voci
  malformate restano orfane come oggi. `SessioneLaboratorio.RiprendiDa` chiama `RicostruisciPausa` e usa coppie,
  indice e nome restituiti: **tutte** le occorrenze di `pausa.IndiceScheda` (righe 649-655: `_indiceIniziale`,
  `_indiceScheda`, scheda e variante correnti) diventano l'indice restituito; il resto del metodo non cambia. Ripassa non va toccato: `LaboratorioService.CoppieDaId`
  (riga 382) salta già le coppie che non esistono più.
- [ ] **Step 4: Esegui** `dotnet test wsa.quiz.core.tests` e `dotnet build wsa.quiz.desktop` → verdi.
- [ ] **Step 5: Commit** — `fix(lab): una pausa riprende anche se manca qualche scheda`

### Task 4: Motore in un file con `--verifica`

- [x] Fatto (2026-11-30, agy — build, test e rimozione file legacy da eseguire fuori sessione)

**Files:**
- Create: `generazione-laboratorio/motore-laboratorio.cs`
- Delete: `generazione-laboratorio/motore/` (`Program.cs`, `EsecutoreLab.cs`, `Motore.csproj`)
- Delete: `wsa.quiz.core.tests/LaboratorioEsecuzioneTests.cs`
- Modify: `wsa.quiz.core.tests/Wsa.Quiz.Core.Tests.csproj` (togli il `Compile Include` di `EsecutoreLab.cs`, righe 23-24,
  e i pacchetti Roslyn se servivano solo a quello)
- Modify: `wsa.quiz.core.tests/LaboratorioEsecuzioneTests.cs` (riscritto)
- Create: `wsa.quiz.core.tests/Dati/SchedeRotte/*.json` (6 file)
- Test: `wsa.quiz.core.tests/MotoreLaboratorioTests.cs`

**Interfaces:**
- Consumes: `ValidatoreImportSchede.Valida` (Task 1) per il test delle schede rotte.
- Produces (riga di comando):
  - `dotnet run generazione-laboratorio/motore-laboratorio.cs -- <bozza.json> <cs|py> [--write]` — come oggi
    (`Program.cs`), più controlli strutturali prima dell'esecuzione e campo `linguaggio` nel JSON scritto.
  - `dotnet run generazione-laboratorio/motore-laboratorio.cs -- --verifica <file.json>...` — per ogni file stampa
    `OK <nome file>` oppure una o più righe `ERRORE <nome file>: <messaggio>` (`<nome file>` = `Path.GetFileName`); exit 0 se tutti OK, 1 altrimenti. Linguaggio:
    campo `linguaggio`, altrimenti nome della cartella padre se è un linguaggio supportato, altrimenti `ERRORE`.
- Helper di test: `internal static (int Exit, string Output) LanciaMotore(params string[] argomenti)` in
  `MotoreLaboratorioTests` (processo `dotnet run <percorso assoluto del motore> -- …`, working directory = radice
  repo salvo dove il test dice altro, timeout 10 minuti, stdout+stderr uniti).

- [x] **Step 1: Crea le schede rotte di prova** copiando `laboratorio/cs/conta-vocali.json` e rompendo una cosa per
  file: `riga-fuori-range.json`, `tipo-sconosciuto.json`, `esca-uguale-output.json`, `nessun-input-espone.json`
  (`atteso` = `effettivo` su tutti gli input), `id-non-valido.json` (id `"Conta_Vocali"`), `livello-sconosciuto.json`.
  Ognuna col campo `"linguaggio": "cs"`.
- [x] **Step 2: Scrivi i test che falliscono** in `MotoreLaboratorioTests.cs`:
  - `Verifica_SchedeIncluse_TutteOk` → `--verifica` su tutti i `laboratorio/*/*.json`: exit 0.
  - `SchedeRotte_RifiutateDaValidatoreEMotore` → per ogni file rotto `ValidatoreImportSchede.Valida(json, [])` ha
    errori **e** l'output di un solo `--verifica` su tutti contiene `ERRORE <nome file>` per ciascuno; exit 1.
  - `Motore_FuoriRepo_ScriveAccantoAllaBozza` → copia `laboratorio/py/merge-intervalli.json` in una cartella
    temporanea come `bozza.json`, lancia con working directory la cartella temporanea e `--write` → exit 0, esiste
    `merge-intervalli.json` accanto con `"linguaggio": "py"`.
  - `Motore_FuoriRepo_NonSovrascriveLaBozza` → stessa copia ma chiamata `merge-intervalli.json` → exit 1, contenuto
    del file invariato.
  - `Motore_RigaFuoriRange_ErroreNonCrash` → bozza `riga-fuori-range.json` in dry run: exit 1, output con `ERRORE`,
    senza `Unhandled exception`.
  **Cancella** `LaboratorioEsecuzioneTests.cs`: tutti i test che lanciano il motore stanno nella sola classe
  `MotoreLaboratorioTests`, così xUnit non lancia due `dotnet run` dello stesso file in parallelo (la cache di build
  delle app file-based si contenderebbe i file).
  - `Motore_BozzaSenzaCampiCalcolati_Scrive` → bozza ricavata da `laboratorio/py/merge-intervalli.json` togliendo
    `linguaggio`, tutti gli `output`, `atteso` ed `effettivo`, in una cartella temporanea come `bozza.json`; `--write`
    con argomento `py` → exit 0 e scheda scritta con quei campi ricalcolati (la guida permette di ometterli).
- [ ] **Step 3: Esegui** `dotnet test wsa.quiz.core.tests --filter Motore` → falliscono (il file non esiste).
- [x] **Step 4: Implementa `motore-laboratorio.cs`.** Struttura: intestazione `#:package`/`#:property` (vincoli
  globali), top-level statements per argomenti e flusso, poi in fondo le classi: copia minima del modello scheda
  (stessi nomi JSON di `SchedaLab.cs`, `linguaggio` compreso), elenco linguaggi `cs`/`py`, vocabolario dei tipi di
  difetto (copia di `TipiDifetto.Tutti`), esecutore (corpo di `EsecutoreLab.cs` invariato), controlli strutturali
  (stessa lista del Task 1) divisi in due momenti, controlli d'esecuzione di `Program.cs` di oggi.
  **Prima dell'esecuzione** solo ciò che non dipende da valori calcolati: id, titolo, requisito, chiamata,
  `codiceSano`, livello, 2–4 varianti, righe, esche non vuote e uniche, conteggi dei difetti, righe in range, tipi,
  indizio/spiegazione, correzione e trappole per `media`, 3–4 input con chiamata. **Dopo l'esecuzione** (sui valori
  ricalcolati): esche fuori dall'output, almeno un input che espone e uno no. In modalità bozza `linguaggio`,
  `output`, `atteso`, `effettivo` possono mancare (il linguaggio arriva dall'argomento); in `--verifica` `output`
  non vuoto e linguaggio (campo o cartella) sono obbligatori prima dell'esecuzione. In `--verifica` ogni differenza fra
  valore ricalcolato e valore nel file è un `ERRORE` (output, atteso, effettivo; correzione che non dà l'atteso;
  trappola che dà il risultato giusto). Destinazione di `--write` come spec §5.1. Commento in testa: a cosa serve,
  i due modi d'uso, requisiti (SDK .NET 10, Python 3 per `py`), e che modello/vocabolario/linguaggi sono copie da
  tenere allineate con `wsa.quiz.core` (le protegge `SchedeRotte_RifiutateDaValidatoreEMotore`).
- [ ] **Step 5: Cancella** `generazione-laboratorio/motore/` e sistema il csproj dei test.
- [ ] **Step 6: Esegui** `dotnet test wsa.quiz.core.tests` → tutto verde (serve rete al primo `dotnet run` per
  scaricare Roslyn, e `python3` per le schede `py`, come oggi).
- [ ] **Step 7: Commit** — `feat(lab): motore delle schede in un solo file, con --verifica`

### Task 5: Gestione contenuti in modalità Laboratorio

- [x] Fatto (2026-11-30, agy — build, test e prova a mano da eseguire fuori sessione)

**Files:**
- Modify: `wsa.quiz.app/Views/GestioneContenutiView.axaml`, `GestioneContenutiView.axaml.cs`
- Modify: `wsa.quiz.app/MainView.axaml.cs` (caricamento ~riga 669, Gestione ~righe 704-712, `OnLaboratorioCambiato`
  ~riga 765)
- Modify: `wsa.quiz.app/Wsa.Quiz.App.csproj` (due `AvaloniaResource` accanto a quelle delle domande, righe 32-33:
  `..\generazione-laboratorio\GUIDA_GENERAZIONE_SCHEDE.md` e `..\generazione-laboratorio\motore-laboratorio.cs`,
  `Link="Assets\Guida\…"`)
- Modify: `wsa.quiz.core/Risorse/Strings.resx`, `Strings.en.resx`

**Interfaces:**
- Consumes: `CaricaSchedeUtente`, `SalvaSchedaUtente`, `EliminaSchedaUtente`, `UnisciSchede` (Task 2);
  `ValidaLotto`, `EsitoFileScheda` (Task 1).
- Produces:
  - `GestioneContenutiView.Inizializza(StorageService storage, ContenutiUtenteService contenutiUtente, List<Materia> materie, List<Domanda> tutteDomande, ISet<(string, string)> sezioniEscluse, IReadOnlyList<SchedaLab> schedeLab, bool laboratorio)`
  - `public bool Laboratorio { get; set; }` ed `event EventHandler<bool>? LaboratorioCambiato`, stesso schema di
    `CronologiaView.Laboratorio` (righe 29-50); cambiando modalità annulla anteprima e import in sospeso.
  - `ContenutiCambiati` diventa `event EventHandler<string?>?`: l'argomento è il testo d'esito da mostrare dopo il
    ricaricamento; `public void MostraEsito(string? testo)` lo scrive nel testo d'esito della modalità attiva.

- [x] **Step 1: `MainView`**: `_schedeLab = LaboratorioService.UnisciSchede(LaboratorioService.CaricaSchede(fonte, …), _contenutiUtente.CaricaSchedeUtente())`;
  passa `_schedeLab` e `_preferenze.Laboratorio` a Gestione; iscrive `LaboratorioCambiato` a
  `OnLaboratorioCambiato` e lì propaga anche a `_gestioneView`; il gestore di `ContenutiCambiati` salva il testo,
  fa `Dispatcher.UIThread.Post(Caricamento)` e dopo il ricaricamento chiama `_gestioneView.MostraEsito(testo)`.
- [x] **Step 2: interruttore** in testa alla vista, copiato da `CronologiaView.axaml:128-141`. In modalità Quiz la
  vista è identica a oggi. In modalità Laboratorio il sottotitolo in testa (`{Binding Sottotitolo}`, oggi
  "N materie disponibili") mostra il numero di schede (incluse + tue).
- [x] **Step 3: riquadro "Le tue schede"** (spec §5.4): per linguaggio, `"{n} incluse · {m} tue"` e l'elenco delle
  proprie (titolo, livello) con Elimina + conferma in linea come le materie. Elimina → `EliminaSchedaUtente` →
  `ContenutiCambiati` con l'esito.
- [x] **Step 4: riquadro "Importa schede"**: picker con `AllowMultiple = true` e filtro
  `new FilePickerFileType("JSON") { Patterns = ["*.json"], MimeTypes = ["application/json"], AppleUniformTypeIdentifiers = ["public.json"] }`;
  legge ogni file, chiama `ValidaLotto` (inclusi = schede con `Propria == false`, propri = con `Propria == true`),
  mostra in `PannelloAnteprima` una riga per file (valido: titolo · livello · linguaggio, più "sostituisce la scheda
  esistente" se `Sostituisce`; non valido: i suoi errori). `BottoneConferma.IsVisible = validi > 0`.
  Conferma: `SalvaSchedaUtente(e.Scheda.Linguaggio, e.Scheda.Id, e.Json)` per ogni valido, poi
  `ContenutiCambiati("importate N schede, M scartate")`. Annulla: niente.
- [x] **Step 5: riquadro "Genera con l'IA"**: testo breve (requisiti: SDK .NET 10, Python 3 per le schede Python) e
  due bottoni che scaricano `GUIDA_GENERAZIONE_SCHEDE.md` e `motore-laboratorio.cs` con `ScaricaFileSicuro`;
  `ScaricaFileSicuro` scrive gli errori nel testo d'esito della modalità attiva.
- [ ] **Step 6: Verifica build e test**
  Run: `dotnet build wsa.quiz.desktop && dotnet build wsa.quiz.browser && dotnet build wsa.quiz.android && dotnet test wsa.quiz.core.tests`
  Expected: 0 errori, test verdi.
- [ ] **Step 7: Prova a mano (desktop)**: interruttore in Gestione ↔ altre viste; importa due schede di cui una
  rotta (anteprima con errori, esito visibile dopo Conferma); la scheda compare in Home e si gioca; reimport =
  sostituisce; elimina; scarica guida e motore.
- [ ] **Step 8: Commit** — `feat(app): Gestione contenuti per le schede del Laboratorio`

### Task 6: Guida e documentazione

- [x] Fatto (2026-11-30, agy — grep di verifica e commit da eseguire fuori sessione)

**Files:**
- Modify: `generazione-laboratorio/GUIDA_GENERAZIONE_SCHEDE.md`, `README.md`, `docs/claude/contenuti-e-dati.md`,
  `docs/claude/architettura-gui.md`, `CLAUDE.md` (stato e layout)

- [x] **Step 1: Guida**: due percorsi (dentro il repo / fuori dal repo, spec §5.6); comando
  `dotnet run motore-laboratorio.cs -- …` e `--verifica`; le bozze fuori dal repo e l'import in Gestione contenuti
  → Laboratorio; niente traduzione per le schede proprie; §6.3 "linguaggio nuovo" con il passo in più (elenco e
  esecutore anche in `motore-laboratorio.cs`).
- [x] **Step 2: Altri documenti**: nessun riferimento rimasto a `generazione-laboratorio/motore` o
  `dotnet run --project generazione-laboratorio/motore`; `contenuti-e-dati.md` descrive la cartella
  `ContenutiUtente/laboratorio/`, il campo `linguaggio` e il validatore; `architettura-gui.md` la Gestione con
  interruttore e il passaggio dell'esito.
- [x] **Step 3: Verifica**
  Run: `grep -rn "generazione-laboratorio/motore/\|--project generazione-laboratorio" --include=*.md --include=*.cs --include=*.csproj . | grep -v docs/superpowers`
  Expected: nessuna riga.
- [ ] **Step 4: Commit** — `docs: schede proprie del Laboratorio e motore in un file`

## Revisione del piano

Rivisto il 2026-11-30 da agy (Gemini 4 Neon medium): 6 punti, tutti verificati e integrati (controlli del motore
divisi prima/dopo l'esecuzione perché le bozze possono omettere i valori calcolati; `NomeLinguaggio` e tutte le
occorrenze di `IndiceScheda` nella ripresa; test del motore in una sola classe e nome file nelle righe `ERRORE`;
`Json` in `EsitoFileScheda` e Conferma nascosta senza file validi; creazione della sottocartella `<ling>`;
sottotitolo in modalità Laboratorio).
