# Laboratorio di architettura — piano di implementazione

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** aggiungere al Laboratorio una famiglia di schede "Architettura" (scenario + schema toccabile, tre passaggi per tre livelli) con un primo lotto di 3 schede it/en.

**Architecture:** formato, servizio, sessione e vista **propri** dell'architettura (`SchedaArch`, `ArchitetturaService`, `SessioneArchitettura`, `LaboratorioArchitetturaView`, controllo `SchemaArchitettura`); archivio comune col Lab di codice (`RisultatoQuiz`, `PausaLaboratorio` con `Linguaggio = "arch"`, id `lab:arch:…`). `LaboratorioService.Linguaggi` **non** cambia: le 45 schede di codice restano intatte.

**Tech Stack:** .NET 10, Avalonia 12.0.2 (code-behind + `INotifyPropertyChanged`, compiled bindings), xUnit.

**Spec:** `docs/superpowers/specs/2026-12-03-laboratorio-architettura-design.md` (leggerla prima di ogni task: §n qui sotto rimanda lì).

**Branch:** `feature/lab-architettura` da `main`. Commit e push a ogni task.

## Global Constraints

- Nessuna modifica di comportamento alle schede di codice: `dotnet test wsa.quiz.core.tests` resta verde a ogni task (oggi 218+ test).
- `"arch"` non entra in `LaboratorioService.Linguaggi`; id tema `"arch"`, nome canonico `"Architettura"`, `MateriaNome` = `"Architettura · Laboratorio"` (usare `LaboratorioService.SuffissoMateria`).
- `IdDomanda` = `lab:arch:<scheda>:<variante>:<passo>` con passo `percorso` | `difetto` | `evento`.
- `Categoria` nei dettagli = etichetta **italiana** del tipo (`TipiDifettoArch.EtichettaCanonica`).
- Vocabolari fissi (spec §5.4, §6.1): tipi `PuntoSingoloGuasto`, `ChiamateSincroneCatena`, `DatabaseCondiviso`, `MancaCoda`, `StatoSulNodo`, `Cache`, `TimeoutRetryIdempotenza`, `DoppiaScrittura`, `InternoEsposto`, `NessunLimiteTraffico`; ruoli `client`, `ingresso`, `servizio`, `archivio`, `coda`, `cache`; operazioni `richiesta`, `lettura`, `scrittura`, `pubblicazione`.
- Griglia di **3 colonne**; nessuno scorrimento orizzontale; area di tocco ≥ 44 (`SzTapMin`); angoli vivi, token di `Tokens.axaml`.
- Ogni stringa visibile in `Strings.resx` + `Strings.en.resx`. Etichette dei tipi: chiavi `Lab_DifettoArch_<Id>`.
- JSON letto con `StorageService.OpzioniLettura` (WebAssembly: niente serializzazione riflessiva nuova, vedi trappola 27; seguire come `SchedaLab` è già letto nel browser).
- Trappole da rileggere prima della UI: 3, 5, 6, 12, 18, 25, 26, 30 (`docs/claude/trappole.md`).

## Review Focus

- **Pausa e ripresa miste:** una pausa `arch` si riprende da Sospesi (non viene cancellata come orfana) e una pausa `cs` già salvata continua a riprendere il Lab di codice. → test in Task 3 (`RicostruisciPausa_Arch…`) e prova a mano in Task 9.
- **Cambio lingua in inglese:** voce "Architecture · Lab" e categorie arch tradotte in Statistiche/Cronologia; scheda senza file en resta in italiano senza errori. → test in Task 3 e Task 4.
- **"Ripassa" da Statistiche** su "Architettura · Laboratorio" apre una `SessioneArchitettura`, non un quiz né il Lab di codice. → Task 8, prova a mano.
- **File di scheda rotto o incoerente** in `laboratorio/arch/`: saltato senza bloccare l'avvio, conteggi corretti. → test in Task 3 (`CaricaSchede_SaltaFileRotto`).
- **Telefono stretto (320 dp), livello alto con 10 componenti:** nessuno scorrimento orizzontale, frecce e riquadri toccabili, swipe fra sezioni intatto. → mockup Task 0, prova `adb` in Task 9.

