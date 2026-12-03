using Wsa.Quiz.Core.Services.Git;

namespace Wsa.Quiz.Core.Tests.Git;

public class ParserComandiGitTests
{
    [Fact]
    public void Parser_InputSporco_VirgoletteAperte_Errore()
    {
        var cmd = ParserComandiGit.Analizza("git commit -m \"messaggio senza chiusura", out var errore);

        Assert.Null(cmd);
        Assert.False(string.IsNullOrWhiteSpace(errore));
    }

    [Fact]
    public void Parser_InputSporco_SpaziEMaiuscole()
    {
        var cmd = ParserComandiGit.Analizza("   Git    STATUS   ", out var errore);

        Assert.NotNull(cmd);
        Assert.Null(errore);
        Assert.Equal("status", cmd.Verbo);
        Assert.Equal("status", cmd.Forma);
        Assert.Empty(cmd.Opzioni);
        Assert.Empty(cmd.Argomenti);
        Assert.False(cmd.EComandoFinto);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t  ")]
    public void Parser_ComandoVuoto_Errore(string? riga)
    {
        var cmd = ParserComandiGit.Analizza(riga, out var errore);

        Assert.Null(cmd);
        Assert.False(string.IsNullOrWhiteSpace(errore));
    }

    [Fact]
    public void Parser_Forma_CommitM()
    {
        var cmd = ParserComandiGit.Analizza("git commit -m \"Primo commit\"", out var errore);

        Assert.NotNull(cmd);
        Assert.Null(errore);
        Assert.Equal("commit", cmd.Verbo);
        Assert.Equal("commit -m", cmd.Forma);
        Assert.Equal(new[] { "-m" }, cmd.Opzioni);
        Assert.Equal(new[] { "Primo commit" }, cmd.Argomenti);
    }

    [Fact]
    public void Parser_SenzaPrefissoGit_Errore()
    {
        var cmd = ParserComandiGit.Analizza("status", out var errore);

        Assert.Null(cmd);
        Assert.False(string.IsNullOrWhiteSpace(errore));
    }

    [Theory]
    [InlineData("git")]
    [InlineData("git --version")]
    public void Parser_SoloGitSenzaVerbo_Errore(string riga)
    {
        var cmd = ParserComandiGit.Analizza(riga, out var errore);

        Assert.Null(cmd);
        Assert.False(string.IsNullOrWhiteSpace(errore));
    }

    [Fact]
    public void Parser_ComandoFintoConGit_Errore()
    {
        var cmd = ParserComandiGit.Analizza("git crea menu.txt", out var errore);

        Assert.Null(cmd);
        Assert.False(string.IsNullOrWhiteSpace(errore));
    }

    [Fact]
    public void Parser_ComandiFinti_CreaModificaElimina()
    {
        var crea = ParserComandiGit.Analizza("  Crea   menu.txt   \"riga 1|riga 2\" ", out var errCrea);
        Assert.NotNull(crea);
        Assert.Null(errCrea);
        Assert.True(crea.EComandoFinto);
        Assert.Equal("crea", crea.Verbo);
        Assert.Equal("crea", crea.Forma);
        Assert.Equal(new[] { "menu.txt", "riga 1|riga 2" }, crea.Argomenti);

        var modifica = ParserComandiGit.Analizza("modifica menu.txt 2 \"Prezzo: 14 €\"");
        Assert.NotNull(modifica);
        Assert.True(modifica.EComandoFinto);
        Assert.Equal("modifica", modifica.Forma);
        Assert.Equal(new[] { "menu.txt", "2", "Prezzo: 14 €" }, modifica.Argomenti);

        var elimina = ParserComandiGit.Analizza("ELIMINA menu.txt");
        Assert.NotNull(elimina);
        Assert.True(elimina.EComandoFinto);
        Assert.Equal("elimina", elimina.Forma);
        Assert.Equal(new[] { "menu.txt" }, elimina.Argomenti);
    }

    [Fact]
    public void Parser_CommitConMessaggioVuoto_ConservaArgomentoVuoto()
    {
        var cmd = ParserComandiGit.Analizza("git commit -m \"\"", out var errore);

        Assert.NotNull(cmd);
        Assert.Null(errore);
        Assert.Equal("commit -m", cmd.Forma);
        Assert.Equal(new[] { string.Empty }, cmd.Argomenti);
    }

    [Fact]
    public void Parser_CommitConMessaggioCheIniziaConTrattino_TrattatoComeArgomento()
    {
        var cmd = ParserComandiGit.Analizza("git commit -m \"- nota\"", out var errore);

        Assert.NotNull(cmd);
        Assert.Null(errore);
        Assert.Equal(new[] { "-m" }, cmd.Opzioni);
        Assert.Equal(new[] { "- nota" }, cmd.Argomenti);
    }

    [Fact]
    public void Parser_OpzioniCaseSensitive_DistingueMinuscolaEMaiuscola()
    {
        var minuscola = ParserComandiGit.Analizza("git branch -d feature");
        var maiuscola = ParserComandiGit.Analizza("git branch -D feature");

        Assert.NotNull(minuscola);
        Assert.NotNull(maiuscola);
        Assert.Equal("branch -d", minuscola.Forma);
        Assert.Equal("branch -D", maiuscola.Forma);
    }

    [Theory]
    [InlineData("git switch feature", "switch")]
    [InlineData("git switch -c feature", "switch -c")]
    [InlineData("git switch --detach C2", "switch --detach")]
    [InlineData("git commit --amend -m \"fix\"", "commit --amend")]
    [InlineData("git commit", "commit")]
    [InlineData("git log --oneline --all", "log")]
    [InlineData("git diff --staged", "diff")]
    public void Parser_FormeComandi_CalcolateCorrettamente(string riga, string formaAttesa)
    {
        var cmd = ParserComandiGit.Analizza(riga);

        Assert.NotNull(cmd);
        Assert.Equal(formaAttesa, cmd.Forma);
    }
}
