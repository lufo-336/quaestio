using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Services;

namespace Wsa.Quiz.Core.Tests.Git;

public sealed class ProgressoGitTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _datiDir;
    private readonly string _utenteDir;
    private readonly StorageService _storage;

    public ProgressoGitTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"quaestio-progresso-git-{Guid.NewGuid():N}");
        _datiDir = Path.Combine(_tempDir, "dati");
        _utenteDir = Path.Combine(_tempDir, "utente");
        Directory.CreateDirectory(_datiDir);
        Directory.CreateDirectory(_utenteDir);
        _storage = new StorageService(_datiDir, _utenteDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    [Fact]
    public void Progresso_FileAssente_Vuoto()
    {
        var progresso = _storage.CaricaProgressoGit();

        Assert.NotNull(progresso);
        Assert.NotNull(progresso.Completati);
        Assert.Empty(progresso.Completati);
    }

    [Fact]
    public void Progresso_FileRotto_Vuoto()
    {
        File.WriteAllText(Path.Combine(_utenteDir, "laboratorio_git.json"), "{ json non valido");

        var progresso = _storage.CaricaProgressoGit();

        Assert.NotNull(progresso);
        Assert.NotNull(progresso.Completati);
        Assert.Empty(progresso.Completati);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n  ")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"completati\": null}")]
    [InlineData("{\"completati\": {\"1-01-primo\": null, \"\": {\"miglioriComandi\": 1}}}")]
    public void Progresso_FileVuotoOInvalido_Vuoto(string contenuto)
    {
        File.WriteAllText(Path.Combine(_utenteDir, "laboratorio_git.json"), contenuto);

        var progresso = _storage.CaricaProgressoGit();

        Assert.NotNull(progresso);
        Assert.NotNull(progresso.Completati);
        Assert.Empty(progresso.Completati);
    }

    [Fact]
    public void Progresso_SalvaECarica()
    {
        var t1 = new DateTime(2026, 12, 4, 14, 0, 0, DateTimeKind.Utc);
        var t2 = t1.AddMinutes(12);

        var progresso = new ProgressoGit();
        progresso.Registra("primo-commit", 3, t1);
        progresso.Registra("staging-selettivo", 5, t2);

        _storage.SalvaProgressoGit(progresso);

        string percorsoAtteso = Path.Combine(_utenteDir, "laboratorio_git.json");
        Assert.True(File.Exists(percorsoAtteso));
        Assert.False(File.Exists(percorsoAtteso + ".tmp"));
        Assert.False(File.Exists(Path.Combine(_datiDir, "laboratorio_git.json")));

        var caricato = _storage.CaricaProgressoGit();
        Assert.Equal(2, caricato.Completati.Count);
        Assert.Equal(3, caricato.Completati["primo-commit"].MiglioriComandi);
        Assert.Equal(t1, caricato.Completati["primo-commit"].Data);
        Assert.Equal(5, caricato.Completati["staging-selettivo"].MiglioriComandi);
        Assert.Equal(t2, caricato.Completati["staging-selettivo"].Data);
    }

    [Fact]
    public void Progresso_RecordMigliore_NonPeggiora()
    {
        var t1 = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);
        var t2 = t1.AddMinutes(5);
        var t3 = t1.AddMinutes(10);

        var progresso = new ProgressoGit();
        progresso.Registra("primo-commit", 4, t1);
        progresso.Registra("primo-commit", 6, t2);
        progresso.Registra("primo-commit", 4, t2);

        Assert.Equal(4, progresso.Completati["primo-commit"].MiglioriComandi);
        Assert.Equal(t1, progresso.Completati["primo-commit"].Data);

        progresso.Registra("primo-commit", 2, t3);
        Assert.Equal(2, progresso.Completati["primo-commit"].MiglioriComandi);
        Assert.Equal(t3, progresso.Completati["primo-commit"].Data);

        // Input non validi ignorati
        progresso.Registra("", 1, t3);
        progresso.Registra("altro", -1, t3);
        Assert.Single(progresso.Completati);

        // Persistenza e ulteriore tentativo peggiorativo dopo ricaricamento
        _storage.SalvaProgressoGit(progresso);
        var ricaricato = _storage.CaricaProgressoGit();
        ricaricato.Registra("primo-commit", 5, t3.AddMinutes(5));
        Assert.Equal(2, ricaricato.Completati["primo-commit"].MiglioriComandi);
        Assert.Equal(t3, ricaricato.Completati["primo-commit"].Data);
    }
}
