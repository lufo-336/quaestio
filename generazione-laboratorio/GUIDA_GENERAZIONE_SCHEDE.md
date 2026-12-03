# Guida alla generazione delle schede del Laboratorio

> **A cosa serve.** È un **prompt riutilizzabile**: dallo a un'IA (o seguilo tu) per scrivere
> nuove schede del Laboratorio di codice. Insieme c'è il **motore** (`motore-laboratorio.cs`), un
> singolo file C# che **esegue davvero il codice**, calcola `output`, `atteso` ed `effettivo`,
> controlla i vincoli strutturali e di esecuzione e produce il JSON finale pronto da importare
> nell'app (o da salvare in `laboratorio/<linguaggio>/` dentro il repo). Tu (o l'IA) scrivi codice,
> difetti e testi; i valori stampati non si calcolano mai a mente.
>
> **Requisiti:** SDK **.NET 10** (per eseguire `motore-laboratorio.cs` e le schede C# con Roslyn);
> **Python 3** nel `PATH` (`py -3` su Windows, `python3` su macOS/Linux) se generi schede Python (`py`);
> **`g++`** con supporto C++17 nel `PATH` se generi schede C/C++ (`cpp`): su Fedora `sudo dnf install gcc-c++`,
> su macOS gli strumenti da riga di comando di Xcode (`xcode-select --install`), su Windows MinGW-w64
> (per esempio da MSYS2) con la cartella `bin` nel `PATH`.
>
> Riferimento completo del formato (dentro il repo): `docs/claude/contenuti-e-dati.md`, sezione "Schede del Laboratorio".

---

## 1. Come usarlo (istruzioni per l'IA)

Puoi usare questa guida **fuori dal repo** (scaricando guida e `motore-laboratorio.cs` dall'app, in
*Gestione contenuti → Laboratorio*) oppure **dentro il repo** di Quaestio.

1. **Leggi i parametri** della sezione 2. Se manca qualcosa di essenziale (linguaggio, livello,
   quante schede), chiedi.
2. **Se lavori dentro il repo**, guarda le schede esistenti dello stesso linguaggio e livello in
   `laboratorio/<ling>/`, come modello di formato e difficoltà, e per **non ripetere i temi**.
3. **Scrivi una bozza per scheda**:
   - **Fuori dal repo**: in una cartella di lavoro (es. `bozza-<id>.json`). Non chiamare la bozza
     esattamente `<id>.json`, perché con `--write` il motore scrive `<id>.json` accanto alla bozza e
     rifiuta di sovrascriverla.
   - **Dentro il repo**: in `generazione-laboratorio/bozze/<ling>/<id>.json` (cartella ignorata da
     git). **Mai** dentro `laboratorio/`: ogni `.json` lì viene caricato dall'app.
   Puoi omettere `linguaggio`, `output`, `atteso` ed `effettivo`: li calcola e inserisce il motore.
4. **Lancia il motore in dry run**:
   - **Fuori dal repo** (dalla cartella dove hai `motore-laboratorio.cs`):
     ```powershell
     dotnet run motore-laboratorio.cs -- bozza-<id>.json py
     ```
   - **Dentro il repo** (dalla radice del repo):
     ```powershell
     dotnet run generazione-laboratorio/motore-laboratorio.cs -- generazione-laboratorio/bozze/py/<id>.json py
     ```
   Stampa per ogni variante l'output reale e, per ogni input, `atteso`/`effettivo` e se **ESPONE** il
   difetto. Se trova `ERRORE` (strutturale o di esecuzione) esce con codice 1 e non scrive niente.
5. **Leggi il risultato come un revisore**: l'output è quello che volevi? Gli input che espongono il
   difetto sono quelli giusti? Le esche sono ancora credibili ora che conosci l'output vero?
   Correggi la bozza e rilancia finché non ci sono errori e gli `AVVISO` sono spiegati.
6. **Scrivi la scheda** aggiungendo `--write`:
   - **Fuori dal repo**: crea `<id>.json` accanto alla bozza (con il campo `"linguaggio"` già
     compilato). Puoi anche verificare una o più schede già scritte senza riscriverle con:
     ```powershell
     dotnet run motore-laboratorio.cs -- --verifica <id>.json
     ```
     Poi importa i file `<id>.json` nell'app da **Gestione contenuti → Laboratorio → Importa schede**.
     Per le schede proprie importate dall'utente **non serve traduzione**.
   - **Dentro il repo**: crea `laboratorio/<ling>/<id>.json` (lo stesso comando su un file già in
     `laboratorio/` lo ricalcola in posto, utile dopo una modifica al codice).
7. **Solo dentro il repo — scrivi la traduzione** `traduzioni/en/laboratorio/<ling>/<id>.json` (sezione 8)
   e **valida tutto**:
   ```powershell
   dotnet test wsa.quiz.core.tests --filter "Laboratorio|Motore|ValidatoreImportSchede"
   ```
   I test controllano tutta la struttura (id, conteggi, righe dei difetti, traduzioni) e lanciano
   `motore-laboratorio.cs -- --verifica` su tutte le schede incluse.

Il motore esegue il codice con l'esecutore integrato in `motore-laboratorio.cs`: oggi C# con Roslyn
(pacchetto scaricato automaticamente da `dotnet run`) e Python con l'interprete di sistema (`py -3` su
Windows, `python3` altrove) e C/C++ compilato con `g++ -std=c++17` (da installare a parte). Per un linguaggio che non ha ancora un esecutore vedi la sezione 6.3.

