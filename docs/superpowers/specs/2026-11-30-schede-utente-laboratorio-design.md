# Schede proprie del Laboratorio e motore autonomo — design

**Data:** 2026-11-30 · **Stato:** bozza, da approvare (Luca)

## 1. Intento

Oggi chiunque può aggiungere **domande** proprie: in Gestione contenuti scarica guida e
`quiz-engine.js`, genera un JSON con un'IA e lo importa. Per il **Laboratorio di codice** questo non
esiste: le schede arrivano solo da quelle incluse nell'app, e il motore che le prepara
(`generazione-laboratorio/motore/`) funziona solo dentro il repo.

Luca vuole lo stesso giro anche per il Laboratorio, **anche per altre persone** (es. compagni di corso
senza il repo): scaricare guida e motore dall'app, generare schede proprie, importarle e gestirle.

## 2. Obiettivi, non-obiettivi, anti-obiettivi

**Obiettivi**
- Motore delle schede **in un solo file** scaricabile dall'app e lanciabile fuori dal repo.
- Gestione contenuti con una parte **Laboratorio**: elenco schede per linguaggio, import, elimina,
  download di guida e motore.
- Le schede importate compaiono nel Laboratorio come le incluse.

**Non-obiettivi**
- Nascondere le schede incluse (le materie lo permettono, le schede per ora no).
- Traduzioni delle schede importate: si mostrano come sono scritte, in qualunque lingua dell'interfaccia.
- Linguaggi nuovi: l'import accetta solo i linguaggi di `LaboratorioService.Linguaggi` (oggi `cs`, `py`).
- Eseguire il codice nell'app (sul telefono non c'è né Python né compilatore).
- Eseguibili precompilati del motore (variante B, scartata).

