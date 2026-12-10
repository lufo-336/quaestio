# Contenuti (materie/domande), storage e modello dati

<!-- Spostato da CLAUDE.md il 2026-11-05 per alleggerire il contesto: testo invariato. -->

## Aggiungere materie/domande

Editi `materie.json` e/o aggiungi file in `domande/<materia>/`. I csproj fanno
`<None Include="..\materie.json">` con `Link` per copiarli nei bin a ogni build,
preservando la struttura di sottocartelle. Funziona per console e GUI insieme.

Stato 2026-07-22: **10 materie / 2163 domande** (Cloud Services estesa
100→190 il 19/07, ~70% scenari architetturali, categorie normalizzate a 10;
RESTful API estesa 84→144 il 21/07, taglio misto pratico/teorico, con tre
categorie nuove per l'esercitazione finale TaskFlow: "Autenticazione e JWT",
"Query, paginazione e caching", "Frontend, fetch e CORS"; poi 144→167 il 22/07
con domande di ripasso). **Dal 2026-10-23: 11 materie / 2383 domande**, con
l'aggiunta di **Python** (220 domande, 11 categorie, da Tipi di dati a ORM e
SQLAlchemy). Ripartizione per file: cs 652, sql 248, versioncontrol 236, python
220, frontend 210, cpp 200, cloud 190, restfulapi 167, ux 100, infra 50+50,
cybersecurity 60.
**Dal 2026-11-18: 12 materie / 2483 domande**, con l'aggiunta di **NoSQL**
(100 domande, 13 categorie: MongoDB — query, CRUD, indici, validazione,
aggregation, modellazione e design pattern, import/backup — ed Elasticsearch;
48 teoria / 31 codice / 21 architettura; stile ripreso da una simulazione di
verifica; blocchi `js` per `mongosh` e `http` per le richieste Elasticsearch).

**Attenzione**: i csproj includono `..\domande\**\*.json` (AvaloniaResource +
None). **Qualsiasi** `.json` lasciato in `domande/` — anche temporaneo o
intermedio — finisce nei bin e nell'APK e viene enumerato da `ElencaJson` come
file di domande (schema sbagliato → caricamento rotto). Script e file di
lavoro vanno nello scratchpad, mai in `domande/`.

Nota: dall'8/09/2026 la cartella `docs/` **è nel repo**. Spec, piani e note di
lavoro viaggiano tracciati con git come tutto il resto del progetto.

### Convenzione codice nelle domande

- **Blocchi multiriga**: racchiusi tra triple backtick con identificatore di linguaggio
  obbligatorio (```lang ... ```). Linguaggi ammessi: `python`, `csharp`, `cpp`, `c`, `sql`,
  `html`, `css`, `js`, `bash`, `json`, `http`.
- **Codice inline**: racchiuso tra singoli backtick (`` `inline` ``) in domanda, risposte
  e spiegazione.
- **Risposte**: se sono interamente codice/output vanno tra backtick (es. `` `TypeError` ``, `` `(7, 12)` ``);
  se sono miste (testo + codice), solo la parte di codice va tra backtick (es. ``Solleva `KeyError` ``);
  termini usati come concetto in linguaggio naturale restano testo normale (es. `'Nessuna'`).
- **Righe brevi**: consigliato un massimo di **~60 caratteri** per riga, per garantire la leggibilità
  su smartphone senza obbligare a scrollare in orizzontale.
- **Universalità**: nessun riferimento al contesto del corso (lezioni, slide, docente, dispense, compiti),
  nemmeno dentro i commenti o i nomi di variabile nel codice.
- Per generare o validare banchi vedi `generazione-domande/GUIDA_GENERAZIONE_DOMANDE.md` e il motore
  `quiz-engine.js` (`--audit`).

## Storage condiviso console ↔ GUI

`StorageService` ha due costruttori:
- `StorageService(string cartella)` — legacy
- `StorageService(string cartellaDati, string cartellaUtente)` — quello in uso

`cartellaDati` = output del bin (dove ci sono i JSON copiati). `cartellaUtente`
= cartella per cronologia + sospesi, condivisa fra tutti gli eseguibili.
Default cross-platform via helper statico `StorageService.CartellaUtenteDefault()`:

- Windows: `%APPDATA%\WsaQuiz`
- macOS: `~/Library/Application Support/WsaQuiz`
- Linux: `~/.config/WsaQuiz`

### API

- `storage.CaricaCronologia()` → `List<RisultatoQuiz>` (migrazione lazy: i
  record vecchi senza `Id` ne ricevono uno e il file viene riscritto, una
  volta sola — idempotente)
- `storage.CaricaPause()` → `List<SessionePausa>`
- `storage.SalvaRisultato(RisultatoQuiz)` — append; genera `Guid` se `Id` vuoto
- `storage.SalvaPausa(SessionePausa)` — upsert per `SessioneId`
- `storage.EliminaPausa(string sessioneId)`
- `storage.CaricaPauseLab()` → `List<PausaLaboratorio>` (file separato `laboratorio_in_pausa.json`)
- `storage.SalvaPausaLab(PausaLaboratorio)` — upsert per `SessioneId`
- `storage.EliminaPausaLab(string sessioneId)`
- `storage.EliminaRisultato(string id)`
- `storage.SvuotaCronologia()`

### Modello dati — note