---

### Task 0: Mockup dello schema a 10 componenti (porta di Luca)

**Files:**
- Create: `docs/superpowers/specs/assets/2026-12-03-lab-architettura/schema-alta-10.html`

- [ ] **Step 1:** Disegnare in HTML statico (stile di `schema-telefono.html`) il passo 2 del livello **alta** a 320 px: 10 componenti su griglia 3 colonne, frecce ortogonali/a corsie che non attraversano i riquadri, pillole-etichetta al centro delle frecce, indicatore istanze ("×2", "1 nodo", niente sul client), 2 segni messi (bordo d'accento) ed elenco segni sotto lo schema con "Rimuovi". Affiancare una seconda variante d'instradamento (es. corsie verticali fra colonne vs corsie orizzontali fra righe).
- [ ] **Step 2:** Mandarlo a Luca (`SendUserFile`) e **aspettare la scelta**. Annotare la variante scelta in testa al file del mockup.
- [ ] **Step 3:** Commit `docs: mockup schema architettura a 10 componenti`.

### Task 1: Modelli, vocabolari, etichette

- [x] Fatto 2026-12-03 (agy): file `wsa.quiz.core/Models/Laboratorio/Architettura/SchedaArch.cs`, `VocabolariArch.cs`, `TraduzioneSchedaArch.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `Strings.en.resx`, `wsa.quiz.core.tests/ArchitetturaModelliTests.cs` — verifica: non eseguita (sessione headless senza shell: `dotnet build` e `dotnet test` demandati al processo chiamante); file riletti

**Files:**
- Create: `wsa.quiz.core/Models/Laboratorio/Architettura/SchedaArch.cs` (classi `SchedaArch`, `VarianteArch`, `ComponenteArch`, `CollegamentoArch`, `DifettoArch`, `CorrezioneArch`, `EventoArch`)
- Create: `wsa.quiz.core/Models/Laboratorio/Architettura/VocabolariArch.cs` (`TipiDifettoArch`, `RuoliArch`, `OperazioniArch`)
- Create: `wsa.quiz.core/Models/Laboratorio/Architettura/TraduzioneSchedaArch.cs`
- Modify: `wsa.quiz.core/Risorse/Strings.resx`, `Strings.en.resx`
- Test: `wsa.quiz.core.tests/ArchitetturaModelliTests.cs`

**Interfaces — Produces:**
- `SchedaArch { string Id, Titolo, Livello, Scenario, Operazione; List<VarianteArch> Varianti }`.
- `VarianteArch { string Id; List<ComponenteArch> Componenti; List<CollegamentoArch> Collegamenti; List<string> Percorso; string SpiegazionePercorso; List<DifettoArch> Difetti; List<EventoArch> Eventi }`
- `ComponenteArch { string Id, Nome, Dettaglio, Ruolo; int Riga, Colonna, Istanze; bool ConStato, Esposto }` (`Colonna` 0..2)
- `CollegamentoArch { string Id, Da, A, Etichetta, Operazione; bool Sincrono }`
- `DifettoArch { List<string> Elementi; string Tipo, Indizio, Spiegazione; List<CorrezioneArch> Correzioni }` — `CorrezioneArch { string Testo; bool Giusta }`
- `EventoArch { string Testo, Esito; bool Espone }`
- `TipiDifettoArch.Tutti : string[]`, `Valido(string)`, `Etichetta(string)`, `EtichettaCanonica(string)` — stesso schema di `TipiDifetto` ma prefisso `Lab_DifettoArch_`.
- `RuoliArch.Tutti`, `OperazioniArch.Tutti` (costanti stringa come in Global Constraints) + `Valido(string)`.
- `TraduzioneSchedaArch`: `Titolo`, `Scenario`, `Operazione`, `SpiegazionePercorso` e, per variante (chiave `Id`), dizionari per id di `Nome`/`Dettaglio` dei componenti, `Etichetta` dei collegamenti, e liste posizionali per difetti (`Indizio`, `Spiegazione`, testi correzioni) ed eventi (`Testo`, `Esito`). Forma esatta al builder, purché copra tutti i testi di spec §6.1.

- [ ] **Step 1: Test che falliscono**

```csharp
[Fact] public void TipiDifettoArch_DieciVoci_TutteConEtichettaItEn()
{
    Assert.Equal(10, TipiDifettoArch.Tutti.Length);
    foreach (var t in TipiDifettoArch.Tutti)
    {
        Assert.NotEqual(t, TipiDifettoArch.EtichettaCanonica(t));          // chiave presente in it
        Assert.False(string.IsNullOrWhiteSpace(Strings.ResourceManager.GetString($"Lab_DifettoArch_{t}", new CultureInfo("en"))));
    }
    Assert.Equal("Punto singolo di guasto", TipiDifettoArch.EtichettaCanonica(TipiDifettoArch.PuntoSingoloGuasto));
}
[Fact] public void SchedaArch_DeserializzaEsempioMinimo()  // JSON inline con 2 componenti, 1 collegamento, 1 difetto, 2 eventi
```

- [ ] **Step 2:** `dotnet test wsa.quiz.core.tests --filter ArchitetturaModelliTests` → FAIL (tipi inesistenti).
- [ ] **Step 3:** Scrivere modelli e vocabolari; etichette it = testi di spec §5.4 (titoli in grassetto), en tradotte.
- [ ] **Step 4:** Test → PASS; suite intera verde.
- [ ] **Step 5:** Commit `feat(arch): modelli e vocabolari delle schede di architettura`.

### Task 2: Validatore delle schede (coerenza + plausibilità)

- [x] Fatto 2026-12-03 (agy): file `wsa.quiz.core/Services/ValidatoreSchedeArch.cs`, `wsa.quiz.core.tests/Dati/SchedeArch/` (3 valide + 31 rotte), `wsa.quiz.core.tests/ValidatoreSchedeArchTests.cs`, `wsa.quiz.core.tests/Wsa.Quiz.Core.Tests.csproj` — verifica: non eseguita (sessione headless senza shell: `dotnet build` e `dotnet test` demandati al processo chiamante); file riletti

**Files:**
- Create: `wsa.quiz.core/Services/ValidatoreSchedeArch.cs`
- Create: `wsa.quiz.core.tests/Dati/SchedeArch/` (una scheda valida per livello + una rotta per ogni regola)
- Test: `wsa.quiz.core.tests/ValidatoreSchedeArchTests.cs`

**Interfaces — Produces:** `static List<string> ValidatoreSchedeArch.Verifica(SchedaArch s)` — lista vuota = valida; ogni errore nomina scheda, variante, elemento.

Regole (spec §6.2 punti 1 e 2), tutte in `Verifica`:
- id scheda kebab-case; livello in `LivelliLab.Tutti`; 2–4 varianti con id unici; testi obbligatori non vuoti;
- componenti: id unici, ruolo valido, `Colonna` 0..2, `Riga` ≥ 0, nessuna casella doppia, `Istanze` ≥ 1; collegamenti: id unici (anche rispetto ai componenti), `Da`/`A` esistenti, operazione valida;
- `Percorso`: ≥ 2 componenti esistenti, ogni coppia consecutiva unita da un collegamento `Da→A`;
- difetti: 1 a base/media, 2–3 ad alta; `Elementi` non vuoti ed esistenti; tipi validi; insiemi **disgiunti**; `Correzioni` esattamente 3 con una `Giusta` a livello media, assenti altrove;
- eventi: 3–4, almeno uno `Espone` e almeno uno no;
- plausibilità per tipo (una funzione privata per regola, come da spec §6.2.2; tipi senza regola passano).

- [ ] **Step 1: Test che falliscono** — `[Theory]` sulle schede valide → `Assert.Empty(Verifica(s))`; `[Theory]` sulle rotte con il frammento d'errore atteso, almeno:
  `percorso-non-collegato`, `difetti-sovrapposti`, `casella-doppia`, `spof-con-due-istanze` ("PuntoSingoloGuasto"), `catena-solo-client-ingresso` (catena client→ingresso→servizio→archivio sana **rifiutata** come ChiamateSincroneCatena), `esposto-su-ingresso` (InternoEsposto su ruolo `ingresso` rifiutato), `db-condiviso-un-servizio`, `doppia-scrittura-una-freccia`, `media-senza-correzione-giusta`, `eventi-tutti-espongono`.
- [ ] **Step 2:** test → FAIL.
- [ ] **Step 3:** implementare `Verifica`.
- [ ] **Step 4:** test → PASS; suite verde.
- [ ] **Step 5:** Commit `feat(arch): validatore di coerenza e plausibilità`.

### Task 3: `ArchitetturaService` (caricamento, correzione, sessioni) + isolamento dei test esistenti

- [x] Fatto 2026-12-03 (agy): file `wsa.quiz.core/Services/ArchitetturaService.cs`, `wsa.quiz.core/Services/LaboratorioService.cs`, `wsa.quiz.core.tests/LaboratorioCoerenzaTests.cs`, `wsa.quiz.core.tests/MotoreLaboratorioTests.cs`, `wsa.quiz.core.tests/ArchitetturaCoerenzaTests.cs`, `wsa.quiz.core.tests/ArchitetturaServiceTests.cs` — verifica: non eseguita (sessione headless senza shell: `dotnet build` e `dotnet test` demandati al processo chiamante); file riletti

**Files:**
- Create: `wsa.quiz.core/Services/ArchitetturaService.cs`
- Modify: `wsa.quiz.core/Services/LaboratorioService.cs` (solo rendere `internal` l'estrazione dello storico, se si riusa)
- Modify: `wsa.quiz.core.tests/LaboratorioCoerenzaTests.cs` (`FileSchede`, `TraduzioniEnLab_NessunFileSenzaScheda`), `wsa.quiz.core.tests/MotoreLaboratorioTests.cs:65` — escludere la cartella `arch`
- Create: `wsa.quiz.core.tests/ArchitetturaCoerenzaTests.cs` (Theory su `laboratorio/arch/*.json` → `ValidatoreSchedeArch.Verifica` vuoto + traduzione en presente e allineata; con cartella vuota/assente il Theory non ha casi e un `[Fact]` controlla solo che non ci siano traduzioni orfane)
- Test: `wsa.quiz.core.tests/ArchitetturaServiceTests.cs`

**Interfaces — Consumes:** Task 1, Task 2. **Produces:**
- `const string IdTema = "arch"`, `const string NomeCanonico = "Architettura"`, `string MateriaNome => NomeCanonico + LaboratorioService.SuffissoMateria`
- `List<SchedaArch> CaricaSchede(IFonteDati fonte, string lingua = Lingue.Base)` — legge `laboratorio/arch`, scarta (senza eccezioni) i file illeggibili o con `Verifica` non vuoto, sovrappone `traduzioni/<lingua>/laboratorio/arch/<id>.json`.
- `string IdPasso(SchedaArch s, VarianteArch v, string passo)` → `lab:arch:{s.Id}:{v.Id}:{passo}`; costanti `PassoPercorso = "percorso"`, `PassoDifetto = "difetto"`, `PassoEvento = "evento"`.
- `bool PercorsoCorretto(VarianteArch v, string livello, IReadOnlyList<string> tocchi)` — base: `tocchi` = [ultimo componente di `Percorso` che ha un collegamento in ingresso con operazione `scrittura`; se nessuno, l'ultimo del percorso]; media: insieme uguale (ordine libero); alta: sequenza uguale.
- `DifettoArch? DifettoDi(VarianteArch v, string elementoId)`; `bool TipoCorretto(VarianteArch v, string elementoId, string tipo)`; `bool CorrezioneCorretta(VarianteArch v, string elementoId, int indiceCorrezione)`; `bool EventoCorretto(VarianteArch v, int indice)`.
- `double PunteggioReview(VarianteArch v, IReadOnlyDictionary<string, string> segni)` (chiave = id elemento, valore = tipo), algoritmo:
  ```
  per ogni difetto d: M = segni su d.Elementi
    M vuoto → 0
    se ∃ m∈M con tipo == d.Tipo → +1, e −1 per ogni m∈M con tipo ≠ d.Tipo
    altrimenti → +0,5, e −1 per ogni segno di M oltre il primo
  −1 per ogni segno su un elemento fuori da tutti gli insiemi
  risultato = clamp(totale / numero difetti, 0, 1); esito con LaboratorioService.EsitoReview
  ```
- `string CategoriaPassoDifetto(VarianteArch v, IReadOnlyDictionary<string,string> segni)` — tipo canonico del primo difetto (in ordine) mancato o col tipo sbagliato; se tutti giusti `Difetti[0]` (spec §5.3).
- `Prepara(...)`, `Conteggi(...)`, `CoppieDaId(...)`, `RicostruisciPausa(PausaLaboratorio, IReadOnlyList<SchedaArch>) → (List<(SchedaArch, VarianteArch)> Coppie, int Indice)` — stesse regole e firme di `LaboratorioService`, con `SchedaArch`/`VarianteArch`; la chiave di storico usa `"arch"` come linguaggio.

- [ ] **Step 1: Test che falliscono**, almeno:
  - `PercorsoCorretto_Base_SoloArchivioScritto`, `_Media_OrdineLibero`, `_Alta_OrdineConta`
  - `PunteggioReview_TuttoGiusto_1`, `_SegnaTuttoNonConviene` (segni su ogni elemento → < 0,5), `_DueSegniStessoInsiemeStessoTipo_Neutro` (=1), `_DueSegniStessoInsiemeTipoDiverso_Penalizza`, `_TipoSbagliato_Mezzo`
  - `CategoriaPassoDifetto_PrimoMancato`
  - `CaricaSchede_SaltaFileRotto` (cartella temporanea con un JSON valido e uno rotto → 1 scheda), `CaricaSchede_TraduzioneEn_SovrapponeTesti`, `CaricaSchede_SenzaTraduzione_RestaItaliano`
  - `RicostruisciPausa_Arch_RiprendeDallIndice`, `RicostruisciPausa_SchedaSparita_ScalaIndice`
  - `CoppieDaId_IgnoraIdDiCodice` (id `lab:cs:…` non producono coppie arch)
- [ ] **Step 2:** test → FAIL.
- [ ] **Step 3:** implementare; escludere `arch` dai tre test esistenti.
- [ ] **Step 4:** `dotnet test wsa.quiz.core.tests` → tutto verde.
- [ ] **Step 5:** Commit `feat(arch): servizio di caricamento, correzione e sessione`.

### Task 4: Etichette in archivio (Statistiche, Cronologia, Sospesi)

- [x] Fatto 2026-12-03 (agy): file `wsa.quiz.core/Services/EtichetteContenuti.cs`, `wsa.quiz.app/State/SessioneSospesaItem.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx`, `wsa.quiz.core.tests/EtichetteArchTests.cs` — verifica: non eseguita (sessione headless senza shell: `dotnet build Wsa.Quiz.sln` e `dotnet test wsa.quiz.core.tests` demandati al processo chiamante); file riletti

**Files:**
- Modify: `wsa.quiz.core/Services/EtichetteContenuti.cs` (`Materia`, `Categoria`)
- Modify: `wsa.quiz.app/State/SessioneSospesaItem.cs:100`
- Modify: `Strings.resx`/`.en.resx` (`Lab_Arch_Nome` = "Architettura" / "Architecture")
- Test: estendere i test esistenti di `EtichetteContenuti` (o nuovo `EtichetteArchTests.cs`)

- [ ] **Step 1: Test che falliscono:** con cultura en, `Materia("Architettura · Laboratorio") == "Architecture · Lab"` (usare `Strings.Lab_ModoLaboratorio`); `Categoria("Architettura · Laboratorio", "Punto singolo di guasto") == ` etichetta en; categoria di codice invariata (`Categoria("C# · Laboratorio", "Divisione intera")` come oggi).
- [ ] **Step 2:** FAIL. **Step 3:** in `Categoria` cercare prima in `TipiDifettoArch` se il prefisso è `ArchitetturaService.NomeCanonico`, poi in `TipiDifetto`; `SessioneSospesaItem` mostra `Strings.Lab_Arch_Nome` quando `pausa.Linguaggio == "arch"`.
- [ ] **Step 4:** verde. **Step 5:** Commit `feat(arch): etichette tradotte in statistiche, cronologia e sospesi`.

### Task 5: Guida di generazione e primo lotto (3 schede + en)

**Files:**
- Create: `generazione-laboratorio/GUIDA_SCHEDE_ARCHITETTURA.md`
- Create: `laboratorio/arch/<id>.json` ×3 (una per livello, 2 varianti ciascuna)
- Create: `traduzioni/en/laboratorio/arch/<id>.json` ×3

- [x] **Step 1:** Scrivere la guida: formato JSON completo con un esempio intero, vocabolari con definizione, **confini fra tipi vicini** (spec §5.4) con un esempio giusto e uno contestabile per coppia, regole di plausibilità, dimensioni per livello (spec §5.6), regola "percorso disegnato senza ambiguità", correzioni come azioni sullo schema, eventi legati allo scenario, domini vari, niente tipi ripetuti nel lotto. Indicare che la verifica è `dotnet test wsa.quiz.core.tests --filter Architettura`.
- [x] **Step 2:** Bozze del lotto con agy (`--role write`, brief che cita guida e spec; base e media e alta su domini e tipi diversi).
- [ ] **Step 3:** `dotnet test wsa.quiz.core.tests --filter Architettura` → verde (correggere le bozze finché passa).
- [ ] **Step 4:** Review di un secondo modello su agy con la domanda di spec §6.2.3; riscrivere le schede contestabili; rilanciare i test.
- [ ] **Step 5:** Traduzioni en (agy, ruolo `doc`); test di allineamento verdi.
- [ ] **Step 6:** Commit `feat(arch): guida di generazione e primo lotto di schede`.

### Task 6: Controllo `SchemaArchitettura`

- [x] Fatto 2026-12-03 (agy): file `wsa.quiz.app/Controls/SchemaArchitettura.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx` — verifica: non eseguita (sessione headless senza shell: `dotnet build Wsa.Quiz.sln` demandato al processo chiamante); file riletti

**Files:**
- Create: `wsa.quiz.app/Controls/SchemaArchitettura.cs` (controllo in codice, nessun binding complesso)

**Interfaces — Consumes:** `VarianteArch` (Task 1). **Produces:**
- `VarianteArch? Variante { get; set; }` → ricostruisce il disegno.
- `event EventHandler<string>? ElementoToccato` (id componente o collegamento).
- `void ImpostaStato(string id, StatoElementoArch stato)`, `void AzzeraStati()`; `enum StatoElementoArch { Normale, Selezionato, Segnato, Giusto, Sbagliato }`.
- `void MostraNumeri(IReadOnlyList<string> idInOrdine)` (numeri d'ordine sui riquadri per il percorso dell'alta), `void NascondiNumeri()`.
- `bool Interattivo { get; set; }`.

- [ ] **Step 1:** Layout: larghezza disponibile divisa in 3 colonne; righe ad altezza fissa con corsie fra le righe per frecce e pillole; instradamento come la variante scelta nel Task 0. Riquadro = nome, dettaglio, indicatore istanze (`"×N"` se > 1, `Strings` "1 nodo" se 1, niente se ruolo `client`). Pillola al centro di ogni freccia con `Etichetta`, area di tocco ≥ `SzTapMin`. Colori degli stati dai token esistenti (accento, verde/rosso di `QuizColors`).
- [ ] **Step 2:** Pagina di prova temporanea non necessaria: verificare caricando una scheda del Task 5 nella vista del Task 7. Qui: `dotnet build Wsa.Quiz.sln` verde.
- [ ] **Step 3:** Commit `feat(arch): controllo che disegna lo schema toccabile`.

### Task 7: `SessioneArchitettura` e `LaboratorioArchitetturaView`

- [x] Fatto 2026-12-03 (agy): file `wsa.quiz.app/State/SessioneArchitettura.cs`, `wsa.quiz.app/Views/LaboratorioArchitetturaView.axaml`, `wsa.quiz.app/Views/LaboratorioArchitetturaView.axaml.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx` — verifica: non eseguita (sessione headless senza shell: `dotnet build Wsa.Quiz.sln` demandato al processo chiamante); file riletti

**Files:**
- Create: `wsa.quiz.app/State/SessioneArchitettura.cs`
- Create: `wsa.quiz.app/Views/LaboratorioArchitetturaView.axaml` + `.axaml.cs`
- Modify: `Strings.resx`/`.en.resx` (testi dei tre passi, istruzioni per livello, "1 nodo", contatore difetti, elenco segni)

**Interfaces — Consumes:** Task 3 (`ArchitetturaService`), Task 6. **Produces:**
- `SessioneArchitettura(List<(SchedaArch, VarianteArch)> coppie, string livello)`; `static SessioneArchitettura RiprendiDa(PausaLaboratorio pausa, IReadOnlyList<SchedaArch> schede)`; `PausaLaboratorio CreaPausa()` (con `Linguaggio = ArchitetturaService.IdTema`); `RisultatoQuiz CreaRisultato()`; `string? IdSessionePausa`; `event EventHandler? Concluso` — stessi nomi e semantica di `SessioneLaboratorio` (leggerla e ricalcarla: tempo, indice, dettagli delle schede concluse, granularità di pausa per scheda).
- Un `DettaglioRisposta` per passaggio, con `IdDomanda`, `MateriaNome`, `Categoria` come in Global Constraints e spec §5.3; testi leggibili (nomi degli elementi, "Server web → Database").

Comportamento della vista (spec §5.2): intestazione e barra dei passi come `LaboratorioView`; scenario sopra lo schema.
- Passo 1: istruzione per livello; base un tocco, media tocchi multipli + Conferma, alta tocchi in ordine con numeri e "Annulla ultimo"; nessun secondo tentativo; dopo la conferma percorso giusto illuminato + `SpiegazionePercorso`.
- Passo 2: base tocco + tipo (chip dei 10 tipi); media tocco + 3 correzioni; seconda possibilità con `Indizio`, poi insieme giusto illuminato; alta segni multipli con tipo, contatore "segni n · difetti m", elenco segni con "Rimuovi" sotto lo schema; esito con spiegazioni.
- Passo 3: 3–4 eventi; dopo la scelta per ogni evento `Esito` ed `Espone`.

- [ ] **Step 1:** `SessioneArchitettura` con logica di punteggio solo tramite `ArchitetturaService` (nessuna regola duplicata nella vista).
- [ ] **Step 2:** Vista e code-behind; tasti come nel Lab di codice (Invio = Conferma/Avanti, trappola 8).
- [ ] **Step 3:** `dotnet build Wsa.Quiz.sln` verde.
- [ ] **Step 4:** Commit `feat(arch): sessione e vista del Laboratorio di architettura`.

### Task 8: Ingresso e smistamenti (Home, MainView, Gestione contenuti)

- [x] Fatto 2026-12-03 (agy): file `wsa.quiz.core/Models/PreferenzeUtente.cs`, `wsa.quiz.core/Risorse/Strings.resx`, `wsa.quiz.core/Risorse/Strings.en.resx`, `wsa.quiz.app/Views/HomeView.axaml.cs`, `wsa.quiz.app/MainView.axaml.cs`, `wsa.quiz.app/Views/GestioneContenutiView.axaml.cs` — verifica: non eseguita (sessione headless senza shell: `dotnet build Wsa.Quiz.sln` e `dotnet test wsa.quiz.core.tests` demandati al processo chiamante); file riletti

**Files:**
- Modify: `wsa.quiz.app/Views/HomeView.axaml.cs` (≈ righe 420–440, 598, avvio ≈ 789)
- Modify: `wsa.quiz.app/MainView.axaml.cs` (≈ 34, 78, 669, 759, 884, 964, 1018)
- Modify: `wsa.quiz.app/Views/GestioneContenutiView.axaml.cs` (≈ 134)

- [ ] **Step 1: MainView:** campo `List<SchedaArch> _schedeArch` caricato accanto a `_schedeLab` (riga ≈ 669, stessa lingua contenuti, ricaricato al cambio lingua come `_schedeLab`); passato a `HomeView.Inizializza`. Metodo `AvviaArchitetturaView(SessioneArchitettura)` speculare ad `AvviaLaboratorioView` (pausa, conclusione → Riepilogo, salvataggio cronologia).
- [ ] **Step 2: MainView smistamenti:** `OnRiprendiSospesaLab` → se `pausa.Linguaggio == "arch"` usa `SessioneArchitettura.RiprendiDa(pausa, _schedeArch)`; `OnRipassaRichiesto` → se `req.MateriaCanon == ArchitetturaService.MateriaNome` usa `ArchitetturaService.CoppieDaId` e `SessioneArchitettura`; blocco lingua riga 78 → `is QuizView or LaboratorioView or LaboratorioArchitetturaView`.
- [ ] **Step 3: HomeView:** voce `LinguaggioLabItem("arch", Strings.Lab_Arch_Nome, n)` aggiunta **dopo** i linguaggi se `n > 0`; conteggi e avvio passano da `ArchitetturaService` quando `_labLinguaggio == "arch"`; nuovo evento `event EventHandler<SessioneArchitettura>? ArchitetturaAvviata` gestito da MainView. Preferenza `LabLinguaggio = "arch"` salvata come le altre.
- [ ] **Step 4: Gestione contenuti:** riga in sola lettura "Architettura · N incluse", fuori da import/eliminazione e da "Genera con l'IA".
- [ ] **Step 5:** `dotnet build Wsa.Quiz.sln` e `dotnet test wsa.quiz.core.tests` verdi.
- [ ] **Step 6:** Commit `feat(arch): ingresso da Home, ripresa, ripasso e gestione contenuti`.

### Task 9: Documentazione e prova a mano

**Files:**
- Modify: `CLAUDE.md` (stato, layout repo: `laboratorio/arch/`, guida), `docs/claude/contenuti-e-dati.md` (formato e verifica delle schede arch), `docs/claude/architettura-gui.md` (SessioneArchitettura, SchemaArchitettura, smistamenti)

- [ ] **Step 1:** Aggiornare i tre documenti (brevi, nello stile esistente).
- [ ] **Step 2:** Desktop: `dotnet run --project wsa.quiz.desktop` — una sessione per livello, pausa e ripresa da Sospesi, "Ripassa" da Statistiche, lingua en.
- [ ] **Step 3:** Telefono o emulatore (`docs/claude/piattaforme-e-distribuzione.md`): livello alta a 320–400 dp, nessuno scroll orizzontale, swipe fra sezioni con `adb shell input swipe` (trappola 30).
- [ ] **Step 4:** Consegnare a Luca la lista di prova a mano; il piano si chiude con il suo ok.
- [ ] **Step 5:** Commit `docs: Laboratorio di architettura`; review del branch, poi merge su `main` dopo l'ok di Luca.
