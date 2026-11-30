using Wsa.Quiz.Core.Services;
using Xunit;

namespace Wsa.Quiz.Core.Tests;

/// <summary>
/// Import da "Gestione contenuti": il campo <c>tipo</c> è obbligatorio,
/// altrimenti la domanda sparisce appena si spegne un filtro "Tipo di domande".
/// </summary>
public class ValidatoreImportTests
{
    private static string Json(string tipoJson) => $$"""
        [ { "categoria": "Prova", {{tipoJson}}
            "domanda": "Quanto fa 1+1?", "risposte": ["1", "2"],
            "rispostaCorretta": 1, "spiegazione": "Somma." } ]
        """;

    [Theory]
    [InlineData("\"tipo\": \"teoria\",")]
    [InlineData("\"tipo\": \"Codice\",")]
    public void TipoValido_Accettato(string tipo)
    {
        var (domande, errori) = ValidatoreImportDomande.Valida(Json(tipo));
        Assert.Empty(errori);
        Assert.Single(domande);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"tipo\": \"pratica\",")]
    public void TipoMancanteONonValido_Rifiutato(string tipo)
    {
        var (domande, errori) = ValidatoreImportDomande.Valida(Json(tipo));
        Assert.Empty(domande);
        Assert.Single(errori);
    }
}
