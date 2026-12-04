using System.Text.Json;
using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Risorse;
using Wsa.Quiz.Core.Services;
using Wsa.Quiz.Core.Services.Git;

namespace Wsa.Quiz.Core.Tests.Git;

/// <summary>
/// Verifica la coerenza strutturale, la risolvibilità e le traduzioni dei livelli in <c>laboratorio/git/*.json</c>.
/// Quando la cartella o i file non esistono ancora, le Theory eseguono un segnaposto innocuo e passano senza errori.
/// </summary>
public class GitCoerenzaTests
{
    private static string DirGit() =>
        Path.Combine(LaboratorioCoerenzaTests.Radice(), "laboratorio", GitLabService.IdTema);

    private static string DirTradEnGit() =>
        Path.Combine(LaboratorioCoerenzaTests.Radice(), "traduzioni", "en", "laboratorio", GitLabService.IdTema);

    public static TheoryData<string> FileLivelli()
    {
        var data = new TheoryData<string>();
        string dir = DirGit();
        if (Directory.Exists(dir))
        {
            string root = LaboratorioCoerenzaTests.Radice();
            foreach (var file in Directory.GetFiles(dir, "*.json").OrderBy(p => p, StringComparer.Ordinal))
            {
                if (string.Equals(Path.GetFileName(file), "stage.json", StringComparison.OrdinalIgnoreCase))
                    continue;
                data.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
            }
        }

        // xUnit 2.9 fallisce su TheoryData vuota: segnaposto saltato finché laboratorio/git/ non contiene livelli.
        if (data.Count == 0)
            data.Add(string.Empty);

        return data;
    }

    private static LivelloGit CaricaLivello(string path) =>
        JsonSerializer.Deserialize<LivelloGit>(File.ReadAllText(path), StorageService.OpzioniLettura)
        ?? throw new InvalidOperationException($"Livello nullo in {path}");