- `Domanda.Id` è uno **SHA256 troncato a 12 char hex** calcolato su
  `testo|risposte|indice_corretta` (`StorageService.GeneraId`). Stabile a riordini,
  cambia se cambia il contenuto. Utile per matching cronologia/sospesi.
  **Nota critica sulle traduzioni**: cambiare il testo (anche solo aggiungendo backtick
  o formattando un blocco di codice) **cambia l'ID della domanda**. Poiché le traduzioni
  in `traduzioni/en/<materia>.json` sono indicizzate per ID, qualsiasi modifica al testo
  richiede di **ri-chiavare le traduzioni** per evitare che diventino orfane e smettano
  di comparire nell'app. Strumenti a supporto in `generazione-domande/strumenti/`:
  - `converti_codice.py --richiava <materiaId> <banco_vecchio.json>`: aggiorna i file di
    traduzione rimappando le vecchie chiavi sui nuovi ID.
  - `coppie_it_en.py`: permette di esportare ed importare domande it/en affiancate (`esporta` / `importa`)
    eseguendo la ri-chiavatura automatica.
- `RisultatoQuiz.Id` è un **Guid stringa** generato in `SalvaRisultato`.
- `OpzioniQuiz.Categorie` usa la chiave `"NomeMateria/Categoria"` per
  supportare multi-materia.
- `QuizService.PreparaDomanda` mescola le risposte e ricalcola l'indice della
  corretta — usare sempre questo, non leggere `Domanda.RispostaCorretta`
  direttamente.
- `RisultatoQuiz.Dettagli` contiene la sequenza completa di `DettaglioRisposta`
  (id, testo, risposta data, corretta, spiegazione, tentativi). Da step 7 ha
  anche 3 campi additivi (`RisposteShufflate`, `IndiceCorrettoShufflato`,
  `IndiceDataShufflato`) che il `CronologiaDettaglioView` ignora ma che
  servono al `QuizView` in view-mode per ricostruire i 4 bottoni colorati
  anche dopo pausa/ripresa. Default vuoto/-1 → backward compatible coi record
  JSON vecchi.
- **Record del Laboratorio in `cronologia.json`**: una sessione di Laboratorio salva un normale
  `RisultatoQuiz` con `Modalita = "Laboratorio"` (`LaboratorioService.Modalita`),
  `MateriaNome = "<Linguaggio> · Laboratorio"` (`LaboratorioService.SuffissoMateria`, es. `"C# · Laboratorio"`)
  e un `DettaglioRisposta` per passaggio con `IdDomanda = "lab:<ling>:<scheda>:<variante>:<passo>"`
  (`passo` = `output` | `bug` | `input` per il codice; `ling = "arch"` e `passo` = `percorso` | `difetto` | `evento`
  per l'architettura), `Categoria` = etichetta canonica italiana del tipo di difetto (`TipiDifetto` o
  `TipiDifettoArch`) e `RisposteShufflate` vuota. Vedi `docs/claude/architettura-gui.md` per
  la macchina a stati e l'integrazione con la UI.

## Schede del Laboratorio

Le schede del Laboratorio di codice vivono in `laboratorio/<linguaggio>/` (nella radice del repo, accanto a
`domande/`), un file `.json` per scheda (un singolo oggetto `SchedaLab`, non una lista). Come `domande/`, la
cartella è inclusa con wildcard in `Wsa.Quiz.App.csproj` (`AvaloniaResource` sotto `Assets\laboratorio\…`) e
in `Wsa.Quiz.Desktop.csproj` (`None` con `CopyToOutputDirectory`): **non lasciare file `.json` temporanei**
dentro `laboratorio/`.

Stato (2026-12-03): **3 linguaggi × 15 schede** (5 per livello, 2 varianti per scheda, tutte con traduzione
inglese), quindi 45 schede / 90 varianti. Livelli: `base` 8–12 righe e 1 difetto; `media` 15–25 righe, 1 difetto,
correzione e 2 trappole; `alta` 30+ righe e 2–3 difetti per la review completa.

- **C# (`cs`)**:
  - `base`: `conta-vocali`, `costo-ore-progetto`, `massimo-lista`, `media-voti`, `rimuovi-prenotazioni`;
  - `media`: `aggiorna-licenze-team`, `estrai-riferimento-oggetto`, `sconto-ordine`, `verifica-accesso`, `verifica-buffer`;
  - `alta`: `elabora-movimenti-conto`, `paginazione-catalogo`, `parser-righe-csv`, `pulizia-cache-ttl`, `rendiconto-interventi`.
- **Python (`py`)**:
  - `base`: `filtra-finestra`, `lotti-spedizione`, `normalizza-email`, `podio-gara`, `somma-premi`;
  - `media`: `budget-categorie`, `merge-intervalli`, `parametri-query`, `variazioni-visite`, `verifica-permessi`;
  - `alta`: `coda-retry-job`, `fatturazione-abbonamenti`, `prenotazione-magazzino`, `prenotazione-sale`, `verifica-sla-servizi`.
- **C / C++ (`cpp`)**:
  - `base`: `conta-parole`, `da-cifre-a-numero`, `inverti-buffer`, `percentuale-alte`, `somma-byte`;
  - `media`: `checksum-pacchetto`, `differenza-orari`, `filtra-codici`, `parsing-chiave-valore`, `validazione-ipv4`;
  - `alta`: `allocatore-blocchi`, `coda-circolare-log`, `compressione-rle`, `interprete-comandi-kv`, `valutatore-rpn`.

### Formato JSON (`wsa.quiz.core/Models/Laboratorio/`)

