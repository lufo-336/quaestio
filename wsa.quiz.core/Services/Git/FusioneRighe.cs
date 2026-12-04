namespace Wsa.Quiz.Core.Services.Git;

/// <summary>
/// Singolo blocco risultante da una fusione a tre vie riga per riga.
/// Un blocco rappresenta righe comuni risolte (<see cref="Comune"/> non null)
/// oppure un conflitto fra il lato nostro (<see cref="Nostro"/>) e quello loro (<see cref="Loro"/>).
/// </summary>
public sealed record BloccoFusione(
    IReadOnlyList<string>? Comune,
    IReadOnlyList<string>? Nostro,
    IReadOnlyList<string>? Loro)
{
    /// <summary>True quando il blocco è un conflitto non ancora risolto.</summary>
    public bool EConflitto => Comune == null;
}

/// <summary>
/// Risultato della fusione a tre vie di un file.
/// </summary>
public sealed record RisultatoFusione(
    bool Conflitto,
    IReadOnlyList<BloccoFusione> Blocchi);

/// <summary>
/// Fusione a tre vie riga per riga a blocchi (stile diff3 / git merge).
/// </summary>
public static class FusioneRighe
{
    private readonly record struct ModificaBase(
        int BaseInizio,
        int BaseFine,
        int AltroInizio,
        int AltroFine);

    /// <summary>
    /// Esegue il merge a tre vie fra <paramref name="base"/> (antenato comune),
    /// <paramref name="nostro"/> (HEAD) e <paramref name="loro"/> (ramo da unire).
    /// </summary>
    public static RisultatoFusione Fondi(
        IReadOnlyList<string> @base,
        IReadOnlyList<string> nostro,
        IReadOnlyList<string> loro)
    {
        var baseRighe = @base ?? Array.Empty<string>();
        var nostroRighe = nostro ?? Array.Empty<string>();
        var loroRighe = loro ?? Array.Empty<string>();

        var modNostro = CalcolaModifiche(baseRighe, nostroRighe);
        var modLoro = CalcolaModifiche(baseRighe, loroRighe);

        var blocchiRaw = new List<Pezzo>();
        int io = 0;
        int it = 0;
        int cursoreBase = 0;

        while (io < modNostro.Count || it < modLoro.Count)
        {
            int prossimoInizio = Math.Min(
                io < modNostro.Count ? modNostro[io].BaseInizio : int.MaxValue,
                it < modLoro.Count ? modLoro[it].BaseInizio : int.MaxValue);

            if (cursoreBase < prossimoInizio)
            {
                blocchiRaw.Add(Neutro(EstraiFetta(baseRighe, cursoreBase, prossimoInizio)));
                cursoreBase = prossimoInizio;
            }

            int rInizio = prossimoInizio;
            int rFine = prossimoInizio;
            int oInizioIdx = io;
            int tInizioIdx = it;

            // Unisce in un'unica regione tutte le modifiche sovrapposte o adiacenti (come xdiff in git).
            bool avanzato;
            do
            {
                avanzato = false;
                while (io < modNostro.Count && modNostro[io].BaseInizio <= rFine)
                {
                    if (modNostro[io].BaseFine > rFine)
                        rFine = modNostro[io].BaseFine;
                    io++;
                    avanzato = true;
                }

                while (it < modLoro.Count && modLoro[it].BaseInizio <= rFine)
                {
                    if (modLoro[it].BaseFine > rFine)
                        rFine = modLoro[it].BaseFine;
                    it++;
                    avanzato = true;
                }
            } while (avanzato);

            bool haNostro = io > oInizioIdx;
            bool haLoro = it > tInizioIdx;

            if (haNostro && !haLoro)
            {
                var lato = RicostruisciRegione(baseRighe, nostroRighe, modNostro, oInizioIdx, io, rInizio, rFine);
                blocchiRaw.Add(Modifica(lato));
            }
            else if (!haNostro && haLoro)
            {
                var lato = RicostruisciRegione(baseRighe, loroRighe, modLoro, tInizioIdx, it, rInizio, rFine);
                blocchiRaw.Add(Modifica(lato));
            }
            else
            {
                var latoNostro = RicostruisciRegione(baseRighe, nostroRighe, modNostro, oInizioIdx, io, rInizio, rFine);
                var latoLoro = RicostruisciRegione(baseRighe, loroRighe, modLoro, tInizioIdx, it, rInizio, rFine);

                if (LineeUguali(latoNostro, latoLoro))
                {
                    blocchiRaw.Add(Modifica(latoNostro));
                }
                else
                {
                    RaffinaConflitto(latoNostro, latoLoro, blocchiRaw);
                }
            }

            cursoreBase = rFine;
        }

        if (cursoreBase < baseRighe.Count)
            blocchiRaw.Add(Neutro(EstraiFetta(baseRighe, cursoreBase, baseRighe.Count)));

        var blocchi = RiunisciConflittiVicini(CompattaBlocchiComuni(blocchiRaw));
        bool conflitto = blocchi.Any(b => b.EConflitto);

        return new RisultatoFusione(conflitto, Array.AsReadOnly(blocchi.ToArray()));
    }

