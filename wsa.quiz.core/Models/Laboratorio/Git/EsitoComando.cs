namespace Wsa.Quiz.Core.Models.Laboratorio.Git;

/// <summary>
/// Esito dell'esecuzione di un comando nel repository simulato.
/// </summary>
public sealed record EsitoComando(bool Ok, string Messaggio, bool StatoCambiato);