- **`SchedaLab` (`SchedaLab.cs`)**:
  - `id`: kebab-case ASCII (`^[a-z0-9]+(-[a-z0-9]+)*$`, `ValidatoreImportSchede.IdValido`), unico nel linguaggio (es. `"media-voti"`), senza `:`, `/` o `..`;
  - `linguaggio` (`[JsonPropertyName("linguaggio")]`): id del linguaggio (`"cs"`, `"py"`, `"cpp"`, tra quelli di `LaboratorioService.Linguaggi`). Obbligatorio nei file importati dall'utente (scritto automaticamente dal motore con `--write`); nelle schede incluse può mancare perché `LaboratorioService.CaricaSchede` lo valorizza in base alla cartella (`laboratorio/<ling>/`);
  - `Propria` (`[JsonIgnore]`): `true` per le schede caricate dalla cartella utente (`ContenutiUtenteService.CaricaSchedeUtente`), `false` per le incluse;
  - `titolo`: titolo breve mostrato in testa;
  - `livello`: `"base"`, `"media"` o `"alta"` (`LivelliLab`);
  - `requisito`: 1–3 frasi su cosa deve fare il codice;
  - `chiamata`: istruzioni per il passo 1 (*Prevedi l'output*) che invocano il codice e stampano il risultato (`Console.WriteLine` in C#, `print` in Python);
  - `codiceSano`: `List<string>` (una riga per elemento) del codice corretto; non mostrato all'utente, usato dal motore e dai test per verificare `atteso`;
  - `varianti`: 2–4 oggetti `VarianteLab`.
- **`VarianteLab`**:
  - `id`: kebab-case ASCII (`"v1"`, `"v2"`…), unico nella scheda;
  - `righe`: `List<string>` del codice col difetto mostrato all'utente;
  - `output`: `List<string>` delle righe stampate da `righe` + `chiamata`;
  - `esche`: almeno 2 righe plausibili ma false, tutte distinte fra loro e assenti da `output` (usate nei menu del livello `base` e nelle tessere di `media`/`alta`);
  - `difetti`: `List<DifettoLab>`, esattamente 1 per `base` e `media`, 2–3 per `alta` **elencati dal più grave al meno grave** (il primo fornisce la `Categoria` del `DettaglioRisposta`);
  - `input`: 3–4 oggetti `InputLab` per il passo 3 (*Rompi la funzione*), con `chiamata` distinte, `atteso` (output di `codiceSano`) ed `effettivo` (output di `righe`). `Espone` (`[JsonIgnore]`, `Atteso != Effettivo`) deve essere vero per almeno un input e falso per almeno uno.
- **`DifettoLab` e `TipiDifetto` (`TipiDifetto.cs`)**:
  - `riga`: indice 1-based in `righe` (un solo difetto per riga; la riga non può essere vuota, una sola parentesi `{`/`}` né comparire identica in `codiceSano`);
  - `tipo`: uno dei 10 id fissi di `TipiDifetto.Tutti` (`Confine`, `DivisioneIntera`, `NullVuoto`, `CondizioneInvertita`, `Overflow`, `OperandoSbagliato`, `ConfrontoStringhe`, `MutazioneIterazione`, `EccezioneInghiottita`, `FlussoControllo`), localizzati in `Strings*.resx` con prefisso `Lab_Difetto_`;
  - `indizio`: indica dove guardare senza svelare il difetto (usato nella seconda possibilità di `base`/`media`);
  - `spiegazione`: spiegazione didattica mostrata all'esito e salvata nel dettaglio;
  - `correzione` e `trappole`: obbligatori a livello `media` (`correzione` sostituisce `riga`; `trappole` contiene esattamente 2 righe sbagliate ma plausibili, diverse fra loro, dalla `correzione` e dalla riga difettosa).

### Schede proprie dell'utente (`ContenutiUtente/laboratorio/`) e validatore

- **`ValidatoreImportSchede` (`wsa.quiz.core/Services/ValidatoreImportSchede.cs`)**:
  - `Valida(json, idInclusi, linguaggioCartella = null)` è l'unica fonte dei controlli strutturali in Core (usata sia all'import sia da `LaboratorioCoerenzaTests` sulle schede incluse). Rimuove un eventuale BOM iniziale (`TrimStart('\uFEFF')`), deserializza senza mai lanciare eccezioni all'esterno e verifica: id kebab-case di scheda e varianti (`IdValido`), `linguaggio` presente (o fornito da `linguaggioCartella`) e appartenente a `LaboratorioService.Linguaggi`, assenza di collisione con `(linguaggio, id)` delle schede incluse, campi non vuoti, livello valido, 2–4 varianti, esche ≥ 2 non vuote/uniche/fuori da `output`, 1 difetto per `base`/`media` e 2–3 per `alta` con righe in range e tipi nel vocabolario, `correzione` e 2 `trappole` distinte per `media`, 3–4 input con chiamate distinte di cui almeno uno che espone il difetto e almeno uno no.
  - `ValidaLotto(file, idInclusi, idPropri)` valida una selezione multipla di file JSON restituendo `List<EsitoFileScheda>` (`NomeFile`, `Json` senza BOM, `Scheda`, `Errori`, `Sostituisce`): segnala in errore i duplicati `(linguaggio, id)` dentro lo stesso lotto e imposta `Sostituisce = true` se `(linguaggio, id)` coincide con una scheda propria già presente (il reimport aggiorna la scheda esistente senza duplicarla).
