using Wsa.Quiz.Core.Models.Laboratorio.Git;
using Wsa.Quiz.Core.Services;
using Wsa.Quiz.Core.Services.Git;

namespace Wsa.Quiz.Core.Tests.Git;

public class GitLabServiceTests
{
    private static LivelloGit CreaLivelloValido(string id = "primo-commit", string stage = "1", int ordine = 1) =>
        new()
        {
            Id = id,
            Stage = stage,
            Ordine = ordine,
            Titolo = $"Titolo {id}",
            Spiegazione = "Spiegazione breve del livello.",
            Preparazione = ["crea README.md \"Ciao\""],
            ComandiAmmessi = ["status", "add", "commit -m"],
            Condizioni =
            [
                new CondizioneGit { Tipo = "CommitInStoria", Argomenti = ["main", "C1"] },
                new CondizioneGit { Tipo = "Pulito" }
            ],
            Soluzione = ["git add README.md", "git commit -m \"Primo commit\""],
            MostraZone = true
        };

    private static string CreaDirTemporanea()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"quaestio-git-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void Verifica_LivelloValido_NessunErrore()
    {
        var livello = CreaLivelloValido();
        var errori = GitLabService.Verifica(livello);
        Assert.Empty(errori);
    }

    [Fact]
    public void Verifica_LivelloGiaRisolto_Errore()
    {
        var livello = CreaLivelloValido();
        livello.Preparazione = ["crea README.md \"Ciao\"", "git add README.md", "git commit -m \"C1\""];

        var errori = GitLabService.Verifica(livello);
        Assert.NotEmpty(errori);
        Assert.Contains(errori, e => e.Contains("già vere", StringComparison.OrdinalIgnoreCase) ||
                                     e.Contains("already true", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Verifica_SoluzioneFuoriAmmessi_Errore()
    {
        var livello = CreaLivelloValido();
        livello.ComandiAmmessi = ["status", "add"]; // manca commit -m

        var errori = GitLabService.Verifica(livello);
        Assert.NotEmpty(errori);
        Assert.Contains(errori, e => e.Contains("comandiAmmessi", StringComparison.Ordinal));
    }

    [Fact]
    public void Verifica_PreparazioneFallisce_Errore()
    {
        var livello = CreaLivelloValido();
        livello.Preparazione = ["git commit -m \"Niente\""];

        var errori = GitLabService.Verifica(livello);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void Verifica_SoluzioneFallisceONonSoddisfaCondizioni_Errore()
    {
        var livello = CreaLivelloValido();
        livello.Soluzione = ["git add README.md"]; // manca il commit

        var errori = GitLabService.Verifica(livello);
        Assert.NotEmpty(errori);

        var livelloConErrore = CreaLivelloValido();
        livelloConErrore.Soluzione = ["git commit -m \"Senza add\""];
        Assert.NotEmpty(GitLabService.Verifica(livelloConErrore));
    }

    [Fact]
    public void Verifica_CondizioneNonValida_Errore()
    {
        var livello = CreaLivelloValido();
        livello.Condizioni.Add(new CondizioneGit { Tipo = "TipoSconosciuto", Argomenti = ["main"] });

        var errori = GitLabService.Verifica(livello);
        Assert.NotEmpty(errori);
    }

    [Fact]
    public void StatoIniziale_IgnoraComandiAmmessi()
    {
        var livello = CreaLivelloValido();
        livello.Preparazione =
        [
            "crea a.txt \"uno\"",
            "git add a.txt",
            "git commit -m \"Base\"",
            "git switch -c feature"
        ];
        // Nessuno dei comandi di preparazione è in ComandiAmmessi: StatoIniziale li esegue comunque.
        livello.ComandiAmmessi = ["status"];

        var repo = GitLabService.StatoIniziale(livello);

        Assert.Equal("feature", repo.HeadBranch);
        Assert.Equal("C1", repo.HeadCommit);
        Assert.Equal(new[] { "uno" }, repo.Lavoro["a.txt"]);
    }

    [Fact]
    public void Ammesso_ControllaFormaEsatta()
    {
        var livello = CreaLivelloValido();
        livello.ComandiAmmessi = ["switch", "branch -d", "commit -m", "modifica"];

        Assert.True(GitLabService.Ammesso(livello, "git switch feature"));
        Assert.False(GitLabService.Ammesso(livello, "git switch -c feature"));
        Assert.True(GitLabService.Ammesso(livello, "git branch -d feature"));
        Assert.False(GitLabService.Ammesso(livello, "git branch -D feature"));
        Assert.True(GitLabService.Ammesso(livello, "git commit -m \"msg\""));
        Assert.False(GitLabService.Ammesso(livello, "git commit --amend -m \"msg\""));
        Assert.True(GitLabService.Ammesso(livello, "modifica a.txt"));
        Assert.False(GitLabService.Ammesso(livello, "crea a.txt"));
        Assert.False(GitLabService.Ammesso(livello, "git commit -m \"aperta"));
        Assert.False(GitLabService.Ammesso(livello, ""));
    }

    [Fact]
    public void CaricaLivelli_SaltaFileRottoEStageJson()
    {
        string dir = CreaDirTemporanea();
        try
        {
            string dirGit = Path.Combine(dir, "laboratorio", "git");
            Directory.CreateDirectory(dirGit);

            File.WriteAllText(Path.Combine(dirGit, "stage.json"), """
                [
                  { "id": "1", "ordine": 1, "nome": "Zone e commit", "categorie": ["Git: comandi base"] }
                ]
                """);

            File.WriteAllText(Path.Combine(dirGit, "1-01-primo-commit.json"), """
                {
                  "id": "primo-commit",
                  "stage": "1",
                  "ordine": 1,
                  "titolo": "Primo commit",
                  "spiegazione": "Salva il primo snapshot.",
                  "preparazione": ["crea a.txt \"uno\""],
                  "comandiAmmessi": ["add", "commit -m"],
                  "condizioni": [{ "tipo": "CommitInStoria", "argomenti": ["main", "C1"] }],
                  "soluzione": ["git add a.txt", "git commit -m \"Init\""],
                  "mostraZone": true
                }
                """);

            File.WriteAllText(Path.Combine(dirGit, "1-02-rotto.json"), "{ json non valido");
            File.WriteAllText(Path.Combine(dirGit, "1-03-incoerente.json"), """
                {
                  "id": "incoerente",
                  "stage": "1",
                  "ordine": 3,
                  "titolo": "Incoerente",
                  "spiegazione": "Già risolto.",
                  "preparazione": [],
                  "comandiAmmessi": ["status"],
                  "condizioni": [{ "tipo": "SuBranch", "argomenti": ["main"] }],
                  "soluzione": ["git status"],
                  "mostraZone": false
                }
                """);

            var livelli = GitLabService.CaricaLivelli(new FileSystemFonteDati(dir));
            var unico = Assert.Single(livelli);
            Assert.Equal("primo-commit", unico.Id);
            Assert.True(unico.MostraZone);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CaricaLivelli_TraduzioneEn()
    {
        string dir = CreaDirTemporanea();
        try
        {
            string dirGit = Path.Combine(dir, "laboratorio", "git");
            string dirTrad = Path.Combine(dir, "traduzioni", "en", "laboratorio", "git");
            Directory.CreateDirectory(dirGit);
            Directory.CreateDirectory(dirTrad);

            File.WriteAllText(Path.Combine(dirGit, "1-01-primo-commit.json"), """
                {
                  "id": "primo-commit",
                  "stage": "1",
                  "ordine": 1,
                  "titolo": "Primo commit IT",
                  "spiegazione": "Spiegazione IT",
                  "preparazione": ["crea a.txt \"uno\""],
                  "comandiAmmessi": ["add", "commit -m"],
                  "condizioni": [
                    { "tipo": "CommitInStoria", "argomenti": ["main", "C1"] },
                    { "tipo": "Pulito" }
                  ],
                  "soluzione": ["git add a.txt", "git commit -m \"Init\""],
                  "mostraZone": true
                }
                """);

            File.WriteAllText(Path.Combine(dirTrad, "primo-commit.json"), """
                {
                  "titolo": "First commit EN",
                  "spiegazione": "Explanation EN",
                  "condizioni": ["Commit C1 is on main", "Working tree clean"]
                }
                """);

            var livelli = GitLabService.CaricaLivelli(new FileSystemFonteDati(dir), "en");
            var l = Assert.Single(livelli);

            Assert.Equal("First commit EN", l.Titolo);
            Assert.Equal("Explanation EN", l.Spiegazione);
            Assert.Equal("Commit C1 is on main", ValutatoreCondizioni.Testo(l.Condizioni[0]));
            Assert.Equal("Working tree clean", ValutatoreCondizioni.Testo(l.Condizioni[1]));
            Assert.Equal(["add", "commit -m"], l.ComandiAmmessi);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CaricaStage_OrdinaEApplicaTraduzioneEn()
    {
        string dir = CreaDirTemporanea();
        try
        {
            string dirGit = Path.Combine(dir, "laboratorio", "git");
            string dirTrad = Path.Combine(dir, "traduzioni", "en", "laboratorio", "git");
            Directory.CreateDirectory(dirGit);
            Directory.CreateDirectory(dirTrad);

            File.WriteAllText(Path.Combine(dirGit, "stage.json"), """
                [
                  { "id": "branch", "ordine": 2, "nome": "Branch e merge", "categorie": ["Branching e merging"] },
                  { "id": "zone", "ordine": 1, "nome": "Zone e commit", "categorie": ["Git: comandi base"], "idDomande": ["abc123"] }
                ]
                """);

            File.WriteAllText(Path.Combine(dirTrad, "stage.json"), """
                {
                  "zone": "Zones and commits",
                  "branch": "Branches and merges"
                }
                """);

            var fonte = new FileSystemFonteDati(dir);
            var it = GitLabService.CaricaStage(fonte);
            Assert.Equal(2, it.Count);
            Assert.Equal("zone", it[0].Id);
            Assert.Equal("Zone e commit", it[0].Nome);
            Assert.Equal(["abc123"], it[0].IdDomande);
            Assert.Equal("branch", it[1].Id);

            var en = GitLabService.CaricaStage(fonte, "en");
            Assert.Equal("Zones and commits", en[0].Nome);
            Assert.Equal("Branches and merges", en[1].Nome);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Sbloccato_PrimoLivello_SempreVero()
    {
        var stages = new List<StageGit>
        {
            new() { Id = "s1", Ordine = 1, Nome = "Stage 1" },
            new() { Id = "s2", Ordine = 2, Nome = "Stage 2" }
        };
        var l1 = CreaLivelloValido("l1", "s1", 1);
        var l2 = CreaLivelloValido("l2", "s1", 2);
        var tutti = new List<LivelloGit> { l1, l2 };

        Assert.True(GitLabService.Sbloccato(l1, new ProgressoGit(), tutti, stages));
        Assert.False(GitLabService.Sbloccato(l2, new ProgressoGit(), tutti, stages));
    }

    [Fact]
    public void Sbloccato_StageSuccessivo_SoloAStageCompleto()
    {
        var stages = new List<StageGit>
        {
            new() { Id = "s1", Ordine = 1, Nome = "Stage 1" },
            new() { Id = "s2", Ordine = 2, Nome = "Stage 2" }
        };
        var l1 = CreaLivelloValido("l1", "s1", 1);
        var l2 = CreaLivelloValido("l2", "s1", 2);
        var l3 = CreaLivelloValido("l3", "s2", 1);
        var l4 = CreaLivelloValido("l4", "s2", 2);
        var tutti = new List<LivelloGit> { l1, l2, l3, l4 };

        var progresso = new ProgressoGit();
        progresso.Registra("l1", 2, DateTime.UtcNow);

        Assert.True(GitLabService.Sbloccato(l1, progresso, tutti, stages));
        Assert.True(GitLabService.Sbloccato(l2, progresso, tutti, stages));
        Assert.False(GitLabService.Sbloccato(l3, progresso, tutti, stages));
        Assert.False(GitLabService.Sbloccato(l4, progresso, tutti, stages));

        progresso.Registra("l2", 3, DateTime.UtcNow);
        Assert.True(GitLabService.Sbloccato(l3, progresso, tutti, stages));
        Assert.False(GitLabService.Sbloccato(l4, progresso, tutti, stages));

        // Livello già completato resta sbloccato (rigiocabile)
        Assert.True(GitLabService.Sbloccato(l1, progresso, tutti, stages));
    }

    [Fact]
    public void ProgressoGit_Registra_NonPeggiora()
    {
        var p = new ProgressoGit();
        var t1 = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);
        var t2 = t1.AddMinutes(5);
        var t3 = t1.AddMinutes(10);

        p.Registra("primo-commit", 4, t1);
        Assert.Equal(4, p.Completati["primo-commit"].MiglioriComandi);
        Assert.Equal(t1, p.Completati["primo-commit"].Data);

        p.Registra("primo-commit", 6, t2);
        Assert.Equal(4, p.Completati["primo-commit"].MiglioriComandi);
        Assert.Equal(t1, p.Completati["primo-commit"].Data);

        p.Registra("primo-commit", 2, t3);
        Assert.Equal(2, p.Completati["primo-commit"].MiglioriComandi);
        Assert.Equal(t3, p.Completati["primo-commit"].Data);
    }
}