---

## 2. Parametri (da compilare prima di iniziare)

| Parametro | Valore | Note |
|---|---|---|
| **Linguaggio** | id del linguaggio (oggi `cs`, `py` o `cpp`) | un linguaggio nuovo va prima aggiunto all'app e al motore: sezione 6.3 |
| **Livello** | `base`, `media` o `alta` | sezione 4 |
| **Numero di schede** | _(es. 3)_ | ogni scheda ha 2 varianti (fino a 4) |
| **Temi** | _(facoltativo)_ | credibili per il lavoro, diversi da quelli già presenti |

---

## 3. Che cos'è una scheda

Una scheda è una funzione con un **requisito** e 2–4 **varianti**: lo stesso codice con un difetto
diverso. A ogni sessione esce una variante a caso e l'utente fa tre passi sulla stessa funzione:

1. **Prevedi l'output**: legge `righe` + `chiamata` e sceglie cosa stampa fra `output` e le `esche`.
2. **Trova il bug**: indica la riga difettosa e il tipo di difetto (al livello `media` anche la
   correzione fra `correzione` e 2 `trappole`; al livello `alta` segna tutti i difetti, punteggio parziale).
3. **Rompi la funzione**: fra gli `input` sceglie quello che fa sbagliare il codice
   (`atteso` ≠ `effettivo`).

---

## 4. Livelli

| Livello | Righe | Difetti per variante | In più |
|---|---|---|---|
| `base` | 8–12 | esattamente 1 | – |
| `media` | 15–25 | esattamente 1 | `correzione` + esattamente 2 `trappole` |
| `alta` | 30+ | 2–3, **dal più grave al meno grave**, tipi diversi | almeno un input che espone il più grave |

Le 2 varianti di una scheda devono avere difetti di **tipo diverso**.

---

## 5. Formato della bozza

È il formato della scheda finale (`SchedaLab`), con i campi calcolati facoltativi:

```json
{
  "id": "filtra-finestra",
  "titolo": "Filtro finestra temporale",
  "livello": "base",
  "requisito": "Data una lista di minuti e un limite, restituisce i soli valori da 0 al limite incluso.",
  "chiamata": "print(filtra_finestra([10, 30, 45, 50], 30))",
  "codiceSano": [ "def filtra_finestra(minuti, limite):", "    ..." ],
  "varianti": [
    {
      "id": "v1",
      "righe": [ "def filtra_finestra(minuti, limite):", "    ..." ],
      "esche": [ "[10, 30]", "[10, 30, 45]" ],
      "difetti": [
        {
          "riga": 5,
          "tipo": "MutazioneIterazione",
          "indizio": "Guarda su quale sequenza itera il ciclo for.",
          "spiegazione": "Il ciclo rimuove elementi dalla lista che sta scorrendo, quindi salta quello successivo."
        }
      ],
      "input": [
        { "chiamata": "print(filtra_finestra([5, 40, 15], 30))" },
        { "chiamata": "print(filtra_finestra([40, 50], 30))" },
        { "chiamata": "print(filtra_finestra([], 30))" }
      ]
    }
  ]
}
```