    [Fact]
    public void StageJson_ValidoSePresente()
    {
        string path = Path.Combine(DirGit(), "stage.json");
        if (!File.Exists(path)) return;

        var fonte = new FileSystemFonteDati(LaboratorioCoerenzaTests.Radice());
        var stage = GitLabService.CaricaStage(fonte, Lingue.Base);
        Assert.NotEmpty(stage);

        var idVisti = new HashSet<string>(StringComparer.Ordinal);
        var ordiniVisti = new HashSet<int>();
        foreach (var s in stage)
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Id), "Stage con id vuoto");
            Assert.True(s.Ordine >= 1, $"Stage '{s.Id}': ordine non valido ({s.Ordine})");
            Assert.False(string.IsNullOrWhiteSpace(s.Nome), $"Stage '{s.Id}': nome vuoto");
            Assert.True(idVisti.Add(s.Id), $"Stage duplicato: '{s.Id}'");
            Assert.True(ordiniVisti.Add(s.Ordine), $"Ordine stage duplicato: {s.Ordine}");
        }

        string pathTradStage = Path.Combine(DirTradEnGit(), "stage.json");
        if (File.Exists(pathTradStage))
        {
            var stageEn = GitLabService.CaricaStage(fonte, "en");
            Assert.Equal(stage.Count, stageEn.Count);
            for (int i = 0; i < stage.Count; i++)
                Assert.NotEqual(stage[i].Nome, stageEn[i].Nome);
        }
    }

    [Fact]
    public void StageJson_DomandeCollegateEsistono()
    {
        if (!File.Exists(Path.Combine(DirGit(), "stage.json"))) return;

        string radice = LaboratorioCoerenzaTests.Radice();
        var stage = GitLabService.CaricaStage(new FileSystemFonteDati(radice), Lingue.Base);
        string cartellaUtente = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var storage = new StorageService(radice, cartellaUtente);
            var materia = storage.CaricaMaterie().Single(m => m.Id == "versioncontrol");
            var domande = storage.CaricaDomandeMateria(materia);
            var categorie = domande.Select(d => d.Categoria).ToHashSet(StringComparer.Ordinal);
            var ids = domande.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);

            foreach (var s in stage)
            {
                foreach (var c in s.Categorie)
                    Assert.True(categorie.Contains(c), $"Stage '{s.Id}': categoria inesistente '{c}'");
                foreach (var id in s.IdDomande)
                    Assert.True(ids.Contains(id), $"Stage '{s.Id}': id domanda inesistente '{id}'");
                int quante = domande.Count(d => s.Categorie.Contains(d.Categoria) || s.IdDomande.Contains(d.Id));
                Assert.True(quante >= 5, $"Stage '{s.Id}': solo {quante} domande collegate (servono almeno 5)");
            }
        }
        finally
        {
            Directory.Delete(cartellaUtente, true);
        }
    }

    [Fact]
    public void IdLivelli_Unici()
    {
        string dir = DirGit();
        if (!Directory.Exists(dir)) return;

        var files = Directory.GetFiles(dir, "*.json")
            .Where(f => !string.Equals(Path.GetFileName(f), "stage.json", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();
        if (files.Length == 0) return;

        var stageValidi = GitLabService.CaricaStage(new FileSystemFonteDati(LaboratorioCoerenzaTests.Radice()), Lingue.Base)
            .Select(s => s.Id)
            .ToHashSet(StringComparer.Ordinal);

        var idVisti = new HashSet<string>(StringComparer.Ordinal);
        var ordiniPerStage = new HashSet<(string Stage, int Ordine)>();
        var duplicati = new List<string>();

        foreach (var file in files)
        {
            var livello = CaricaLivello(file);
            Assert.False(string.IsNullOrWhiteSpace(livello.Id), $"{Path.GetFileName(file)}: id vuoto");
            if (!idVisti.Add(livello.Id))
                duplicati.Add(livello.Id);

            Assert.True(
                ordiniPerStage.Add((livello.Stage, livello.Ordine)),
                $"{Path.GetFileName(file)}: ordine duplicato ({livello.Stage}, {livello.Ordine})");

            if (stageValidi.Count > 0)
                Assert.Contains(livello.Stage, stageValidi);
        }

        Assert.Empty(duplicati);
    }

    [Theory]
    [MemberData(nameof(FileLivelli))]
    public void Livello_ECoerente(string percorsoRelativo)
    {
        if (string.IsNullOrEmpty(percorsoRelativo)) return;

        string path = Path.Combine(LaboratorioCoerenzaTests.Radice(), percorsoRelativo);
        var livello = CaricaLivello(path);
        var errori = GitLabService.Verifica(livello);
        Assert.True(errori.Count == 0, $"{percorsoRelativo}:\n{string.Join("\n", errori)}");
    }

    [Theory]
    [MemberData(nameof(FileLivelli))]
    public void Livello_HaTraduzioneEnAllineata(string percorsoRelativo)
    {
        if (string.IsNullOrEmpty(percorsoRelativo)) return;

        string path = Path.Combine(LaboratorioCoerenzaTests.Radice(), percorsoRelativo);
        var livello = CaricaLivello(path);

        string pathTrad = Path.Combine(DirTradEnGit(), $"{livello.Id}.json");
        Assert.True(File.Exists(pathTrad), $"Traduzione inglese mancante: traduzioni/en/laboratorio/git/{livello.Id}.json");

        var trad = JsonSerializer.Deserialize<TraduzioneLivelloGit>(
            File.ReadAllText(pathTrad), StorageService.OpzioniLettura);
        Assert.NotNull(trad);
        Assert.False(string.IsNullOrWhiteSpace(trad.Titolo), $"{livello.Id} (en): titolo vuoto");
        Assert.False(string.IsNullOrWhiteSpace(trad.Spiegazione), $"{livello.Id} (en): spiegazione vuota");

        if (trad.Condizioni != null)
        {
            Assert.Equal(livello.Condizioni.Count, trad.Condizioni.Count);
            for (int i = 0; i < trad.Condizioni.Count; i++)
                Assert.False(string.IsNullOrWhiteSpace(trad.Condizioni[i]), $"{livello.Id} (en): condizione #{i + 1} vuota");
        }
    }

    [Fact]
    public void TraduzioniEnGit_NessunFileSenzaLivello()
    {
        string dirTrad = DirTradEnGit();
        if (!Directory.Exists(dirTrad)) return;

        var ids = new HashSet<string>(StringComparer.Ordinal);
        string dir = DirGit();
        if (Directory.Exists(dir))
        {
            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                if (string.Equals(Path.GetFileName(file), "stage.json", StringComparison.OrdinalIgnoreCase))
                    continue;
                var l = JsonSerializer.Deserialize<LivelloGit>(File.ReadAllText(file), StorageService.OpzioniLettura);
                if (l != null && !string.IsNullOrWhiteSpace(l.Id))
                    ids.Add(l.Id);
            }
        }

        var orfane = new List<string>();
        foreach (var file in Directory.GetFiles(dirTrad, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            string nome = Path.GetFileName(file);
            if (string.Equals(nome, "stage.json", StringComparison.OrdinalIgnoreCase))
                continue;

            string id = Path.GetFileNameWithoutExtension(file);
            if (!ids.Contains(id))
                orfane.Add(nome);
        }

        Assert.Empty(orfane);
    }
}
