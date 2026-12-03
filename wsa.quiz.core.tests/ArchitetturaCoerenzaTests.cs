using System.Text.Json;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Models.Laboratorio.Architettura;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.Core.Tests;

/// <summary>
/// Verifica la coerenza strutturale e le traduzioni delle schede in <c>laboratorio/arch/*.json</c>.
/// Quando la cartella non esiste o non contiene schede, i controlli sulle schede passano senza errori
/// e resta attivo il controllo sulle eventuali traduzioni orfane.
/// </summary>
public class ArchitetturaCoerenzaTests
{
    private static string DirArch() =>
        Path.Combine(LaboratorioCoerenzaTests.Radice(), "laboratorio", ArchitetturaService.IdTema);

    private static string DirTradEnArch() =>
        Path.Combine(LaboratorioCoerenzaTests.Radice(), "traduzioni", "en", "laboratorio", ArchitetturaService.IdTema);

    private static string[] FileSchedeArch()
    {
        string dir = DirArch();
        if (!Directory.Exists(dir)) return [];
        return Directory.GetFiles(dir, "*.json").OrderBy(p => p, StringComparer.Ordinal).ToArray();
    }

    private static SchedaArch CaricaScheda(string path) =>
        JsonSerializer.Deserialize<SchedaArch>(File.ReadAllText(path), StorageService.OpzioniLettura)
        ?? throw new InvalidOperationException($"Scheda nulla in {path}");

    [Fact]
    public void IdSchedeArch_Unici()
    {
        var files = FileSchedeArch();
        if (files.Length == 0) return;

        var visti = new HashSet<string>(StringComparer.Ordinal);
        var duplicati = new List<string>();
        foreach (var file in files)
        {
            var scheda = CaricaScheda(file);
            Assert.False(string.IsNullOrWhiteSpace(scheda.Id), $"{Path.GetFileName(file)}: id vuoto");
            if (!visti.Add(scheda.Id))
                duplicati.Add(scheda.Id);
        }

        Assert.Empty(duplicati);
    }

    [Fact]
    public void SchedeArch_TutteCoerentiEValide()
    {
        var files = FileSchedeArch();
        if (files.Length == 0) return;

        foreach (var file in files)
        {
            var scheda = CaricaScheda(file);
            var errori = ValidatoreSchedeArch.Verifica(scheda);
            Assert.True(errori.Count == 0, $"{Path.GetFileName(file)}:\n{string.Join("\n", errori)}");
        }
    }

