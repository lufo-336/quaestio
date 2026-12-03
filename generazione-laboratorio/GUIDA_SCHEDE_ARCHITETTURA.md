# Guida alla generazione delle schede di Architettura

> **A cosa serve.** È un **prompt riutilizzabile** per scrivere nuove schede del **Laboratorio di
> architettura** in `laboratorio/arch/<id>.json`. A differenza del Laboratorio di codice, qui **non
> esiste un motore che esegue** le schede: la qualità si garantisce con tre livelli di verifica
> (struttura, regole di plausibilità automatiche e review di un secondo modello).
>
> Riferimenti nel repo:
> - Modelli JSON: `wsa.quiz.core/Models/Laboratorio/Architettura/SchedaArch.cs`, `VocabolariArch.cs`, `TraduzioneSchedaArch.cs`
> - Validatore: `wsa.quiz.core/Services/ValidatoreSchedeArch.cs`
> - Logica di correzione: `wsa.quiz.core/Services/ArchitetturaService.cs`
> - Specifica di design: `docs/superpowers/specs/2026-12-03-laboratorio-architettura-design.md`

---

## 1. Come usarlo (istruzioni per l'IA)

1. **Leggi i parametri** della sezione 2 e controlla le schede già presenti in `laboratorio/arch/`
   per **non ripetere domini né tipi di difetto** nello stesso lotto.
2. **Progetta lo schema prima del JSON**: definisci i numeri dello scenario, disegna i componenti
   sulla griglia a 3 colonne senza caselle sovrapposte e verifica che ogni componente estraneo ai
   difetti dichiarati sia sano (istanze, esposizione, stato, cache, rate limit).
3. **Scrivi il file** `laboratorio/arch/<id>.json` (il nome del file deve coincidere con `"id"`).
   Ogni scheda ha 2–4 varianti (`"v1"`, `"v2"`, …) sullo stesso scenario e sulla stessa operazione.
4. **Verifica automatica** (dalla radice del repo):
   ```powershell
   dotnet test wsa.quiz.core.tests --filter Architettura
   ```
   Controlla coerenza strutturale, unicità degli id, regole di plausibilità e (quando presenti)
   allineamento delle traduzioni inglesi. Correggi fino a ottenere 0 errori.
5. **Review di un secondo modello** (obbligatoria prima di chiudere un lotto): sottoponi ogni
   variante chiedendo esplicitamente:
   > *"Un architetto esperto contesterebbe questo difetto, questa correzione o questo esito?"*
   Se un difetto è opinabile ("dipende"), classificabile con un altro tipo del vocabolario o
   affiancato da un difetto non dichiarato nello schema, **riscrivi la variante** (non difenderla).
6. **Traduzione inglese** (solo quando richiesta per il lotto): crea
   `traduzioni/en/laboratorio/arch/<id>.json` (sezione 9) e rilancia i test `Architettura`.

---

## 2. Parametri (da compilare prima di iniziare)

| Parametro | Valore | Note |
|---|---|---|
| **Livello** | `base`, `media` o `alta` | sezione 4 |
| **Numero di schede** | _(es. 3)_ | ogni scheda ha 2 varianti (fino a 4) |
| **Domini** | _(vari, realistici)_ | evita duplicati con le schede già in `laboratorio/arch/` |
| **Copertura tipi** | _(tutti i 10 possibili)_ | non ripetere lo stesso tipo fra varianti né nel lotto |

---

## 3. Che cos'è una scheda e i tre passaggi

Una scheda rappresenta uno **scenario reale** con numeri e vincoli precisi (traffico, picchi,
requisiti di continuità, coerenza o sicurezza) e una **variante** architetturale con uno o più
difetti. Tutti e tre i passaggi lavorano sulla stessa variante:

1. **Prevedi** (su un'operazione normale dello scenario, nessun guasto):
   - **`base`**: l'utente tocca **un solo componente**. `ArchitetturaService` considera corretto
     **l'ultimo componente di `percorso` che ha un collegamento in ingresso con `operazione: "scrittura"`**
     (oppure l'ultimo componente di `percorso` se nessun collegamento ha `"scrittura"`).
     Di conseguenza, nelle schede `base`, il punto di salvataggio deve essere unico e netto.
   - **`media`**: l'utente tocca **tutti** i componenti in `percorso` (insieme esatto, ordine libero).
   - **`alta`**: l'utente tocca i componenti di `percorso` **nell'ordine esatto**.
2. **Trova il difetto**:
   - **`base`**: tocca elemento (riquadro o pillola della freccia) + scegli uno dei 10 tipi; seconda
     possibilità con `indizio`.
   - **`media`**: tocca elemento + scegli fra 3 `correzioni` concrete sullo schema; seconda possibilità
     con `indizio`.
   - **`alta`**: review completa (2–3 difetti); l'utente segna più elementi assegnando il tipo a
     ciascuno. Gli insiemi `elementi` di difetti diversi devono essere **disgiunti**.
3. **Rompilo**: scelta singola fra 3–4 `eventi` concreti legati allo scenario. Almeno uno deve avere
   `espone: true` e almeno uno `espone: false` (al livello `alta`, almeno uno sano su un ramo
   chiaramente sano).

### Regola "percorso disegnato senza ambiguità"

- Ogni coppia consecutiva `(percorso[i], percorso[i+1])` deve avere un collegamento diretto `da -> a`
  in `collegamenti`.
- L'`operazione` nominata nella scheda deve seguire un **unico cammino chiaro** sulle frecce:
  - evita bivi opzionali lungo il cammino principale (es. una freccia di lettura verso una cache o
    una freccia asincrona di notifica che parte a metà percorso e farebbe dubitare a livello
    `media`/`alta` se vada inclusa in `percorso`);
  - se lo schema mostra altri flussi (es. dashboard di lettura, report mensili, fatturazione),
    falli partire da un punto separato (es. un secondo client o un ramo parallelo dall'ingresso)
    con nomi ed etichette che li distinguano nettamente dall'operazione tracciata.

---

## 4. Dimensioni, griglia e lunghezza testi

| Livello | Componenti | Difetti per variante | In più |
|---|---|---|---|
| `base` | 4–6 | esattamente 1 (netto) | `correzioni` assenti; passo 1 su punto singolo (`scrittura`) |
| `media` | 6–8 | esattamente 1 (meno evidente) | `correzioni`: esattamente 3 azioni sullo schema (1 `giusta: true`) |
| `alta` | 8–10 | 2–3, **dal più grave al meno grave** | `correzioni` assenti; insiemi `elementi` disgiunti; ≥ 1 evento su ramo sano |

**Vincoli di layout (telefono 320 dp, zero scroll orizzontale):**
- Griglia a **3 colonne**: `colonna` in `0..2`, `riga >= 0`, **nessuna casella `(riga, colonna)` occupata da due componenti**.
- **Limiti di lunghezza dei testi sullo schema:**
  - `componenti[].nome` ≤ **18 caratteri**
  - `componenti[].dettaglio` ≤ **22 caratteri**
  - `collegamenti[].etichetta` ≤ **12 caratteri**

---

## 5. Formato JSON completo (`SchedaArch`)

> **Nota sui nomi dei campi:** usare esattamente i nomi di `SchedaArch.cs` (in particolare
> `spiegazionePercorso` sulla variante e `correzioni` come oggetti `{ "testo", "giusta" }`).

```json
{
  "id": "portale-referti",
  "titolo": "Consultazione referti clinici",
  "livello": "media",
  "scenario": "Un portale sanitario serve 600 accessi al minuto e richiede continuità di servizio anche durante il riavvio di un nodo; la generazione del riepilogo PDF può richiedere fino a 2 minuti, ma la conferma della richiesta deve rispondere entro 300 ms.",
  "operazione": "Un paziente richiede l'invio del proprio referto",
  "varianti": [
    {
      "id": "v1",
      "componenti": [
        {
          "id": "client",
          "nome": "Browser paziente",
          "dettaglio": "Web app",
          "ruolo": "client",
          "riga": 0,
          "colonna": 0,
          "istanze": 1,
          "conStato": false,
          "esposto": false
        },
        {
          "id": "gw",
          "nome": "API Gateway",
          "dettaglio": "rate limit 2k/min",
          "ruolo": "ingresso",
          "riga": 0,
          "colonna": 1,
          "istanze": 2,
          "conStato": false,
          "esposto": true
        },
        {
          "id": "api",
          "nome": "API Referti",
          "dettaglio": "crea PDF sync 900ms",
          "ruolo": "servizio",
          "riga": 1,
          "colonna": 1,
          "istanze": 2,
          "conStato": false,
          "esposto": false
        },
        {
          "id": "db",
          "nome": "DB Referti",
          "dettaglio": "primario + replica",
          "ruolo": "archivio",
          "riga": 2,
          "colonna": 1,
          "istanze": 2,
          "conStato": true,
          "esposto": false
        },
        {
          "id": "anagr",
          "nome": "API Anagrafica",
          "dettaglio": "aggiorna profili",
          "ruolo": "servizio",
          "riga": 1,
          "colonna": 2,
          "istanze": 2,
          "conStato": false,
          "esposto": false
        },
        {
          "id": "db-anagr",
          "nome": "DB Anagrafica",
          "dettaglio": "primario + replica",
          "ruolo": "archivio",
          "riga": 2,
          "colonna": 2,
          "istanze": 2,
          "conStato": true,
          "esposto": false
        }
      ],
      "collegamenti": [
        {
          "id": "c-gw",
          "da": "client",
          "a": "gw",
          "etichetta": "HTTPS",
          "operazione": "richiesta",
          "sincrono": true
        },
        {
          "id": "gw-api",
          "da": "gw",
          "a": "api",
          "etichetta": "inoltra",
          "operazione": "richiesta",
          "sincrono": true
        },
        {
          "id": "api-db",
          "da": "api",
          "a": "db",
          "etichetta": "registra",
          "operazione": "scrittura",
          "sincrono": true
        },
        {
          "id": "gw-anagr",
          "da": "gw",
          "a": "anagr",
          "etichetta": "profilo",
          "operazione": "richiesta",
          "sincrono": true
        },
        {
          "id": "anagr-db",
          "da": "anagr",
          "a": "db-anagr",
          "etichetta": "salva",
          "operazione": "scrittura",
          "sincrono": true
        }
      ],
      "percorso": ["client", "gw", "api", "db"],
      "spiegazionePercorso": "La richiesta passa dall'API Gateway ad API Referti, che registra l'invio su DB Referti.",
      "difetti": [
        {
          "elementi": ["api"],
          "tipo": "MancaCoda",
          "indizio": "Osserva quanto tempo richiede generare il PDF dentro la richiesta HTTP.",
          "spiegazione": "API Referti genera il PDF in modo sincrono (900 ms) prima di rispondere, superando il limite di 300 ms e bloccando i worker sotto picco.",
          "correzioni": [
            { "testo": "+ coda eventi e worker asincrono per generare il PDF", "giusta": true },
            { "testo": "+ replica in lettura su DB Referti", "giusta": false },
            { "testo": "Riduci a 1 il numero di istanze di API Referti", "giusta": false }
          ]
        }
      ],
      "eventi": [
        {
          "testo": "Alle 9:00 arrivano 600 richieste al minuto mentre la generazione del PDF impiega 900 ms ciascuna.",
          "esito": "I thread di API Referti si saturano in attesa dei PDF e la risposta supera i 300 ms richiesti.",
          "espone": true
        },
        {
          "testo": "Una delle due istanze di API Referti si riavvia.",
          "esito": "L'API Gateway instrada le richieste sull'altra istanza senza interruzioni.",
          "espone": false
        },
        {
          "testo": "Il nodo primario di DB Referti va fuori servizio.",
          "esito": "La replica subentra automaticamente mantenendo il servizio operativo.",
          "espone": false
        }
      ]
    }
  ]
}
```
*(Nell'esempio sopra è mostrata per brevità una sola variante; ogni scheda reale deve averne **da 2 a 4**).*

---

## 6. Vocabolari fissi

### 6.1 Ruoli dei componenti (`RuoliArch`)

| Id | Significato sullo schema | Indicatore istanze in UI |
|---|---|---|
| `client` | Chi origina il traffico dall'esterno (browser, app mobile, sensori IoT). | Nessuno |
| `ingresso` | Punto di accesso controllato su internet (API Gateway, load balancer, broker pubblico). | `1 nodo` oppure `×N` |
| `servizio` | Applicazione o microservizio di business / worker. | `1 nodo` oppure `×N` |
| `archivio` | Database relazionale, time-series, documentale o object store persistente. | `1 nodo` oppure `×N` |
| `coda` | Broker o coda messaggi asincrona (RabbitMQ, Kafka, SQS). | `1 nodo` oppure `×N` |
| `cache` | Cache in memoria condivisa/distribuita (Redis, Memcached). | `1 nodo` oppure `×N` |

### 6.2 Operazioni sui collegamenti (`OperazioniArch`)

| Id | Quando usarla | Effetto su validatore / correzione |
|---|---|---|
| `richiesta` | Chiamata applicativa o inoltro HTTP/RPC/consumo messaggi. | Uso generale fra client, ingresso e servizi. |
| `lettura` | Interrogazione in sola lettura verso `archivio` o `cache`. | Non conta come scrittura in `DoppiaScrittura` né come bersaglio `scrittura` al passo 1 `base`. |
| `scrittura` | Persistenza dati su `archivio`. | Al passo 1 **`base`**, l'ultimo componente di `percorso` con un ingresso `scrittura` è il bersaglio atteso; conta per `DoppiaScrittura`. |
| `pubblicazione` | Invio di un evento/messaggio su `coda`. | Conta per `DoppiaScrittura` insieme a `scrittura`. |

### 6.3 Tipi di difetto (`TipiDifettoArch`)

| Id | Etichetta italiana | Definizione |
|---|---|---|
| `PuntoSingoloGuasto` | Punto singolo di guasto | Componente non `client` con `istanze: 1` da cui dipende un requisito di continuità/disponibilità. |
| `ChiamateSincroneCatena` | Chiamate sincrone a catena fra servizi | Un servizio aspetta in modo sincrono un secondo servizio che a sua volta ne aspetta un terzo (`servizio -> servizio -> servizio`). |
| `DatabaseCondiviso` | Database condiviso fra servizi | Servizi di domini distinti leggono o scrivono sullo stesso `archivio`, accoppiando schemi e prestazioni. |
| `MancaCoda` | Manca una coda (lavoro asincrono) | Lavoro differibile, lento o a picchi eseguito in modo sincrono dentro la richiesta invece di essere accodato. |
| `StatoSulNodo` | Stato sul singolo nodo | Sessioni, bozze, file o stato locale (`conStato: true`) in un `servizio` che deve scalare o bilanciare fra più istanze. |
| `Cache` | Cache assente, mal posizionata o non invalidata | Letture ripetute ad alto volume senza cache, cache che non riduce il carico critico, oppure dati aggiornati senza invalidazione/TTL adeguato. |
| `TimeoutRetryIdempotenza` | Timeout, retry o idempotenza mancanti | Attese infinite senza timeout, oppure retry automatici su operazioni non idempotenti (pagamenti, ordini, addebiti duplicati). |
| `DoppiaScrittura` | Doppia scrittura incoerente | Un `servizio` scrive su due `archivio`/`coda` distinti senza outbox né garanzia atomica: un guasto fra le due lascia stato incoerente. |
| `InternoEsposto` | Componente interno esposto su internet | `archivio`, `coda`, `cache` o `servizio` interno (non raggiunto direttamente da `client`) con `esposto: true`. |
| `NessunLimiteTraffico` | Nessun limite di traffico / contropressione | Assenza di rate limit, throttling o backpressure davanti a traffico incontrollato o burst di produttori/client. |

---

## 7. Confini fra tipi vicini (con esempi)

Una scheda **non** deve mai usare uno scenario o uno schema in cui due tipi del vocabolario siano
entrambi difendibili per lo stesso elemento.

### `ChiamateSincroneCatena` vs `MancaCoda`
- **Confine:** `ChiamateSincroneCatena` è l'attesa sincrona a catena di **almeno 3 servizi** in serie
  (`S1 -> S2 -> S3`), in cui ciascuno resta bloccato finché tutta la catena risponde. `MancaCoda` è
  lavoro **differibile** (es. generazione PDF, email, codifica file) fatto subito dentro la richiesta
  quando lo scenario esplicita che può avvenire dopo.
- **Esempio giusto:**
  - *Catena:* `Ingresso -> Catalogo -> Prezzi -> Promozioni` (3 servizi in serie con `sincrono: true` e requisito di risposta immediata su tutto il flusso).
  - *MancaCoda:* `Ingresso -> Bonifici` dove `Bonifici` genera e invia il PDF della ricevuta (900 ms) dentro la chiamata, e lo scenario dice che la ricevuta può arrivare entro qualche minuto.
- **Esempio contestabile (da evitare):** `Ordini -> Fatture -> InvioEmail` tutto sincrono con un difetto dichiarato `ChiamateSincroneCatena` quando in realtà `Fatture` e `InvioEmail` sono lavoro post-ordine differibile (entrambi i tipi sarebbero difendibili!).

### `PuntoSingoloGuasto` vs `NessunLimiteTraffico`
- **Confine:** `PuntoSingoloGuasto` riguarda la **disponibilità alla caduta o al riavvio** di un
  singolo nodo (`istanze: 1`). `NessunLimiteTraffico` riguarda il **sovraccarico da traffico eccessivo**
  (picchi, loop di client, assenza di rate limit/throttling) anche quando i nodi sono replicati (`istanze >= 2`).
- **Esempio giusto:**
  - *SPOF:* `DB Visite` con `istanze: 1` e requisito *"il servizio non deve mai fermarsi per guasti o manutenzione"*.
  - *NessunLimiteTraffico:* `Ingresso MQTT` con `istanze: 2`, dettaglio `"nessun rate limit"`, e scenario con picchi o dispositivi difettosi in loop.
- **Esempio contestabile (da evitare):** Un gateway con `istanze: 1` e dettaglio `"nessun rate limit"` sotto un picco di traffico: un architetto non saprebbe se il problema sia il singolo nodo (`PuntoSingoloGuasto`) o la mancanza di limiti (`NessunLimiteTraffico`).

### `MancaCoda` vs `NessunLimiteTraffico`
- **Confine:** `MancaCoda` riguarda spostare **lavoro lento/differibile** fuori dal percorso sincrono di risposta; `NessunLimiteTraffico` riguarda **proteggere l'ingresso o i consumatori** rifiutando o rallentando le richieste in eccesso (rate limit, quote, backpressure).
- **Esempio giusto:**
  - *MancaCoda:* Creazione di report/PDF/notifiche dentro la chiamata HTTP da 250 ms.
  - *NessunLimiteTraffico:* `API Gateway` con `coda` già presente a valle, ma privo di rate limit davanti a un burst di 200.000 req/s da client impazziti.
- **Esempio contestabile (da evitare):** Un endpoint di import massivo senza coda né rate limit con scenario vago *"arriva un picco di richieste e il sistema cade"*.

### `Cache` vs `DatabaseCondiviso`
- **Confine:** `Cache` riguarda l'assenza, il cattivo posizionamento o la mancata invalidazione di uno
  strato di caching su **letture ad alto volume**. `DatabaseCondiviso` riguarda **più servizi di domini
  diversi** accoppiati sullo stesso `archivio`.
- **Esempio giusto:**
  - *Cache:* `API Dashboard` (`istanze: 2`, `"nessuna cache"`) legge direttamente `DB Stato` a 8.000 req/s (e nessun altro servizio usa `DB Stato`).
  - *DatabaseCondiviso:* `Worker Telemetria` e `Servizio Fatture` scrivono entrambi su `DB Unico` (`"telemetria + fatture"`).
- **Esempio contestabile (da evitare):** `Servizio A` e `Servizio B` leggono e scrivono entrambi su `DB Unico` senza cache con 10.000 letture/s, e solo uno dei due difetti è dichiarato sullo stesso collegamento/DB.

### Altre coppie da tenere distinte
- **`TimeoutRetryIdempotenza` vs `ChiamateSincroneCatena`**: se ci sono più servizi in catena, non mescolarli con retry/timeout mancanti; isola `TimeoutRetryIdempotenza` su una chiamata singola (es. `Gateway -> Servizio Bonifici` con retry senza chiave di idempotenza, oppure `Servizio -> Partner esterno` senza timeout).
- **`DoppiaScrittura` vs `DatabaseCondiviso`**: in `DoppiaScrittura` **un servizio** scrive su **due** archivi/code diversi; in `DatabaseCondiviso` **due servizi** diversi puntano allo **stesso** archivio.

---

## 8. Regole di validazione (`ValidatoreSchedeArch`)

Il validatore `ValidatoreSchedeArch.Verifica` rifiuta qualsiasi scheda che violi una delle regole seguenti.

### 8.1 Regole strutturali
1. **Scheda**:
   - `id`: kebab-case ASCII (`^[a-z0-9]+(-[a-z0-9]+)*$`), non vuoto, unico in `laboratorio/arch/`.
   - `livello`: uno fra `"base"`, `"media"`, `"alta"`.
   - `titolo`, `scenario`, `operazione`: non vuoti.
   - `varianti`: da **2 a 4** varianti, ciascuna con `id` non vuoto e unico nella scheda.
2. **Componenti**:
   - lista non vuota; `id` non vuoto e unico; `nome` non vuoto;
   - `ruolo` valido in `RuoliArch`; `colonna` in `0..2`; `riga >= 0`; nessuna casella `(riga, colonna)` duplicata; `istanze >= 1`.
3. **Collegamenti**:
   - lista non nulla; `id` non vuoto, unico **e non in collisione con gli `id` dei componenti**;
   - `etichetta` non vuota; `operazione` valida in `OperazioniArch`; `da` e `a` esistenti in `componenti`.
4. **Percorso e spiegazione**:
   - `spiegazionePercorso` non vuota;
   - `percorso`: almeno **2** componenti esistenti; per ogni coppia consecutiva `(percorso[i], percorso[i+1])` deve esistere un collegamento con `da == percorso[i]` e `a == percorso[i+1]`.
5. **Difetti**:
   - esattamente **1** difetto a `base` e `media`; da **2 a 3** difetti ad `alta`;
   - `elementi`: non vuoto, tutti gli id devono esistere in `componenti` o `collegamenti`, niente duplicati nello stesso difetto e **insiemi strettamente disgiunti** fra difetti diversi della stessa variante;
   - `tipo` valido in `TipiDifettoArch`; `indizio` e `spiegazione` non vuoti;
   - `correzioni`: a `media` esattamente **3** elementi con `testo` non vuoto e distinto fra loro, e **esattamente 1** con `giusta: true`; a `base` e `alta` `correzioni` deve essere **assente o vuoto**.
6. **Eventi**:
   - da **3 a 4** eventi; `testo` ed `esito` non vuoti; almeno uno con `espone: true` e almeno uno con `espone: false`.

### 8.2 Regole di plausibilità

| Tipo | Regola esatta controllata da `ValidatoreSchedeArch` |
|---|---|
| `PuntoSingoloGuasto` | Ogni id in `elementi` è un **componente** con `istanze == 1` e `ruolo != "client"`. |
| `ChiamateSincroneCatena` | `elementi` contiene almeno **2 collegamenti** con `sincrono: true` fra componenti `servizio` distinti, consecutivi (`prima.a == seconda.da` e `prima.da != seconda.a`). |
| `DatabaseCondiviso` | Se `elementi` contiene almeno un componente, almeno uno di essi deve avere `ruolo: "archivio"` con collegamenti entranti da **≥ 2 `servizio` distinti** (attenzione: mettere solo un `servizio` in `elementi` fallisce). Se `elementi` contiene solo collegamenti, almeno uno deve avere `a` su un tale `archivio`. |
| `StatoSulNodo` | Ogni id in `elementi` è un **componente** con `ruolo: "servizio"` e `conStato: true`. |
| `InternoEsposto` | Ogni id in `elementi` è un **componente** con `esposto: true` e `ruolo` in `{archivio, coda, cache}` oppure `servizio` **non** raggiunto direttamente da alcun collegamento proveniente da un `client` (servizio non di bordo). `client` e `ingresso` sono rifiutati. |
| `DoppiaScrittura` | Se `elementi` contiene almeno un componente, almeno uno deve essere un `servizio` con **≥ 2 collegamenti** `scrittura`/`pubblicazione` verso `archivio` o `coda` distinti (attenzione: mettere solo un `archivio` in `elementi` fallisce). Se `elementi` contiene solo collegamenti, almeno 2 di questi con `scrittura`/`pubblicazione` devono partire dallo stesso `servizio` verso `archivio`/`coda` distinti. |
| `MancaCoda`, `Cache`, `TimeoutRetryIdempotenza`, `NessunLimiteTraffico` | **Nessuna regola automatica**: la coerenza dipende interamente da numeri dello scenario, schema e review del secondo modello. |

---

## 9. Traduzione inglese (solo schede incluse nel repo)

Quando richiesta, la traduzione sta in `traduzioni/en/laboratorio/arch/<id>.json` (`TraduzioneSchedaArch`) e sostituisce i soli testi naturali mantenendo intatti id, ruoli, numeri, booleani e struttura:

```json
{
  "titolo": "...",
  "scenario": "...",
  "operazione": "...",
  "varianti": {
    "v1": {
      "spiegazionePercorso": "...",
      "componenti": {
        "client": { "nome": "...", "dettaglio": "..." }
      },
      "collegamenti": {
        "c-gw": "..."
      },
      "difetti": [
        {
          "indizio": "...",
          "spiegazione": "...",
          "correzioni": ["...", "...", "..."]
        }
      ],
      "eventi": [
        { "testo": "...", "esito": "..." }
      ]
    }
  }
}
```
*(In `difetti`, `correzioni` va compilato solo per il livello `media`, nello stesso ordine della scheda italiana).*

---

## 10. Errori da evitare (review del primo lotto)

- **Insiemi `elementi` incompleti:** includi tutti i riquadri e le frecce che un architetto esperto toccherebbe per quel difetto (finché restano disgiunti dagli altri difetti), ad esempio su `Cache` inserisci `["query", "qry-stato", "db-stato"]` invece delle sole `["query", "qry-stato"]`.
- **Eventi sani contaminati o con esito falso:** gli eventi con `espone: false` devono stare su rami isolati dai difetti dichiarati e avere un esito tecnicamente vero, ad esempio evita *"DB Movimenti subisce un guasto hardware e i bonifici proseguono senza interruzioni"* su un flusso con `retry 3x` senza idempotenza e usa invece il ramo isolato `Servizio Report -> DB Report`.
- **Componenti sani che sembrano difettosi:** ogni componente estraneo ai difetti non deve mai suggerire un problema non dichiarato, ad esempio non lasciare una `cache` isolata senza collegamento `lettura` al DB sorgente (o usata per dati mutabili senza invalidazione) né un `servizio` con `esposto: true` chiamato direttamente da un `client` senza `ingresso` o rete interna dichiarata.
- **`dettaglio` ridondante sulle istanze:** descrivi la topologia o il ruolo invece di ripetere il numero già mostrato dal badge UI, ad esempio usa `"primario + replica"` o `"PG primario + replica"` al posto di `"PostgreSQL ×2"` o `"TimescaleDB · 2 nodi"`.
- **Falsi "Redis cluster" a 2 nodi:** non chiamare `"Redis cluster"` un componente `cache` con `istanze: 2` (Redis Cluster fa sharding e richiede almeno 3 master / 6 nodi per HA), usa `"Redis replicato"` o `"primario + replica"`.
- **Catene sincrone senza motivo nello scenario:** ogni `ChiamateSincroneCatena` deve avere nello `scenario` la ragione esplicita per cui il chiamante attende risposta sincrona immediata, altrimenti scatta `MancaCoda`, ad esempio motiva un comando operatore con conferma entro 300 ms invece di far passare 15.000 letture IoT/s senza coda.
- **Indizi che svelano la soluzione:** orienta sul requisito violato senza nominare il componente o il tipo di difetto, ad esempio scrivi *"Chiediti quale componente sul percorso di salvataggio fermerebbe il portale durante una manutenzione"* anziché *"Controlla quale componente critico non ha una seconda istanza"*.

---

## 11. Checklist finale

- [ ] `dotnet test wsa.quiz.core.tests --filter Architettura` verde (o `SchedeArch_TutteCoerentiEValide` verde se la traduzione en viene fatta in un passaggio successivo).
- [ ] Ogni difetto è netto grazie a un numero o requisito esplicito nello scenario; nessuno scenario ammette due tipi del vocabolario sullo stesso elemento.
- [ ] Nessun difetto involontario non dichiarato su componenti sani (istanze, stato, esposizione, cache, rate limit).
- [ ] Percorso dell'operazione lineare e privo di ambiguità; correzioni (`media`) scritte come azioni concrete sullo schema; eventi legati a situazioni concrete dello scenario.
- [ ] Lunghezze sullo schema rispettate: `nome` ≤ 18, `dettaglio` ≤ 22, `etichetta` ≤ 12.
- [ ] Varianti della stessa scheda e schede del lotto usano domini e tipi di difetto diversi.
- [ ] Review del secondo modello superata senza contestazioni.