- `id`: kebab-case ASCII (`^[a-z0-9]+(-[a-z0-9]+)*$`), unico nel linguaggio (e diverso dalle schede incluse se importi nell'app); varianti in kebab-case (`v1`, `v2`…).
- `linguaggio`: facoltativo nella bozza (il motore lo riceve da riga di comando e lo scrive nel JSON finale con `--write`, così l'import nell'app sa in quale linguaggio salvarla).
- `codiceSano`: il codice corretto, mai mostrato all'utente: è il riferimento per `atteso`.
- `righe`: il codice mostrato, con il difetto; `riga` dei difetti è 1-based su `righe`.
- `chiamata` (della scheda): l'esempio del passo 1; può avere più istruzioni separate da `\n`,
  ogni riga stampata diventa una riga di `output`.
- `input`: 3–4, con `chiamata` diverse fra loro; **almeno uno espone** il difetto e **almeno uno no**.
- `esche`: almeno 2, diverse fra loro e da ogni riga di `output`.

---

## 6. Regole per linguaggio

### 6.1 Valide per ogni linguaggio

- Il codice è un programma autonomo e deterministico: solo libreria standard, niente file, rete,
  input da tastiera, casualità o orari.
- La funzione sta a livello superiore (niente classi o `main` di contorno, se il linguaggio lo permette;
  al livello `alta` è ammessa una piccola classe di dominio, non una classe contenitore tipo `Program`);
  la `chiamata` la invoca e **stampa** il risultato, una riga di output per ogni riga stampata.
- Eccezione (o errore a runtime) non gestita: righe stampate fino a lì, poi `!NomeEccezione`.
- Un errore di compilazione o di sintassi è ammesso solo nelle trappole.
- Output indipendente dalla macchina: numeri decimali col punto, nessuna dipendenza da lingua o fuso orario.
- Righe ≤ ~60 caratteri (leggibili sul telefono), nomi e commenti in italiano, nessun riferimento a
  corsi, lezioni o docenti.

### 6.2 Come si applicano ai linguaggi di oggi

| | C# (`cs`) | Python (`py`) | C / C++ (`cpp`) |
|---|---|---|---|
| Forma del codice | script top-level, using impliciti `System`, `System.Linq`, `System.Collections.Generic`, `System.Text` | modulo con `def` a livello superiore, indentazione a 4 spazi | funzioni libere a livello superiore, niente `main` (la genera il motore); già inclusi `<iostream> <string> <vector> <map> <unordered_map> <set> <algorithm> <numeric> <sstream> <iomanip> <stdexcept> <optional> <utility> <cstdio> <cstring> <cmath> <cstdint> <climits>` e `using namespace std;`; stile C (`printf`, array, puntatori) e C++ sono entrambi ammessi |
| Stampa | `Console.WriteLine(...)`, cultura invariante | `print(...)`: `True`, `None`, `90.0` (un float intero ha `.0`), `[1, 2]`, stringhe senza virgolette | `cout << … << endl` o `printf`; `bool` stampa `1`/`0` (o `true`/`false` con `boolalpha`); un `double` intero stampa `90` e non `90.0`; per i decimali `fixed << setprecision(n)` |
| Eccezione | `!DivideByZeroException` | `!ZeroDivisionError` | `!out_of_range` (nome del tipo senza `std::`); dereferenza di `nullptr` = `!SIGSEGV`, `abort()` = `!SIGABRT`; un'eccezione che non deriva da `std::exception` = `!eccezione` |
| "Non compila" | errore di compilazione Roslyn | `SyntaxError` / `IndentationError` | errore di `g++` |

**C++: niente comportamento indefinito** (indice fuori dai limiti con `[]`, variabile non inizializzata, overflow di `int` con segno, divisione intera per zero, che su ARM non genera nemmeno un errore): l'output cambierebbe fra macchine e compilatori. Per un indice fuori range usa `.at()` (lancia `out_of_range`); per l'overflow usa tipi senza segno (`unsigned`, che fanno il giro in modo definito). Un `!SIGSEGV` è ammesso solo per una dereferenza di `nullptr`.

### 6.3 Aggiungere un linguaggio

Prima di scrivere schede in un linguaggio nuovo (es. JavaScript, C++, SQL…) servono, una volta sola,
nel repo dell'app:
1. la coppia `(id, nome)` in `LaboratorioService.Linguaggi` (`wsa.quiz.core/Services/LaboratorioService.cs`):
   da lì l'app lo mostra in Home e il validatore d'import lo accetta;
2. lo stesso `id` nell'elenco dei linguaggi supportati (`MotoreConfig.Linguaggi`) e il relativo esecutore in
   `generazione-laboratorio/motore-laboratorio.cs` (un caso nuovo in `EsecutoreLab.Esegui`) che rispetti
   le convenzioni della 6.1: stdout riga per riga, `!NomeEccezione`, `Compilato = false` per un errore di sintassi.
   Lo usano sia il motore sia i test (`--verifica`);
3. una colonna nella tabella 6.2 con le regole del linguaggio (forma del codice, stampa, eccezioni);
4. i tipi di difetto che hanno senso in quel linguaggio (sezione 7): il vocabolario dei 10 tipi è unico per tutti.

Per un linguaggio senza un modo semplice di eseguire codice (es. un dialetto SQL) l'esecutore può lanciare
uno strumento esterno, come fa Python: va solo documentato qui cosa installare.

---

## 7. Come scrivere una buona scheda

**Il difetto**
- Usa uno dei 10 tipi di `TipiDifetto`: `Confine`, `DivisioneIntera`, `NullVuoto`,
  `CondizioneInvertita`, `Overflow`, `OperandoSbagliato`, `ConfrontoStringhe`,
  `MutazioneIterazione`, `EccezioneInghiottita`, `FlussoControllo`.
- `MutazioneIterazione` è SOLO "modificare una collezione mentre la si scorre". `FlussoControllo` è sbagliata
  l'istruzione eseguita, non la condizione: un'istruzione manca, è di troppo o sta nel posto sbagliato, oppure
  un'inizializzazione avviene una volta sola invece che a ogni chiamata o giro. Esempi: C# `return` dentro il
  ciclo invece che dopo, accumulatore non azzerato a ogni giro; Python argomento di default mutabile
  (`def f(x, acc=[])`); C/C++ `break` mancante in uno `switch`, variabile `static` che conserva il valore.
  Se il bug è la condizione di un `if` o di un ciclo, il tipo è `CondizioneInvertita` o `Confine`.
- Sfrutta gli errori tipici del linguaggio, non tradurre una scheda da un altro. Esempi:
  - C#: divisione fra `int`, `==` su stringhe con maiuscole diverse, overflow di `int`, `catch` vuoto;
  - Python: rimuovere da una lista mentre la si scorre, argomento di default mutabile, `is` al
    posto di `==`, `//` al posto di `/`, `except` che inghiotte l'errore.
- Non tutti i tipi valgono ovunque: `Overflow` non esiste in Python (gli int sono illimitati);
  `FlussoControllo` deve comunque cambiare l'output su almeno un input.
- La riga del difetto non può essere vuota, una sola parentesi `{`/`}`, né identica (dopo trim) a
  una riga di `codiceSano`.
- **Ogni riga che cambia rispetto a `codiceSano` deve far parte di un difetto dichiarato.** Al
  livello `alta` segnare una riga sana costa un punto: una differenza non dichiarata è un bug nascosto
  che punisce l'utente. Il motore lo segnala con un `AVVISO` (se il numero di righe cambia, controlla a mano).

**I testi**
- `indizio`: dice **dove** guardare, non **cosa** c'è ("Guarda il confronto nell'elif", non "il `>=` dovrebbe essere `>`").
- `spiegazione`: perché è sbagliato e quale effetto ha, con un caso concreto.

**Le esche** (passo 1): sbagli plausibili di chi legge in fretta: l'output del codice sano, quello
con un elemento in meno, il valore senza arrotondamento. Scrivile **dopo** aver visto l'output vero
dal motore.

**Gli input** (passo 3): uno o due che espongono il difetto in modo diverso, e almeno uno innocuo che
sembri pericoloso (lista vuota, valore al limite gestito bene).

**Livello `media`, correzione e trappole**: la `correzione` sostituisce la riga del difetto e deve
dare `atteso` su tutti gli input; ogni `trappola` deve sembrare una correzione ma sbagliare (o non
compilare) su almeno un input. Il motore verifica entrambe le cose.

**Livello `alta`**: le righe sane devono sembrare sospette quanto basta da non rendere ovvi i difetti,
ma essere davvero corrette. Difetti di gravità diversa (uno che rompe il risultato, uno di confine,
uno più sottile), elencati dal più grave.

**Valori**: preferisci numeri esatti (interi, .5, .25) a calcoli con arrotondamenti incerti.

---

## 8. Traduzione inglese

> **Solo per le schede incluse nel repo.** Le schede proprie importate dall'app non usano file di
> traduzione: vengono mostrate così come sono scritte, in qualunque lingua dell'interfaccia.

Ogni scheda inclusa nel repo ha `traduzioni/en/laboratorio/<ling>/<id>.json` con **solo** i testi didattici:

```json
{
  "titolo": "Time window filter",
  "requisito": "Given a list of minutes and a limit, returns only the values from 0 up to the limit included.",
  "varianti": {
    "v1": { "difetti": [ { "indizio": "Look at which sequence the for loop iterates over.", "spiegazione": "..." } ] },
    "v2": { "difetti": [ { "indizio": "...", "spiegazione": "..." } ] }
  }
}
```

Stesse varianti e stesso numero e ordine di difetti della scheda. Il codice non si traduce.

---

## 9. Checklist finale

- [ ] Il motore dà 0 errori e ogni `AVVISO` è spiegato (`--verifica` stampa `OK`).
- [ ] `output`, `atteso`, `effettivo` (e `linguaggio`) vengono dal motore (`--write`), non da calcoli a mano.
- [ ] Le 2 varianti hanno difetti di tipo diverso; ad `alta` sono in ordine di gravità.
- [ ] Gli indizi non svelano il difetto.
- [ ] **Fuori dal repo**: il file `<id>.json` si importa senza errori in *Gestione contenuti → Laboratorio*.
- [ ] **Dentro il repo**: la traduzione inglese c'è ed è allineata, `dotnet test wsa.quiz.core.tests` è verde e non restano file temporanei in `laboratorio/` o in `traduzioni/`.
