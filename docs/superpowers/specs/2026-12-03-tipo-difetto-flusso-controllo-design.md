# Tipo di difetto "Flusso di controllo" al posto di `RisorsaNonChiusa` — design breve

Data: 2026-12-03. Branch: `feature/tipo-flusso-controllo`.

## Perché

Il vocabolario dei 10 tipi del Laboratorio non sa classificare i bug in cui il codice esegue le istruzioni
sbagliate: `break` mancante in uno `switch`, istruzione dimenticata o di troppo, `return` nel posto sbagliato,
inizializzazione fatta una volta sola (argomento di default mutabile in Python). Oggi o si evitano (Gemini aveva
scritto uno `switch` senza `break` e si è dovuto togliere) o si classificano male (`coda-retry-job` v1:
default mutabile tipizzato `MutazioneIterazione`).

## Obiettivi / non obiettivi

- Sì: un tipo che copra questi bug, usabile da subito nelle schede nuove, con etichette it/en.
- No: lista più lunga nella UI (su telefono sono già 10 bottoni); nessuna riscrittura delle schede esistenti
  oltre a `coda-retry-job` v1.
- Da evitare: un tipo che si sovrapponga a `CondizioneInvertita`/`Confine` (la condizione sbagliata resta lì).

## Approcci considerati

- **A. Sostituire `RisorsaNonChiusa` (scelto da Luca).** Nessuna delle 45 schede lo usa e la guida lo limitava già
  ai casi dimostrabili senza file veri: è quasi impossibile da rendere visibile nell'output. La lista resta di 10.
  Costo: una scheda importata dall'utente con `RisorsaNonChiusa` verrebbe rifiutata (import esistente dal 30/11,
  caso improbabile).
- B. Aggiungere un undicesimo tipo: non rompe nulla, ma allunga la lista e lascia una voce morta.

## Design

- **Id `FlussoControllo`**, etichette "Flusso di controllo" / "Control flow" (`Lab_Difetto_FlussoControllo` nei due
  `.resx`), nella stessa posizione in `TipiDifetto.Tutti` (ultima). `RisorsaNonChiusa` sparisce da core, `.resx`,
  motore (`MotoreConfig.TipiDifetto`) e guida.
- **Definizione** (guida §7): le istruzioni eseguite sono sbagliate, non la condizione: un'istruzione manca, è di
  troppo o sta nel posto sbagliato (`break` mancante, accumulatore non azzerato, `return` dentro il ciclo invece che
  dopo, inizializzazione fatta una volta sola come il default mutabile in Python o una variabile `static`). Se il
  bug è la condizione di un `if`/ciclo si usa `CondizioneInvertita` o `Confine`.
- **`coda-retry-job` v1**: il difetto riga 1 diventa `FlussoControllo` (spiegazione invariata, indizio da
  ricontrollare).
- **Statistiche**: la categoria è l'etichetta italiana; nessuna scheda usava `RisorsaNonChiusa`, quindi nessuna
  cronologia da migrare.
- **Documentazione**: `docs/claude/contenuti-e-dati.md` (elenco dei 10 id), nota in `storia-e-roadmap.md` (la
  questione aperta si chiude).

## Lasciato a chi implementa

Test: un controllo che `TipiDifetto.Tutti` e `MotoreConfig.TipiDifetto` coincidano, se non esiste già; verificare
che `LaboratorioCoerenzaTests` passi con il nuovo id.