- **`ContenutiUtenteService` (`CaricaSchedeUtente`, `SalvaSchedaUtente`, `EliminaSchedaUtente`)**:
  - Le schede importate dall'utente vivono in `<cartellaUtente>/ContenutiUtente/laboratorio/<ling>/<id>.json`.
  - Scritture ed eliminazioni passano **esclusivamente** per `StorageService.ScriviAtomico` e `StorageService.EliminaFile` (necessario per la persistenza su `localStorage` in WebAssembly), creando la sottocartella `<ling>` prima di scrivere e verificando linguaggio, id kebab-case e che `Path.GetFullPath` resti sotto `ContenutiUtente/laboratorio/`.
  - `CaricaSchedeUtente()` legge i `.json` per ciascun linguaggio di `LaboratorioService.Linguaggi`, li valida con `ValidatoreImportSchede.Valida(json, [], ling)`, salta i file corrotti o non validi con un messaggio su `Console.Error` e imposta `Propria = true`. Sulle schede proprie non si applicano file di traduzione.
- **Unione e ripresa pause (`LaboratorioService`)**:
  - `LaboratorioService.UnisciSchede(incluse, proprie)` unisce le due liste mantenendo le incluse per prime e scartando (con avviso su `Console.Error`) eventuali schede proprie che avessero lo stesso `(Linguaggio, Id)` di un'inclusa.
  - `LaboratorioService.RicostruisciPausa(pausa, schede)` ricostruisce le coppie `(SchedaLab, VarianteLab)` saltando le schede/varianti eliminate dopo la creazione della pausa e scalando `IndiceScheda` di 1 per ogni voce saltata prima dell'indice corrente; dichiara la pausa orfana (`InvalidOperationException(Strings.Lab_PausaOrfana)`) solo se non resta alcuna scheda da svolgere.

### Convenzioni: script, eccezioni, cultura

- **Script C#**: `codiceSano` e `righe` sono codice C# valido come script top-level (funzioni a livello superiore, senza `class Program` o `Main`), eseguito con gli using impliciti `System`, `System.Linq`, `System.Collections.Generic`, `System.Text`.
- **Eccezioni non gestite**: se l'esecuzione solleva un'eccezione, l'output registrato in `output`, `atteso` o `effettivo` consiste nelle eventuali righe stampate fino a quel punto seguite da una riga `!NomeEccezione` (es. `!NullReferenceException`, `!DivideByZeroException`, `!ArgumentOutOfRangeException`). Nelle stringhe multilinea (`chiamata`, `atteso`, `effettivo`) le righe sono separate da `\n`.
- **Script Python** (`laboratorio/py/`): modulo Python 3 con funzioni a livello superiore, la `chiamata` stampa con `print(...)`. Gli output sono quelli reali di `print` (`True`, `None`, `90.0`, `[1, 2]`); un'eccezione non gestita dà `!NomeEccezione` (es. `!ZeroDivisionError`), un `SyntaxError`/`IndentationError` conta come "non compila" (ammesso solo nelle trappole). Il motore lancia `py -3` su Windows e `python3` altrove: per eseguire o verificare schede Python serve Python 3 installato.
- **C / C++** (`laboratorio/cpp/`): funzioni libere compilate con `g++ -std=c++17 -O0 -w` (da installare a parte; su Windows MinGW-w64). Il motore (`EsecutoreLab.EseguiCpp`) antepone un preambolo fisso con gli header standard e `using namespace std;` e genera la `main`: un'eccezione non gestita dà `!NomeTipo` senza `std::` (es. `!out_of_range`), un segnale fatale `!SIGSEGV`/`!SIGFPE`/`!SIGABRT` tramite un gestore installato nella `main` (uguale su Linux, macOS e Windows), un errore di `g++` conta come "non compila". Le schede non devono contenere comportamento indefinito (regola in §6.2 della guida): controllo utile con `-fsanitize=undefined,bounds-strict -fsanitize-trap=all -D_GLIBCXX_DEBUG` (su Fedora mancano libasan/libubsan, la modalità trap non ne ha bisogno).
- **Cultura invariante**: tutti gli output sono valutati con `CultureInfo.InvariantCulture` (decimali col punto, es. `7.5`). Nell'esecutore C# del motore (`generazione-laboratorio/motore-laboratorio.cs`, `EsecutoreLab.EseguiCSharp`), oltre a impostare `CultureInfo.CurrentCulture = CultureInfo.InvariantCulture`, lo `StringWriter` passato a `Console.SetOut` va costruito esplicitamente con `new StringWriter(CultureInfo.InvariantCulture)`: `TextWriter` fissa infatti il proprio `FormatProvider` al momento della costruzione, perciò un `new StringWriter()` senza argomenti cattura la cultura del sistema operativo (formattando `7,5` su macchine italiane).

### Scrivere schede nuove (`generazione-laboratorio/motore-laboratorio.cs`)

Guida (`GUIDA_GENERAZIONE_SCHEDE.md`, riusabile come prompt per un'IA) e motore (`motore-laboratorio.cs`) vivono in
`generazione-laboratorio/` e sono incorporati come `AvaloniaResource` in `Wsa.Quiz.App.csproj` per essere scaricabili
dall'app (*Gestione contenuti → Laboratorio → Genera con l'IA*). Il motore è un'applicazione file-based .NET 10 in
**un solo file** (`#:package Microsoft.CodeAnalysis.CSharp.Scripting@5.12.0`, `#:property PublishAot=false`),
indipendente dal repo:

- **Preparazione bozza**: `dotnet run generazione-laboratorio/motore-laboratorio.cs -- <bozza.json> <cs|py|cpp> [--write]`
  controlla i vincoli strutturali prima dell'esecuzione, esegue il codice, calcola `output`/`atteso`/`effettivo`,
  verifica esche, input, correzione e trappole e, con `--write`, scrive il JSON finale comprensivo del campo
  `"linguaggio"`. Se lanciato **dentro il repo** (trova `Wsa.Quiz.sln` risalendo le cartelle) scrive in
  `laboratorio/<ling>/<id>.json` (ricalcolando anche in posto una scheda già lì); **fuori dal repo** scrive
  `<id>.json` accanto alla bozza, rifiutando di sovrascriverla se il percorso coincide.
- **Verifica rigorosa**: `dotnet run generazione-laboratorio/motore-laboratorio.cs -- --verifica <file.json>...`
  controlla una o più schede già scritte in un solo processo (Roslyn si avvia una volta sola), senza scrivere nulla,
  stampando `OK <nome file>` oppure `ERRORE <nome file>: <messaggio>` ed uscendo con codice 1 su qualunque errore
  strutturale o differenza fra i valori nel file e quelli ricalcolati.

### Verifica con i test

L'app non compila né esegue codice sul dispositivo: confronta solo le scelte dell'utente con i valori del JSON.
La validazione avviene in sviluppo con:

```powershell
dotnet test wsa.quiz.core.tests --filter "Laboratorio|Motore|ValidatoreImportSchede|SchedeUtente|RipresaPausaLab"
```

- **`LaboratorioCoerenzaTests`**: valida ogni scheda inclusa tramite `ValidatoreImportSchede.Valida`, controlla l'unicità degli id per linguaggio e verifica la completezza delle traduzioni inglesi.
- **`MotoreLaboratorioTests`**: lancia `dotnet run generazione-laboratorio/motore-laboratorio.cs -- --verifica` su tutte le schede incluse, testa la scrittura fuori dal repo e verifica che le 6 schede rotte di prova (`wsa.quiz.core.tests/Dati/SchedeRotte/*.json`) siano rifiutate **sia** da `ValidatoreImportSchede.Valida` **sia** da `motore-laboratorio.cs -- --verifica` (impedendo che i controlli in Core e quelli nel motore divergano).
- **`ValidatoreImportSchedeTests`, `SchedeUtenteTests`, `RipresaPausaLabTests`**: coprono i casi d'errore e di lotto del validatore, il ciclo salvataggio/caricamento/eliminazione/unione delle schede proprie e la ripresa delle pause quando vengono eliminate schede proprie.

### Traduzioni (`traduzioni/en/laboratorio/`)

Ogni scheda inclusa ha un file di sovrapposizione in `traduzioni/<lingua>/laboratorio/<linguaggio>/<schedaId>.json`
(es. `traduzioni/en/laboratorio/cs/media-voti.json`), deserializzato in `TraduzioneScheda`
(`wsa.quiz.core/Models/Laboratorio/TraduzioneScheda.cs`). Le schede proprie importate dall'utente non usano file di traduzione.

- Si traducono **solo i testi didattici**: `titolo`, `requisito` e, per ciascuna variante in `varianti[<varId>].difetti` (stesso numero e stesso ordine di `VarianteLab.Difetti`), `indizio` e `spiegazione`.
- Codice (`codiceSano`, `righe`, `chiamata`, `correzione`, `trappole`), `output`, `esche` e `input` restano nel JSON principale: essendo verificati da Roslyn non vengono duplicati.
- Poiché l'`id` della scheda e gli id delle varianti sono fissi, modificare il testo italiano non richiede alcuna ri-chiavatura. `LaboratorioService.CaricaSchede(fonte, lingua)` applica la traduzione in modo non bloccante (file assente/corrotto o numero di difetti discorde → resta l'italiano con avviso su `Console.Error`), mentre `LaboratorioCoerenzaTests.Scheda_HaTraduzioneEnCoerente` e `TraduzioniEnLab_NessunFileSenzaScheda` verificano che ogni scheda abbia la traduzione inglese allineata e che non ci siano file orfani.

### Aggiungere un linguaggio

1. Aggiungere la coppia `(Id, Nome)` a `LaboratorioService.Linguaggi` in `wsa.quiz.core/Services/LaboratorioService.cs` (es. `("py", "Python")`).
2. Creare i file delle schede in `laboratorio/<id>/*.json` e le traduzioni in `traduzioni/en/laboratorio/<id>/*.json` (i glob `..\laboratorio\**\*.json` e `..\traduzioni\**\*.json` nei csproj li includono già).
3. La UI in `HomeView` e in `GestioneContenutiView` elenca automaticamente i linguaggi di `LaboratorioService.Linguaggi` e registra i risultati in cronologia/statistiche come `"<Nome> · Laboratorio"`.
4. Aggiungere l'`id` a `MotoreConfig.Linguaggi` e l'esecutore del nuovo linguaggio in `generazione-laboratorio/motore-laboratorio.cs` (`EsecutoreLab.Esegui` smista per id: Roslyn per `cs`, `EseguiPython` per `py`): lo usano sia il motore sia `MotoreLaboratorioTests` (`--verifica`). Dettagli e convenzioni: `generazione-laboratorio/GUIDA_GENERAZIONE_SCHEDE.md`, sezione 6.3.

## Schede del Laboratorio di architettura