**Anti-obiettivi** (sarebbe un fallimento anche se "funziona")
- Una scheda importata con chiave sbagliata (difetto su riga inesistente, esca uguale all'output) che
  arriva all'utente: i controlli strutturali all'import devono fermarla.
- Due copie dei controlli o del motore che divergono nel tempo.
- Rompere cronologia, statistiche o pause quando una scheda propria viene eliminata.

## 3. Vincoli

- .NET 10, Avalonia 12, code-behind (niente MVVM), stringhe in `Strings.resx` + `Strings.en.resx`.
- Deve funzionare dove oggi funziona l'import delle domande (desktop, Android, iOS, browser).
- Cartella dati utente `WsaQuiz` invariata; contenuti utente sotto `ContenutiUtente/`.
- Le trappole di `docs/claude/trappole.md` (compiled bindings con `x:DataType`, ecc.).

## 4. Approcci considerati (per il motore)

- **A. Un file C# eseguito con `dotnet run file.cs`** (app "file-based" di .NET 10, pacchetti con
  `#:package`). Un file leggibile di pochi KB, stesso schema di `quiz-engine.js`. Richiede l'SDK
  .NET 10 anche per schede Python (più l'interprete). **Scelto da Luca.**
- B. Eseguibili self-contained per Windows/macOS/Linux sulla Release: niente SDK per C#, ma ~70 MB
  per sistema (solo link, non scaricabile dall'app) e workflow più pesante. Scartato.
- C. Riscrittura in JavaScript: per il C# servirebbe comunque .NET. Scartato.

Forma di Gestione contenuti: **A, segue l'interruttore globale Quiz | Laboratorio** come Cronologia,
Sospesi, Statistiche (scelta di Luca). Scartata B (due sezioni nella stessa pagina): pagina troppo
lunga sul telefono.

## 5. Design

### 5.1 Motore in un file
- `generazione-laboratorio/motore-laboratorio.cs`, app file-based: `#:package
  Microsoft.CodeAnalysis.CSharp.Scripting@5.12.0` (stessa versione di oggi), nessun riferimento al
  repo. Contiene le classi del formato scheda che gli servono, l'esecutore (oggi `EsecutoreLab.cs`),
  l'elenco dei linguaggi supportati e i controlli di oggi (`Program.cs`), con lo stesso output a
  console (righe `ERRORE`/`AVVISO`, exit 1 su errore, dry run senza `--write`).
- **Controlli strutturali anche nel motore**, prima di eseguire il codice (livello valido, 2–4
  varianti, righe dei difetti nel range, tipi di difetto nel vocabolario, trappole e input nei
  conteggi previsti, id nel formato di §5.2): chi lo usa fuori dal repo non ha `dotnet test`, e oggi
  una riga fuori range fa crashare il motore (`Program.cs:104`). Gli errori escono come `ERRORE`.
- Uso: `dotnet run motore-laboratorio.cs -- <bozza.json> <cs|py> [--write]`.
- Destinazione con `--write`: se lanciato **dentro il repo** (trova `Wsa.Quiz.sln` risalendo) scrive
  in `laboratorio/<ling>/<id>.json` come oggi, anche ricalcolando in posto un file che è già lì;
  **fuori dal repo** scrive `<id>.json` accanto alla bozza, e se il percorso coincide con la bozza
  stessa dà errore invece di sovrascriverla.
- Il JSON scritto contiene anche il campo **`linguaggio`** (`cs`/`py`), così l'import sa dove va.
- **Modalità `--verifica <file>...`**: rigorosa, in un solo processo (Roslyn parte una volta).
  Per ogni scheda ricalcola output, atteso, effettivo, correzioni e trappole e dà exit 1 su
  **qualunque** differenza con quanto scritto nel file (oggi il motore corregge in silenzio o dà solo
  `AVVISO`). Non scrive niente. Il linguaggio lo prende dal campo o, se manca, dalla cartella
  `laboratorio/<ling>/`.
- Il progetto `generazione-laboratorio/motore/` (con `EsecutoreLab.cs`) viene **eliminato**: il file
  singolo è l'unico motore e l'unico esecutore. `LaboratorioEsecuzioneTests` smette di linkare
  `EsecutoreLab.cs` e lancia **una volta** `dotnet run generazione-laboratorio/motore-laboratorio.cs
  -- --verifica` su tutte le schede incluse, aspettandosi exit 0 (stampa l'output del motore se fallisce).
  Nota: un `.csproj` non può includere il file (direttive `#:` e top-level statements), e le app
  file-based non hanno una direttiva per includere altri `.cs`: per questo si passa dal processo.

### 5.2 Validatore delle schede (Core)
- `SchedaLab.Linguaggio` oggi ha `[JsonIgnore]`: diventa un campo JSON `linguaggio`. Le schede
  incluse continuano a non averlo: `CaricaSchede` lo imposta dalla cartella come oggi.
- Nuovo `ValidatoreImportSchede` in `wsa.quiz.core/Services`, sul modello di
  `ValidatoreImportDomande`, indicativamente
  `(SchedaLab? scheda, List<string> errori) Valida(string json, IEnumerable<(string Linguaggio, string Id)> idInclusi, string? linguaggioCartella = null)`.
  Con `linguaggioCartella` (usato dai test sulle incluse) il campo `linguaggio` può mancare; all'import
  è obbligatorio. Un errore rifiuta la scheda.
- Controlli: i controlli **strutturali** oggi in `LaboratorioCoerenzaTests` (righe dei difetti
  esistenti, tipi di difetto nel vocabolario, una correzione per i difetti del livello media, esche
  diverse dall'output e fra loro, almeno un input che espone e uno no, conteggi varianti, livello
  valido…) più:
  - `linguaggio` fra quelli supportati;
  - **id di scheda e di variante in kebab-case ASCII** (`^[a-z0-9]+(-[a-z0-9]+)*$`): l'id diventa nome
    di file e parte delle chiavi di pausa (`<scheda>/<variante>`) e cronologia (`lab:…:…`), quindi
    niente `/`, `..`, `:` (oggi i test vietano solo `:`). Le 18 schede incluse vanno già bene o si
    sistemano;
  - `(linguaggio, id)` uguale a una scheda **inclusa**: rifiutata.
- `(linguaggio, id)` uguale a una scheda **propria** già importata: non è un errore, è un
  **aggiornamento** (chi rigenera una scheda col motore deve poterla reimportare). L'anteprima lo dice
  ("sostituisce la scheda esistente") e Conferma la sovrascrive. Scelta di Claude.
- Due file **dello stesso import** con lo stesso `(linguaggio, id)`: il secondo è in errore
  nell'anteprima.
- `LaboratorioCoerenzaTests` passa a usare il validatore sulle schede incluse: una sola fonte dei
  controlli in Core. I controlli che hanno senso solo per le incluse (es. traduzioni presenti) restano
  nei test.
- I controlli strutturali esistono quindi in due posti (Core e motore, che non può dipendere da Core).
  Contro la divergenza: un piccolo insieme di schede rotte di prova (una per errore principale) in
  `wsa.quiz.core.tests`, che **sia** il validatore **sia** `motore --verifica` devono rifiutare.
- Messaggi in it/en, numerati per variante come quelli delle domande.

### 5.3 Schede proprie: salvataggio e caricamento
- `ContenutiUtenteService`: cartella `ContenutiUtente/laboratorio/<ling>/<id>.json`; metodi per
  elencare, aggiungere (scrive il file così com'è stato validato) ed eliminare.
- Scritture ed eliminazioni **solo** tramite `StorageService.ScriviAtomico` / `StorageService.EliminaFile`:
  nel browser sono loro a salvare su `localStorage`; un `File.WriteAllText` diretto funzionerebbe su
  desktop e telefono ma perderebbe le schede al ricaricamento della pagina.
- Il percorso si costruisce solo da linguaggio e id già validati; in più `ContenutiUtenteService`
  controlla che il percorso finale stia dentro la sua cartella.
- Caricamento: un file proprio rotto viene **saltato** con un messaggio su `Console.Error`, come fanno
  già `CaricaSchede` e `CaricaDomandeUtente`, senza bloccare l'avvio.
- Unione incluse + proprie (in `LaboratorioService` o vicino): deduplica per `(linguaggio, id)` con
  **precedenza alle incluse** (caso: un aggiornamento dell'app aggiunge una scheda inclusa con lo stesso
  id di una propria). La scheda sa se è propria (proprietà non serializzata, es. `Propria`) per
  l'elenco in Gestione.
- Niente sovrapposizione di traduzioni sulle proprie.
- Dopo import/eliminazione la lista schede del Laboratorio (Home) si aggiorna senza riavvio, come
  oggi succede per le materie importate.

### 5.4 Gestione contenuti
Segue l'interruttore globale Quiz | Laboratorio (stesso controllo e stessa propagazione delle altre
viste). In modalità Quiz la vista resta com'è oggi. In modalità Laboratorio:

```
┌─ Gestione ── [Quiz|Laboratorio] ┐
│ ▌Le tue schede                  │
│  C#      9 incluse · 2 tue      │
│   ‣ coda-ordini      [Elimina]  │
│  Python  9 incluse · 0 tue      │
│ ▌Importa schede   [Scegli JSON] │
│ ▌Genera con l'IA                │
│  [Scarica guida][Scarica motore]│
└─────────────────────────────────┘
```

- **Le tue schede**: per ogni linguaggio il conteggio incluse/proprie e l'elenco delle proprie
  (titolo, livello) con Elimina e conferma in linea ("Sicuro? Sì, elimina / Annulla") come le materie.
  `GestioneContenutiView` oggi eredita `TabellaViewBase<MateriaListItem>`: le schede hanno collezione,
  conteggi e conferma propri, non riusano quelli delle materie.
- **Importa schede**: file picker con **selezione multipla**; ogni file = una scheda. Filtro JSON con
  `Patterns`, `MimeTypes` e `AppleUniformTypeIdentifiers` (solo `Patterns` filtra male su Android/iOS).
  Anteprima come per le domande (pannello `PannelloAnteprima`): per ogni file titolo/livello/linguaggio
  se valido, oppure i suoi errori; Conferma importa solo i validi, Annulla non importa nulla.
- **Esito visibile dopo l'import**: oggi `ContenutiCambiati` fa ricreare l'intera `GestioneContenutiView`
  (`MainView.axaml.cs:711`), e un testo d'esito scritto prima sparisce. L'esito ("importate 3 schede, 1
  scartata") deve restare visibile: o si aggiornano schede/Home senza ricreare la vista, o l'esito
  viene passato alla vista nuova. Vale anche per l'eliminazione.
- Cambiando l'interruttore con un'anteprima aperta, l'anteprima e l'import in sospeso si annullano.
- **Genera con l'IA**: testo breve + Scarica guida (`GUIDA_GENERAZIONE_SCHEDE.md`) e Scarica motore
  (`motore-laboratorio.cs`), incorporati come `AvaloniaResource` come per le domande. Gli errori di
  download vanno nel testo d'esito della modalità visibile (oggi `ScaricaFileSicuro` scrive sempre in
  `EsitoNuovaMateria`, che in modalità Laboratorio è nascosto).
- Tutti gli handler di picker e download restano `async void` con `try/catch` (trappola 27: nel
  browser un'eccezione non gestita chiude il runtime).

### 5.5 Eliminare una scheda propria
- Cronologia: i risultati restano (come per una materia eliminata).
- Statistiche / Ripassa: le coppie di una scheda che non esiste più vengono saltate senza errori.
- **Pause del Laboratorio**: oggi `SessioneLaboratorio.RiprendiDa` dichiara la pausa orfana appena
  manca **una** coppia, e `PausaLaboratorio` salva **tutte** le coppie della sessione (anche quelle già
  svolte) più `IndiceScheda`. Regola nuova: alla ripresa si saltano le coppie mancanti; per ogni
  coppia saltata con indice `< IndiceScheda` l'indice scala di uno; se dopo il ricalcolo non resta
  nessuna coppia **da svolgere** (indice `>=` numero di coppie rimaste), la pausa è orfana
  (`Lab_PausaOrfana`) e viene rimossa come oggi.
- Il builder verifica Cronologia e Ripassa sul codice attuale e corregge solo dove serve.

### 5.6 Guida e documentazione
`GUIDA_GENERAZIONE_SCHEDE.md` aggiornata per due pubblici: dentro il repo (come oggi, con
`dotnet test`) e **fuori dal repo** (requisiti: SDK .NET 10, Python 3 per le schede Python; comando
del motore; risultato da importare in Gestione contenuti → Laboratorio; niente traduzione). Il comando
`dotnet run --project generazione-laboratorio/motore` sparisce ovunque (guida, README, docs/claude).
La checklist "Aggiungere un linguaggio" (guida §6.3 e `docs/claude/contenuti-e-dati.md`) aggiunge il
passo nuovo: l'elenco dei linguaggi e l'esecutore vanno aggiornati anche in `motore-laboratorio.cs`.

## 6. Verifiche
- Unit test: validatore (scheda valida, ogni errore principale, id non kebab-case, id di una
  inclusa, duplicato nello stesso import, linguaggio mancante/sconosciuto);
  salvataggio/caricamento/eliminazione schede proprie (file rotto saltato, dedup con le incluse);
  ripresa di una pausa con scheda mancante prima, dopo e al posto dell'indice corrente;
  `motore --verifica` su tutte le incluse; schede rotte di prova rifiutate da validatore e motore.
- Test esistenti verdi (oggi 155).
- Prova a mano (Luca): genera una scheda fuori dal repo col motore scaricato, importala, giocala,
  eliminala; desktop e telefono.

## 7. Lasciato al builder
- Nomi di classi, metodi, chiavi di stringa; layout preciso dei riquadri nel rispetto degli stili
  esistenti (`Border.trattino`, `SfondoRialzato`, ecc.).
- Come tenere visibile l'esito dopo import/eliminazione (§5.4), purché resti visibile.

## 8. Revisione
Rivista il 2026-11-30 da agy (Gemini 4 Neon medium): 10 punti, tutti verificati sul codice e
integrati sopra (linguaggio `[JsonIgnore]`, id kebab-case e duplicati nell'import, ripresa delle
pause, condivisione dell'esecutore via `--verifica`, esito dopo il ricaricamento della vista,
controlli strutturali nel motore, persistenza nel browser e filtro del picker, file rotti e dedup,
ricalcolo in posto, checklist dei linguaggi).
