using System.Text.Json;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Services;
using Wsa.Quiz.Core.Services.Git;

namespace Wsa.Quiz.Core.Tests;

/// <summary>
/// Verifica la coerenza strutturale delle schede del Laboratorio in <c>laboratorio/*/*.json</c>.
/// </summary>
public class LaboratorioCoerenzaTests
{
    internal static string Radice()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Wsa.Quiz.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Wsa.Quiz.sln non trovato");
    }

    public static TheoryData<string> FileSchede()
    {
        var data = new TheoryData<string>();
        string dirLab = Path.Combine(Radice(), "laboratorio");
        if (!Directory.Exists(dirLab)) return data;

        string root = Radice();
        foreach (var file in Directory.GetFiles(dirLab, "*.json", SearchOption.AllDirectories)
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            string rel = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (rel.StartsWith($"laboratorio/{ArchitetturaService.IdTema}/", StringComparison.Ordinal) ||
                rel.StartsWith($"laboratorio/{GitLabService.IdTema}/", StringComparison.Ordinal))
                continue;
            data.Add(rel);
        }
        return data;
    }

    internal static SchedaLab CaricaScheda(string percorsoRelativo)
    {
        string path = Path.Combine(Radice(), percorsoRelativo);
        string json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<SchedaLab>(json, StorageService.OpzioniLettura)
               ?? throw new InvalidOperationException($"Scheda nulla in {percorsoRelativo}");
    }

    [Fact]
    public void IdSchede_UniciNelLinguaggio()
    {
        string dirLab = Path.Combine(Radice(), "laboratorio");
        Assert.True(Directory.Exists(dirLab), "Cartella laboratorio/ mancante.");

        var duplicati = new List<string>();
        foreach (var dirLing in Directory.GetDirectories(dirLab).OrderBy(d => d, StringComparer.Ordinal))
        {
            string ling = Path.GetFileName(dirLing);
            if (string.Equals(ling, ArchitetturaService.IdTema, StringComparison.Ordinal) ||
                string.Equals(ling, GitLabService.IdTema, StringComparison.Ordinal)) continue;
            var visti = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in Directory.GetFiles(dirLing, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            {
                var scheda = JsonSerializer.Deserialize<SchedaLab>(
                    File.ReadAllText(file), StorageService.OpzioniLettura);
                Assert.NotNull(scheda);
                Assert.False(string.IsNullOrWhiteSpace(scheda.Id), $"{ling}/{Path.GetFileName(file)}: id vuoto");
                if (!visti.Add(scheda.Id))
                    duplicati.Add($"{ling}/{scheda.Id}");
            }
        }

        Assert.Empty(duplicati);
    }

    [Theory]
    [MemberData(nameof(FileSchede))]
    public void Scheda_ECoerente(string percorsoRelativo)
    {
        string path = Path.Combine(Radice(), percorsoRelativo);
        string json = File.ReadAllText(path);
        string[] parti = percorsoRelativo.Split('/');
        string ling = parti[1];

        var (scheda, errori) = ValidatoreImportSchede.Valida(json, [], ling);
        Assert.True(errori.Count == 0, string.Join("\n", errori));
        Assert.NotNull(scheda);
    }

    [Theory]
    [MemberData(nameof(FileSchede))]
    public void Scheda_HaTraduzioneEnCoerente(string percorsoRelativo)
    {
        var scheda = CaricaScheda(percorsoRelativo);
        string[] parti = percorsoRelativo.Split('/');
        string ling = parti[1];

        string pathTrad = Path.Combine(Radice(), "traduzioni", "en", "laboratorio", ling, $"{scheda.Id}.json");
        Assert.True(File.Exists(pathTrad), $"Traduzione inglese mancante: traduzioni/en/laboratorio/{ling}/{scheda.Id}.json");

        var trad = JsonSerializer.Deserialize<TraduzioneScheda>(
            File.ReadAllText(pathTrad), StorageService.OpzioniLettura);
        Assert.NotNull(trad);
        Assert.False(string.IsNullOrWhiteSpace(trad.Titolo), $"{scheda.Id} (en): titolo vuoto");
        Assert.False(string.IsNullOrWhiteSpace(trad.Requisito), $"{scheda.Id} (en): requisito vuoto");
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
            Assert.NotNull(tv.Difetti);
            Assert.Equal(v.Difetti.Count, tv.Difetti.Count);

            for (int i = 0; i < v.Difetti.Count; i++)
            {
                var td = tv.Difetti[i];
                Assert.NotNull(td);
                Assert.False(string.IsNullOrWhiteSpace(td.Indizio), $"{scheda.Id} {v.Id} difetto {i + 1} (en): indizio vuoto");
                Assert.False(string.IsNullOrWhiteSpace(td.Spiegazione), $"{scheda.Id} {v.Id} difetto {i + 1} (en): spiegazione vuota");
            }
        }
    }

    [Fact]
    public void TraduzioniEnLab_NessunFileSenzaScheda()
    {
        string dirTradLab = Path.Combine(Radice(), "traduzioni", "en", "laboratorio");
        Assert.True(Directory.Exists(dirTradLab), "Cartella traduzioni/en/laboratorio/ mancante.");

        string dirLab = Path.Combine(Radice(), "laboratorio");
        var schedePerLing = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        if (Directory.Exists(dirLab))
        {
            foreach (var dirLing in Directory.GetDirectories(dirLab))
            {
                string ling = Path.GetFileName(dirLing);
                if (string.Equals(ling, ArchitetturaService.IdTema, StringComparison.Ordinal) ||
                    string.Equals(ling, GitLabService.IdTema, StringComparison.Ordinal)) continue;
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var file in Directory.GetFiles(dirLing, "*.json"))
                {
                    var s = JsonSerializer.Deserialize<SchedaLab>(
                        File.ReadAllText(file), StorageService.OpzioniLettura);
                    if (s != null && !string.IsNullOrWhiteSpace(s.Id))
                        ids.Add(s.Id);
                }
                schedePerLing[ling] = ids;
            }
        }

        var orfane = new List<string>();
        foreach (var dirLing in Directory.GetDirectories(dirTradLab).OrderBy(d => d, StringComparer.Ordinal))
        {
            string ling = Path.GetFileName(dirLing);
            if (string.Equals(ling, ArchitetturaService.IdTema, StringComparison.Ordinal) ||
                string.Equals(ling, GitLabService.IdTema, StringComparison.Ordinal)) continue;
            schedePerLing.TryGetValue(ling, out var ids);
            foreach (var file in Directory.GetFiles(dirLing, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                if (ids == null || !ids.Contains(id))
                    orfane.Add($"{ling}/{id}.json");
            }
        }

        Assert.Empty(orfane);
    }
}