Le schede di architettura vivono in `laboratorio/arch/` (un `.json` per scheda, incluse dai wildcard dei `.csproj`;
non lasciare `.json` temporanei nella cartella) e rappresentano una famiglia separata con formato, servizio e UI
propri (`ArchitetturaService.IdTema = "arch"`, `NomeCanonico = "Architettura"`, `MateriaNome = "Architettura · Laboratorio"`).
`"arch"` **non** entra in `LaboratorioService.Linguaggi` e in v1 non supporta import/eliminazione di schede proprie
dell'utente né il download della guida dall'app.

### Formato JSON (`wsa.quiz.core/Models/Laboratorio/Architettura/SchedaArch.cs`)

- **`SchedaArch`**: `id` (kebab-case ASCII, `ValidatoreImportSchede.IdValido`), `titolo`, `livello` (`base`, `media`, `alta`),
  `scenario` (sistema reale con numeri e requisiti), `operazione` (flusso normale per il passo 1), `varianti` (2–4 `VarianteArch`).
- **`VarianteArch`**:
  - `id`: identificativo unico nella scheda (es. `"v1"`, `"v2"`);
  - `componenti`: lista di `ComponenteArch` (`id`, `nome`, `dettaglio`, `ruolo`, `riga` ≥ 0, `colonna` 0..2 senza caselle sovrapposte, `istanze` ≥ 1, `conStato`, `esposto`);
  - `collegamenti`: lista di `CollegamentoArch` (`id` unico anche rispetto ai componenti, `da`, `a`, `etichetta`, `operazione`, `sincrono`);
  - `percorso`: ≥ 2 id di componenti tali che ogni coppia consecutiva abbia un collegamento `da -> a`, più `spiegazionePercorso`;
  - `difetti`: lista di `DifettoArch`, **1** per `base`/`media` e **2–3** (dal più grave al meno grave) per `alta`, con
    `elementi` (id di componenti o collegamenti, **insiemi disgiunti** fra difetti della stessa variante), `tipo`,
    `indizio`, `spiegazione` e `correzioni` (a `media` esattamente **3** `CorrezioneArch` `{ testo, giusta }` con una sola
    `giusta: true`; assenti/vuote a `base` e `alta`);
  - `eventi`: 3–4 `EventoArch` (`testo`, `esito`, `espone`), con almeno un evento che espone e almeno uno che non espone.

### Vocabolari fissi (`VocabolariArch.cs`)

- **`TipiDifettoArch`** (10 voci, localizzate in `Strings*.resx` con prefisso `Lab_DifettoArch_`): `PuntoSingoloGuasto`,
  `ChiamateSincroneCatena`, `DatabaseCondiviso`, `MancaCoda`, `StatoSulNodo`, `Cache`, `TimeoutRetryIdempotenza`,
  `DoppiaScrittura`, `InternoEsposto`, `NessunLimiteTraffico`.
- **`RuoliArch`** (6 voci): `client`, `ingresso`, `servizio`, `archivio`, `coda`, `cache`.
- **`OperazioniArch`** (4 voci): `richiesta`, `lettura`, `scrittura`, `pubblicazione`.

### Correzione, traduzioni e guida (`ArchitetturaService.cs`)

