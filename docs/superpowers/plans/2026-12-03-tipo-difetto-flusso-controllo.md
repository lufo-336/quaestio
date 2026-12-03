# Tipo di difetto FlussoControllo — piano

> Esecuzione diretta (Claude, inline). Passi con checkbox.

**Goal:** sostituire `RisorsaNonChiusa` con `FlussoControllo` ("Flusso di controllo" / "Control flow") nel vocabolario
dei tipi di difetto del Laboratorio.

**Architecture:** il vocabolario vive in `TipiDifetto.Tutti` (core) con etichette `Lab_Difetto_<id>` nei `.resx`; il
motore file-based ne ha una copia in `MotoreConfig.TipiDifetto`. Si cambia l'id in tutti e due, più guida, una scheda e
la documentazione.

**Spec:** `docs/superpowers/specs/2026-12-03-tipo-difetto-flusso-controllo-design.md`

## Global Constraints

- Id `FlussoControllo`, etichetta it "Flusso di controllo", en "Control flow", ultima posizione in `Tutti`.
- La lista resta di 10 tipi; `RisorsaNonChiusa` non resta da nessuna parte (salvo i piani/spec storici in `docs/superpowers/`).

## Review Focus

- Core e motore disallineati (un id accettato dal motore e rifiutato all'import, o viceversa): pinnato dal test di Task 1.
- Etichetta mancante in una lingua: `Etichetta` ricadrebbe sull'id grezzo nella UI: pinnato dal test di Task 1.

---

### Task 1: vocabolario, etichette, motore, test

**Files:** `wsa.quiz.core/Models/Laboratorio/TipiDifetto.cs`, `wsa.quiz.core/Risorse/Strings.resx`,
`wsa.quiz.core/Risorse/Strings.en.resx` (riga 321), `generazione-laboratorio/motore-laboratorio.cs` (`MotoreConfig.TipiDifetto`),
test in `wsa.quiz.core.tests/LaboratorioServiceTests.cs`.

- [x] Test `TipiDifetto_CoincideConMotoreEdHaEtichette`: legge `generazione-laboratorio/motore-laboratorio.cs`, estrae
      le stringhe del blocco `TipiDifetto = [ ... ];` e asserisce che siano uguali (stesso ordine) a `TipiDifetto.Tutti`;
      `Assert.Contains("FlussoControllo", TipiDifetto.Tutti)`; per ogni id, etichetta in `it` e `en` diversa dall'id;
      `EtichettaCanonica("FlussoControllo") == "Flusso di controllo"`.
- [x] Eseguirlo: deve fallire (manca `FlussoControllo`).
- [x] Costante `public const string FlussoControllo = "FlussoControllo";` al posto di `RisorsaNonChiusa` (anche in `Tutti`),
      `Lab_Difetto_FlussoControllo` nei due `.resx`, stessa sostituzione nel motore.
- [x] `dotnet test wsa.quiz.core.tests --filter "Laboratorio|Motore|ValidatoreImportSchede|SchedeUtente"`: verde.

### Task 2: guida, scheda `coda-retry-job`, documentazione

**Files:** `generazione-laboratorio/GUIDA_GENERAZIONE_SCHEDE.md` §7, `laboratorio/py/coda-retry-job.json` (v1, difetto riga 1),
`docs/claude/contenuti-e-dati.md`, `docs/claude/storia-e-roadmap.md`.

- [x] Guida §7: elenco dei 10 tipi aggiornato; sostituire la riga su `RisorsaNonChiusa` con la definizione della spec
      (istruzione mancante, di troppo o fuori posto; inizializzazione fatta una volta sola; la condizione sbagliata resta
      `CondizioneInvertita`/`Confine`), con un esempio per C# (`return` dentro il ciclo), Python (default mutabile),
      C/C++ (`break` mancante in uno `switch`).
- [x] `coda-retry-job` v1: `tipo` del difetto riga 1 → `FlussoControllo`; indizio/spiegazione ricontrollati (it/en).
- [x] Doc: elenco degli id in `contenuti-e-dati.md`; in `storia-e-roadmap.md` la questione aperta diventa chiusa.
- [x] `dotnet run generazione-laboratorio/motore-laboratorio.cs -- --verifica laboratorio/*/*.json`: tutte `OK`;
      suite completa `dotnet test wsa.quiz.core.tests`: verde; `dotnet build wsa.quiz.desktop`: 0 errori.
- [x] Commit, push, merge in `main`.