    [Fact]
    public void SchedeArch_HannoTraduzioneEnAllineata()
    {
        var files = FileSchedeArch();
        if (files.Length == 0) return;

        string dirTrad = DirTradEnArch();
        foreach (var file in files)
        {
            var scheda = CaricaScheda(file);
            string pathTrad = Path.Combine(dirTrad, $"{scheda.Id}.json");
            Assert.True(File.Exists(pathTrad), $"Traduzione inglese mancante: traduzioni/en/laboratorio/arch/{scheda.Id}.json");

            var trad = JsonSerializer.Deserialize<TraduzioneSchedaArch>(
                File.ReadAllText(pathTrad), StorageService.OpzioniLettura);
            Assert.NotNull(trad);
            Assert.False(string.IsNullOrWhiteSpace(trad.Titolo), $"{scheda.Id} (en): titolo vuoto");
            Assert.False(string.IsNullOrWhiteSpace(trad.Scenario), $"{scheda.Id} (en): scenario vuoto");
            Assert.False(string.IsNullOrWhiteSpace(trad.Operazione), $"{scheda.Id} (en): operazione vuota");
            Assert.NotNull(trad.Varianti);

            var attese = scheda.Varianti.Select(v => v.Id).ToHashSet(StringComparer.Ordinal);
            var trovate = trad.Varianti.Keys.ToHashSet(StringComparer.Ordinal);
            Assert.True(
                attese.SetEquals(trovate),
                $"{scheda.Id} (en): varianti non corrispondenti (attese: [{string.Join(", ", attese)}], trovate: [{string.Join(", ", trovate)}])");

            foreach (var v in scheda.Varianti)
            {
                var tv = trad.Varianti[v.Id];
                Assert.NotNull(tv);
                Assert.False(string.IsNullOrWhiteSpace(tv.SpiegazionePercorso), $"{scheda.Id} {v.Id} (en): spiegazionePercorso vuota");

                Assert.NotNull(tv.Componenti);
                foreach (var c in v.Componenti)
                {
                    Assert.True(
                        tv.Componenti.TryGetValue(c.Id, out var tc) && tc != null,
                        $"{scheda.Id} {v.Id} (en): componente '{c.Id}' mancante");
                    Assert.False(string.IsNullOrWhiteSpace(tc!.Nome), $"{scheda.Id} {v.Id} componente '{c.Id}' (en): nome vuoto");
                    if (!string.IsNullOrWhiteSpace(c.Dettaglio))
                        Assert.False(string.IsNullOrWhiteSpace(tc.Dettaglio), $"{scheda.Id} {v.Id} componente '{c.Id}' (en): dettaglio vuoto");
                }

                Assert.NotNull(tv.Collegamenti);
                foreach (var k in v.Collegamenti)
                {
                    Assert.True(
                        tv.Collegamenti.TryGetValue(k.Id, out var etichetta) && !string.IsNullOrWhiteSpace(etichetta),
                        $"{scheda.Id} {v.Id} (en): etichetta collegamento '{k.Id}' mancante o vuota");
                }

                Assert.NotNull(tv.Difetti);
                Assert.Equal(v.Difetti.Count, tv.Difetti.Count);
                for (int i = 0; i < v.Difetti.Count; i++)
                {
                    var td = tv.Difetti[i];
                    Assert.NotNull(td);
                    Assert.False(string.IsNullOrWhiteSpace(td.Indizio), $"{scheda.Id} {v.Id} difetto {i + 1} (en): indizio vuoto");
                    Assert.False(string.IsNullOrWhiteSpace(td.Spiegazione), $"{scheda.Id} {v.Id} difetto {i + 1} (en): spiegazione vuota");

                    if (scheda.Livello == LivelliLab.Media || v.Difetti[i].Correzioni.Count > 0)
                    {
                        Assert.NotNull(td.Correzioni);
                        Assert.Equal(v.Difetti[i].Correzioni.Count, td.Correzioni.Count);
                        for (int j = 0; j < td.Correzioni.Count; j++)
                            Assert.False(string.IsNullOrWhiteSpace(td.Correzioni[j]), $"{scheda.Id} {v.Id} difetto {i + 1} correzione {j + 1} (en): testo vuoto");
                    }
                }

                Assert.NotNull(tv.Eventi);
                Assert.Equal(v.Eventi.Count, tv.Eventi.Count);
                for (int i = 0; i < v.Eventi.Count; i++)
                {
                    var te = tv.Eventi[i];
                    Assert.NotNull(te);
                    Assert.False(string.IsNullOrWhiteSpace(te.Testo), $"{scheda.Id} {v.Id} evento {i + 1} (en): testo vuoto");
                    Assert.False(string.IsNullOrWhiteSpace(te.Esito), $"{scheda.Id} {v.Id} evento {i + 1} (en): esito vuoto");
                }
            }
        }
    }

    [Fact]
    public void TraduzioniEnArch_NessunFileSenzaScheda()
    {
        string dirTrad = DirTradEnArch();
        if (!Directory.Exists(dirTrad)) return;

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in FileSchedeArch())
        {
            var s = JsonSerializer.Deserialize<SchedaArch>(
                File.ReadAllText(file), StorageService.OpzioniLettura);
            if (s != null && !string.IsNullOrWhiteSpace(s.Id))
                ids.Add(s.Id);
        }

        var orfane = new List<string>();
        foreach (var file in Directory.GetFiles(dirTrad, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            string id = Path.GetFileNameWithoutExtension(file);
            if (!ids.Contains(id))
                orfane.Add($"{id}.json");
        }

        Assert.Empty(orfane);
    }
}