    private static List<ModificaBase> CalcolaModifiche(
        IReadOnlyList<string> @base,
        IReadOnlyList<string> altro)
    {
        var matches = CalcolaLcs(@base, altro);
        var modifiche = new List<ModificaBase>();

        int prevB = 0;
        int prevA = 0;

        foreach (var (b, a) in matches)
        {
            if (prevB < b || prevA < a)
                modifiche.Add(new ModificaBase(prevB, b, prevA, a));

            prevB = b + 1;
            prevA = a + 1;
        }

        if (prevB < @base.Count || prevA < altro.Count)
            modifiche.Add(new ModificaBase(prevB, @base.Count, prevA, altro.Count));

        return modifiche;
    }

    private static List<(int A, int B)> CalcolaLcs(
        IReadOnlyList<string> prima,
        IReadOnlyList<string> seconda)
    {
        int n = prima.Count;
        int m = seconda.Count;
        var lcs = new int[n + 1, m + 1];

        for (int i = n - 1; i >= 0; i--)
        {
            for (int j = m - 1; j >= 0; j--)
            {
                lcs[i, j] = string.Equals(prima[i], seconda[j], StringComparison.Ordinal)
                    ? lcs[i + 1, j + 1] + 1
                    : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        var matches = new List<(int A, int B)>();
        int x = 0;
        int y = 0;

        while (x < n && y < m)
        {
            if (string.Equals(prima[x], seconda[y], StringComparison.Ordinal))
            {
                matches.Add((x, y));
                x++;
                y++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                x++;
            }
            else
            {
                y++;
            }
        }

        return matches;
    }

    private static IReadOnlyList<string> RicostruisciRegione(
        IReadOnlyList<string> @base,
        IReadOnlyList<string> altro,
        List<ModificaBase> modifiche,
        int daIdx,
        int aIdx,
        int rInizio,
        int rFine)
    {
        var righe = new List<string>();
        int b = rInizio;

        for (int k = daIdx; k < aIdx; k++)
        {
            var m = modifiche[k];
            while (b < m.BaseInizio)
                righe.Add(@base[b++]);

            for (int a = m.AltroInizio; a < m.AltroFine; a++)
                righe.Add(altro[a]);

            b = m.BaseFine;
        }

        while (b < rFine)
            righe.Add(@base[b++]);

        return Array.AsReadOnly(righe.ToArray());
    }

    private static void RaffinaConflitto(
        IReadOnlyList<string> nostro,
        IReadOnlyList<string> loro,
        List<Pezzo> destinazione)
    {
        int prefisso = 0;
        int minLen = Math.Min(nostro.Count, loro.Count);
        while (prefisso < minLen && string.Equals(nostro[prefisso], loro[prefisso], StringComparison.Ordinal))
            prefisso++;

        int suffisso = 0;
        while (suffisso < (minLen - prefisso) &&
               string.Equals(nostro[nostro.Count - 1 - suffisso], loro[loro.Count - 1 - suffisso], StringComparison.Ordinal))
        {
            suffisso++;
        }

        if (prefisso > 0)
            destinazione.Add(Neutro(EstraiFetta(nostro, 0, prefisso)));

        var midNostro = EstraiFetta(nostro, prefisso, nostro.Count - suffisso);
        var midLoro = EstraiFetta(loro, prefisso, loro.Count - suffisso);

        if (midNostro.Count > 0 || midLoro.Count > 0)
        {
            var matches = (midNostro.Count > 0 && midLoro.Count > 0)
                ? CalcolaLcs(midNostro, midLoro)
                : new List<(int A, int B)>();

            // Come xdiff (XDL_MERGE_ZEALOUS, il livello di `git merge`), spezza il conflitto sulle righe
            // comuni interne; i pezzi troppo vicini li riunisce poi RiunisciConflittiVicini.
            var runComuni = EstraiRunComuni(matches);
            if (runComuni.Count == 0)
            {
                destinazione.Add(Conflitto(midNostro, midLoro));
            }
            else
            {
                int curO = 0;
                int curT = 0;

                foreach (var (oStart, tStart, len) in runComuni)
                {
                    if (curO < oStart || curT < tStart)
                        destinazione.Add(Conflitto(EstraiFetta(midNostro, curO, oStart), EstraiFetta(midLoro, curT, tStart)));

                    destinazione.Add(Neutro(EstraiFetta(midNostro, oStart, oStart + len)));
                    curO = oStart + len;
                    curT = tStart + len;
                }

                if (curO < midNostro.Count || curT < midLoro.Count)
                    destinazione.Add(Conflitto(EstraiFetta(midNostro, curO, midNostro.Count), EstraiFetta(midLoro, curT, midLoro.Count)));
            }
        }

        if (suffisso > 0)
            destinazione.Add(Neutro(EstraiFetta(nostro, nostro.Count - suffisso, nostro.Count)));
    }

    private static List<(int OStart, int TStart, int Len)> EstraiRunComuni(List<(int A, int B)> matches)
    {
        var risultato = new List<(int OStart, int TStart, int Len)>();
        int i = 0;

        while (i < matches.Count)
        {
            int oStart = matches[i].A;
            int tStart = matches[i].B;
            int len = 1;

            while (i + len < matches.Count &&
                   matches[i + len].A == oStart + len &&
                   matches[i + len].B == tStart + len)
            {
                len++;
            }

            risultato.Add((oStart, tStart, len));
            i += len;
        }

        return risultato;
    }

    /// <summary>
    /// Pezzo intermedio della fusione. <c>Neutro</c> = righe comuni non toccate da nessuna modifica
    /// (righe della base invariate, o righe uguali nei due lati di un conflitto raffinato).
    /// Le modifiche di un lato solo, o uguali sui due lati, NON sono neutre: per git sono una
    /// modifica a sé e separano i conflitti (anche quando non lasciano righe, es. una cancellazione).
    /// </summary>
    private readonly record struct Pezzo(BloccoFusione Blocco, bool Neutro);

    private static Pezzo Neutro(IReadOnlyList<string> righe) => new(CreaComune(righe), true);
    private static Pezzo Modifica(IReadOnlyList<string> righe) => new(CreaComune(righe), false);
    private static Pezzo Conflitto(IReadOnlyList<string> nostro, IReadOnlyList<string> loro) =>
        new(CreaConflitto(nostro, loro), false);

    /// <summary>
    /// Come xdl_simplify_non_conflicts di git: due conflitti separati SOLO da righe neutre,
    /// al massimo <see cref="MaxRigheFraConflitti"/>, diventano un conflitto solo
    /// (le righe in mezzo finiscono in entrambi i lati). Una modifica in mezzo li tiene separati.
    /// </summary>
    private const int MaxRigheFraConflitti = 3;

    private static List<BloccoFusione> RiunisciConflittiVicini(List<Pezzo> pezzi)
    {
        var risultato = new List<Pezzo>();

        foreach (var pezzo in pezzi)
        {
            int n = risultato.Count;
            if (pezzo.Blocco.EConflitto && n >= 2 && risultato[n - 2].Blocco.EConflitto &&
                risultato[n - 1].Neutro && risultato[n - 1].Blocco.Comune!.Count <= MaxRigheFraConflitti)
            {
                var prima = risultato[n - 2].Blocco;
                var mezzo = risultato[n - 1].Blocco.Comune!;
                risultato.RemoveRange(n - 2, 2);
                risultato.Add(Conflitto(
                    Array.AsReadOnly(prima.Nostro!.Concat(mezzo).Concat(pezzo.Blocco.Nostro!).ToArray()),
                    Array.AsReadOnly(prima.Loro!.Concat(mezzo).Concat(pezzo.Blocco.Loro!).ToArray())));
            }
            else if (pezzo.Blocco.EConflitto && n >= 1 && risultato[n - 1].Blocco.EConflitto)
            {
                // Due conflitti attaccati (nessuna riga in mezzo): per git sono già un blocco solo.
                var prima = risultato[n - 1].Blocco;
                risultato.RemoveAt(n - 1);
                risultato.Add(Conflitto(
                    Array.AsReadOnly(prima.Nostro!.Concat(pezzo.Blocco.Nostro!).ToArray()),
                    Array.AsReadOnly(prima.Loro!.Concat(pezzo.Blocco.Loro!).ToArray())));
            }
            else
            {
                risultato.Add(pezzo);
            }
        }

        // Unisce le righe comuni consecutive in un blocco solo (l'informazione "neutro" non serve più).
        var blocchi = new List<BloccoFusione>();
        List<string>? buffer = null;
        foreach (var p in risultato)
        {
            if (!p.Blocco.EConflitto)
            {
                (buffer ??= new List<string>()).AddRange(p.Blocco.Comune!);
                continue;
            }

            if (buffer != null && buffer.Count > 0)
                blocchi.Add(CreaComune(Array.AsReadOnly(buffer.ToArray())));
            buffer = null;
            blocchi.Add(p.Blocco);
        }

        if (buffer != null && buffer.Count > 0)
            blocchi.Add(CreaComune(Array.AsReadOnly(buffer.ToArray())));

        return blocchi;
    }

    /// <summary>
    /// Unisce i pezzi comuni consecutivi: il risultato è neutro solo se lo sono tutti.
    /// I pezzi vuoti neutri spariscono; quelli vuoti non neutri restano come separatori.
    /// </summary>
    private static List<Pezzo> CompattaBlocchiComuni(List<Pezzo> raw)
    {
        var risultato = new List<Pezzo>();
        List<string>? buffer = null;
        bool bufferNeutro = true;

        foreach (var pezzo in raw)
        {
            if (!pezzo.Blocco.EConflitto)
            {
                if (pezzo.Blocco.Comune!.Count == 0 && pezzo.Neutro)
                    continue;

                buffer ??= new List<string>();
                buffer.AddRange(pezzo.Blocco.Comune!);
                bufferNeutro &= pezzo.Neutro;
            }
            else
            {
                if (buffer != null)
                {
                    risultato.Add(new Pezzo(CreaComune(Array.AsReadOnly(buffer.ToArray())), bufferNeutro));
                    buffer = null;
                    bufferNeutro = true;
                }

                risultato.Add(pezzo);
            }
        }

        if (buffer != null)
            risultato.Add(new Pezzo(CreaComune(Array.AsReadOnly(buffer.ToArray())), bufferNeutro));

        return risultato;
    }

    private static BloccoFusione CreaComune(IReadOnlyList<string> righe) =>
        new(righe, null, null);

    private static BloccoFusione CreaConflitto(IReadOnlyList<string> nostro, IReadOnlyList<string> loro) =>
        new(null, nostro, loro);

    private static IReadOnlyList<string> EstraiFetta(IReadOnlyList<string> sorgente, int inizio, int fine)
    {
        int count = fine - inizio;
        if (count <= 0)
            return Array.Empty<string>();

        var arr = new string[count];
        for (int i = 0; i < count; i++)
            arr[i] = sorgente[inizio + i];

        return Array.AsReadOnly(arr);
    }

    private static bool LineeUguali(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (ReferenceEquals(a, b))
            return true;
        if (a.Count != b.Count)
            return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (!string.Equals(a[i], b[i], StringComparison.Ordinal))
                return false;
        }
        return true;
    }
}