- **Passo 1 (`PercorsoCorretto`)**: a `base` richiede `[ultimo componente di percorso con ingresso di operazione "scrittura"]`
  (o l'ultimo del percorso se nessuno); a `media` l'insieme esatto (ordine libero); ad `alta` la sequenza esatta.
- **Passo 2 (`PunteggioReview` ad `alta`)**: per ogni difetto con segni sul suo insieme, `+1` se c'è almeno un segno col
  tipo giusto (meno `1` per ogni altro segno nell'insieme con tipo diverso), altrimenti `+0.5` meno `1` per ogni segno
  oltre il primo; `-1` per ogni segno su elementi fuori da tutti gli insiemi; totale diviso `Difetti.Count` e clampato
  in `[0, 1]` (valutato con `LaboratorioService.EsitoReview`). `CategoriaPassoDifetto` restituisce l'etichetta canonica
  italiana del primo difetto mancato o col tipo sbagliato (altrimenti `Difetti[0]`).
- **Traduzioni (`traduzioni/<lingua>/laboratorio/arch/<id>.json`, `TraduzioneSchedaArch`)**: sovrappongono `titolo`,
  `scenario`, `operazione` e, per id variante, `spiegazionePercorso`, `componenti` (`nome`/`dettaglio`), `collegamenti`
  (`etichetta`), e le liste posizionali `difetti` (`indizio`, `spiegazione`, `correzioni`) ed `eventi` (`testo`, `esito`).
  In `ArchitetturaService.CaricaSchede` la sovrapposizione è non bloccante (file assente/corrotto o conteggi posizionali
  discordi lasciano in italiano i testi interessati).
- **Guida di generazione**: `generazione-laboratorio/GUIDA_SCHEDE_ARCHITETTURA.md` documenta il formato completo, i confini
  fra tipi vicini, i limiti di lunghezza sullo schema (`nome` ≤ 18, `dettaglio` ≤ 22, `etichetta` ≤ 12) e gli errori comuni.

### Verifica (3 livelli, senza motore d'esecuzione)

1. **`ValidatoreSchedeArch.Verifica` (`wsa.quiz.core/Services/ValidatoreSchedeArch.cs`)**: controlla coerenza strutturale
   e 6 regole di plausibilità automatiche (`PuntoSingoloGuasto`, `ChiamateSincroneCatena`, `DatabaseCondiviso`,
   `StatoSulNodo`, `InternoEsposto`, `DoppiaScrittura`). `ArchitetturaService.CaricaSchede` scarta senza eccezioni i
   file illeggibili o respinti da `Verifica`. I test in `ValidatoreSchedeArchTests` coprono schede valide e rotte (`wsa.quiz.core.tests/Dati/SchedeArch/`).
2. **`ArchitetturaCoerenzaTests` (`wsa.quiz.core.tests/ArchitetturaCoerenzaTests.cs`)**: verificabile con
   `dotnet test wsa.quiz.core.tests --filter Architettura`; controlla unicità degli `id`, `ValidatoreSchedeArch.Verifica`,
   presenza e allineamento completo delle traduzioni `en` e assenza di file di traduzione orfani (in `LaboratorioCoerenzaTests`
   e `MotoreLaboratorioTests` la cartella `arch` è esclusa).
3. **Review di un secondo modello**: obbligatoria per lotto sui 4 tipi senza regola automatica (`MancaCoda`, `Cache`,
   `TimeoutRetryIdempotenza`, `NessunLimiteTraffico`) e sui confini fra tipi vicini.

## Livelli del Laboratorio di git

I livelli di Git vivono nella cartella **piatta** `laboratorio/git/` (`GitLabService.IdTema = "git"`, inclusa dai wildcard
dei `.csproj`; non lasciare `.json` temporanei, il caricamento non è ricorsivo). Come `arch`, `"git"` non entra in
`LaboratorioService.Linguaggi`, non supporta import/eliminazione di schede proprie né download di guide dall'app, e non
produce record `RisultatoQuiz` in `cronologia.json`. Stato: **4 stage / 20 livelli** (4 nello stage 1, 5 nello stage 2,
5 nello stage 3, 6 nello stage 4).

### Formato JSON (`wsa.quiz.core/Models/Laboratorio/Git/LivelloGit.cs`)

- **`StageGit` (`laboratorio/git/stage.json`, array ordinato per `ordine` poi `id`)**:
  - `id` (`"1"`..`"4"`), `ordine` (`>= 1`), `nome`, `categorie` (categorie di `versioncontrol`), `idDomande` (id calcolati
    da `StorageService.GeneraId`, 12 char hex).
- **`LivelloGit` (`<stage>-<nn>-<id>.json`)**:
  - `id`: kebab-case ASCII (`ValidatoreImportSchede.IdValido`), univoco fra tutti i livelli;
  - `stage`: id di uno stage in `stage.json`;
  - `ordine`: intero `>= 1` unico nello stage;
  - `titolo` e `spiegazione` (2–4 righe richiudibili);
  - `preparazione`: `List<string>` di comandi eseguiti su `RepoSimulato` vuoto (ignora `comandiAmmessi`);
  - `comandiAmmessi`: `List<string>` di forme canoniche ammesse (`GitLabService.FormeComandiValide`), usate da parser e chip;
  - `condizioni`: `List<CondizioneGit>` (`tipo`, `argomenti`, `testo` opzionale);
  - `soluzione`: `List<string>` di comandi di riferimento, tutti con forma in `comandiAmmessi`;
  - `mostraZone`: `bool` (mostra la barra working directory / staging / HEAD; `true` negli stage 1 e 3, `false` in 2 e 4).
- **`GitLabService.CaricaLivelli` / `Verifica`**: `CaricaLivelli(fonte, lingua)` scarta senza eccezioni file rotti, id
  duplicati o respinti da `Verifica(livello)`, che controlla campi obbligatori, forme valide, condizioni valide,
  `preparazione` senza errori, **almeno una condizione falsa all'inizio** e **tutte vere** dopo `soluzione`.

### Comandi ammessi e finti (`ParserComandiGit.cs`, `RepoSimulato.cs`)

`ParserComandiGit.Analizza` assegna a ogni comando una `Forma` canonica riconosciuta da `GitLabService.FormeComandiValide`:

- **Finti sui file** (senza prefisso `git`): `crea` (`crea <file>` o `crea <file> "r1|r2|..."`), `modifica` (`modifica <file>`
  appende `"modifica n. k su <branch/commit>"`; `modifica <file> <n> "testo"` sostituisce la riga 1-based), `elimina`
  (`elimina <file>`), `risolvi` (`risolvi <file> <n> nostro|loro|entrambi`, dove `<n>` è il blocco in conflitto **ancora aperto**
  1-based; equivale ai bottoni del pannello conflitti e porta il file risolto nella working directory).
- **Stage 1 (Zone e commit)**: `status`, `add` (`<file>` o `.`), `commit`, `commit -m`, `log` (`--oneline`, `--all`), `diff` (`--staged`).
- **Stage 2 (Branch e merge)**: `branch` (incluso `branch <nome> <partenza>`), `branch -d`, `branch -D`, `switch`,
  `switch -c`, `checkout`, `checkout -b`, `merge`, `merge --abort`.
- **Stage 3 (Annullare)**: `restore`, `restore --staged`, `revert` (nuovo commit inverso con `Annullate`), `reset`,
  `reset --soft`, `reset --mixed`, `reset --hard`, `reflog` (riferimenti `HEAD`, branch, `C1`/`C3′`, `~n`, `^n`, `HEAD@{n}`).
- **Stage 4 (Rebase e storia)**: `commit --amend` (`-m` o `--no-edit`), `switch --detach` (e `checkout <c>`), `rebase`,
  `rebase --continue`, `rebase --skip`, `rebase --abort`, `cherry-pick`, `cherry-pick --continue`, `cherry-pick --abort`.

### Condizioni sullo stato (`ValutatoreCondizioni.cs`)

19 tipi supportati in `ValutatoreCondizioni.Vera` e `Verifica` (`Testo` usa `c.Testo` se valorizzato, altrimenti `Strings*.resx`):

- **Branch e HEAD**: `SuBranch(b)`, `HeadStaccato()`, `BranchEsiste(b)`, `BranchNonEsiste(b)`, `BranchPuntaA(b, C)`, `StessoCommit(r1, r2)`.
- **Storia e modifiche**: `BranchContieneModifiche(b, C1, ...)`, `BranchNonContieneModifiche(b, C1, ...)` (tracciano gli id di
  modifica attivi, incluse copie `C′` e squash, escludendo quelli annullati da `revert` attivi), `CommitInStoria(b, C)`,
  `ModificaAnnullata(b, C)`, `StoriaLineare(b)`, `NumeroCommit(b, "n")`.
- **Zone e operazioni**: `Pulito()`, `InStaging(f)`, `ModificatoNonInStaging(f)`, `NonTracciato(f)`, `FileNonEsiste(f)`,
  `FileContiene(f, testo, zona)` (`zona`: `"lavoro"`, `"staging"` o `"HEAD"`), `NessunaOperazioneInCorso()`.

### Traduzioni e guida (`traduzioni/en/laboratorio/git/`, `GUIDA_LIVELLI_GIT.md`)

- **Traduzioni (`TraduzioneLivelloGit`, `TraduzioneStageGit`)**: `traduzioni/<lingua>/laboratorio/git/<livelloId>.json`
  sovrappone `titolo`, `spiegazione` e la lista posizionale opzionale `condizioni` (`string[]`, stessa lunghezza di
  `LivelloGit.Condizioni`); `traduzioni/<lingua>/laboratorio/git/stage.json` sovrappone i nomi degli stage (`id`, `nome`).
  Comandi, preparazione e soluzione restano nel JSON principale.
- **Guida**: `generazione-laboratorio/GUIDA_LIVELLI_GIT.md` documenta formato, esempio completo, condizioni, regole di
  progetto (righe tutte diverse nei file; niente `commit --amend --no-edit` nei JSON perché disallinea le etichette `C<n>`
  su `git` vero) ed elenco dei 20 livelli.

### Progresso (`laboratorio_git.json`, `ProgressoGit`)

Il progresso del percorso è separato da `cronologia.json` e vive in `<cartellaUtente>/laboratorio_git.json` (`StorageService.CaricaProgressoGit()`
e `SalvaProgressoGit(ProgressoGit)` via `ScriviAtomico`, con supporto `OnFilePersisted` su WebAssembly; file assente, vuoto o
corrotto → `ProgressoGit` vuoto senza eccezioni). `ProgressoGit.Completati` mappa `livello.Id → RecordLivelloGit { MiglioriComandi, Data }`
e `ProgressoGit.Registra(id, comandi, data)` aggiorna il record solo quando `comandi < esistente.MiglioriComandi`.

### Verifica con `git` vero (`GitCoerenzaTests`, `GitVeroTests`)

- `LaboratorioCoerenzaTests` e `MotoreLaboratorioTests` escludono `git` (come `arch`).
- **`GitCoerenzaTests`** (`wsa.quiz.core.tests/Git/GitCoerenzaTests.cs`): valida `stage.json`, verifica che ogni stage abbia
  almeno 5 domande esistenti in `versioncontrol` (`StageJson_DomandeCollegateEsistono`), unicità di `id` e `(stage, ordine)`,
  `GitLabService.Verifica`, traduzioni `en` allineate e assenza di file orfani.
- **`GitVeroTests` + `EsecutoreGitVero`** (`[Trait("Categoria", "GitVero")]`, escludibile con `--filter "Categoria!=GitVero"`):
  esegue in parallelo sul simulatore e su `git` vero (repo temporaneo isolato con `GIT_CONFIG_GLOBAL` vuoto, `GIT_CONFIG_NOSYSTEM=1`,
  `LC_ALL=C`, `user.name`/`user.email` locali, `init -q -b main`) le **20 sequenze di prova** (controllo a ogni riga) e
  `Preparazione` + `Soluzione` di **tutti i livelli** (controllo finale), confrontando branch, `HEAD`, stati dei file,
  conflitti, contenuti su disco, numero di commit raggiungibili, merge commit (`--min-parents=2`), albero e prefisso `C<n>`
  in punta ai branch. Se `git` manca nel `PATH` il test fallisce esplicitamente; nel confronto **git vero vince**.
- **Comportamenti allineati e limiti noti**:
  - `FusioneRighe` usa diff LCS mentre `git` usa diff histogram: con **righe ripetute** nello stesso file merge e rebase possono
    allineare diversamente (nei livelli e nelle sequenze si usano righe tutte diverse).
  - Il merge riga per riga replica `xdiff` (`XDL_MERGE_ZEALOUS`): spezza i conflitti sulle righe comuni interne e riunisce
    i conflitti separati solo da **≤ 3 righe neutre** (`MaxRigheFraConflitti = 3`), tenendoli separati se in mezzo c'è una
    modifica di un solo lato.
  - `RepoSimulato.EseguiRebase` salta i commit la cui impronta patch (`ImprontaPatch`, stile `git patch-id`) è già presente
    nell'upstream; durante un conflitto di rebase, `git rebase --continue` senza differenze residue (`AlberiUguali(headFiles, _indice)`)
    **scarta il commit** e prosegue (comportamento `git` 2.56 backend merge), mentre `git cherry-pick --continue` senza
    differenze rifiuta l'operazione.
