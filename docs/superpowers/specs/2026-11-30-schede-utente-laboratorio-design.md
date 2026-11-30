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
  repo. Contiene le classi del formato scheda che gli servono, l'esecutore (oggi `EsecutoreLab.cs`) e
  i controlli di oggi (`Program.cs`), con lo stesso output a console (righe `ERRORE`/`AVVISO`, exit 1
  su errore, dry run senza `--write`).
- Uso: `dotnet run motore-laboratorio.cs -- <bozza.json> <cs|py> [--write]`.
- Destinazione con `--write`: se lanciato **dentro il repo** (trova `Wsa.Quiz.sln` risalendo) scrive
  in `laboratorio/<ling>/<id>.json` come oggi; **fuori dal repo** scrive `<id>.json` accanto alla bozza
  (mai sovrascrivere la bozza stessa: se coincidono, errore).
- Il JSON scritto contiene anche il campo **`linguaggio`** (`cs`/`py`), così l'import sa dove va.
  Le schede incluse possono averlo o no: per quelle conta la cartella.
- Il progetto `generazione-laboratorio/motore/` viene **eliminato**. Il test di esecuzione
  (`LaboratorioEsecuzioneTests`) oggi linka `motore/EsecutoreLab.cs`: va riorganizzato in modo che
  test e motore continuino a usare **lo stesso** esecutore (vedi §7, scelta lasciata al builder).
- Un test lancia il motore in dry run su una scheda inclusa C# e una Python e si aspetta exit 0 e
  nessuna riga `ERRORE`: garantisce che il file singolo legga ancora il formato.

### 5.2 Validatore delle schede (Core)
- Nuovo `ValidatoreImportSchede` in `wsa.quiz.core/Services`, sul modello di
  `ValidatoreImportDomande`: `(SchedaLab? scheda, List<string> errori) Valida(string json, IEnumerable<string> idEsistenti)`.
  Un errore rifiuta la scheda.
- Controlli: i controlli **strutturali** oggi in `LaboratorioCoerenzaTests` (righe dei difetti
  esistenti, tipi di difetto nel vocabolario, una correzione per i difetti del livello media, esche
  diverse dall'output e fra loro, almeno un input che espone e uno no, conteggi varianti, livello
  valido…) più: `linguaggio` presente e fra quelli supportati, `id` non uguale a una scheda
  **inclusa** dello stesso linguaggio (rifiutata).
- `id` uguale a una scheda **propria** già importata: non è un errore, è un **aggiornamento**
  (chi rigenera una scheda col motore deve poterla reimportare). L'anteprima lo dice ("sostituisce
  la scheda esistente") e Conferma la sovrascrive. Scelta di Claude.
- `LaboratorioCoerenzaTests` passa a usare il validatore sulle schede incluse: una sola fonte dei
  controlli. I controlli che hanno senso solo per le incluse (es. traduzioni presenti) restano nei test.
- Messaggi in it/en, numerati per variante come quelli delle domande.

### 5.3 Schede proprie: salvataggio e caricamento
- `ContenutiUtenteService`: cartella `ContenutiUtente/laboratorio/<ling>/<id>.json`; metodi per
  elencare, aggiungere (scrive il file così com'è stato validato) ed eliminare.
- `LaboratorioService.CaricaSchede` (o un punto vicino) unisce incluse + proprie. La scheda sa se è
  propria (proprietà non serializzata, es. `Propria`) per l'elenco in Gestione.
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
- **Importa schede**: file picker con **selezione multipla**; ogni file = una scheda. Anteprima come
  per le domande (pannello `PannelloAnteprima`): per ogni file titolo/livello/linguaggio se valido,
  oppure i suoi errori; Conferma importa solo i validi (e lo dice), Annulla non importa nulla.
- **Genera con l'IA**: testo breve + Scarica guida (`GUIDA_GENERAZIONE_SCHEDE.md`) e Scarica motore
  (`motore-laboratorio.cs`), incorporati come `AvaloniaResource` come per le domande.

### 5.5 Eliminare una scheda propria
- Cronologia: i risultati restano (come per una materia eliminata).
- Statistiche / Ripassa: le coppie di una scheda che non esiste più vengono saltate senza errori.
- Pause del Laboratorio che la usano: alla ripresa si saltano le schede mancanti; se non resta
  nulla la pausa è "orfana" e si comporta come le pause quiz orfane.
- Il builder verifica questi tre comportamenti sul codice attuale e corregge solo dove serve.

### 5.6 Guida
`GUIDA_GENERAZIONE_SCHEDE.md` aggiornata per due pubblici: dentro il repo (come oggi, con
`dotnet test`) e **fuori dal repo** (requisiti: SDK .NET 10, Python 3 per le schede Python; comando
del motore; risultato da importare in Gestione contenuti → Laboratorio; niente traduzione). Il comando
`dotnet run --project generazione-laboratorio/motore` sparisce ovunque (guida, README, docs/claude).

## 6. Verifiche
- Unit test: validatore (scheda valida, ogni errore principale, id duplicato, linguaggio sconosciuto);
  salvataggio/caricamento/eliminazione schede proprie; motore in dry run su una scheda C# e una Python.
- Test esistenti verdi (oggi 155).
- Prova a mano (Luca): genera una scheda fuori dal repo col motore scaricato, importala, giocala,
  eliminala; desktop e telefono.

## 7. Lasciato al builder
- Come condividere l'esecutore fra motore file-based e test (es. il test compila/lancia il file, o
  un file `.cs` separato incluso sia dal test sia dal motore tramite una direttiva, se .NET 10 lo
  consente per i file scaricati da soli — il file scaricato deve restare **uno**).
- Nomi di classi, metodi, chiavi di stringa; layout preciso dei riquadri nel rispetto degli stili
  esistenti (`Border.trattino`, `SfondoRialzato`, ecc.).
- Come il browser salva le schede proprie, purché funzioni dove funziona l'import domande.
