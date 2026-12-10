using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Wsa.Quiz.Core.Models.Laboratorio;
using Wsa.Quiz.Core.Services;
using Wsa.Quiz.Core.Services.Git;

namespace Wsa.Quiz.Core.Tests;

/// <summary>
/// Verifica il motore file-based del Laboratorio (<c>generazione-laboratorio/motore-laboratorio.cs</c>):
/// esecuzione e controllo delle schede incluse via <c>--verifica</c>, rifiuto delle schede rotte,
/// scrittura dentro e fuori dal repository e gestione degli errori senza eccezioni non gestite.
/// Tutti i test che lanciano il motore stanno in questa sola classe per evitare che xUnit
/// esegua due <c>dotnet run</c> dello stesso file in parallelo.
/// </summary>
public class MotoreLaboratorioTests
{
    private static readonly TimeSpan TimeoutMotore = TimeSpan.FromMinutes(10);

    internal static (int Exit, string Output) LanciaMotore(params string[] argomenti) =>
        LanciaMotoreIn(LaboratorioCoerenzaTests.Radice(), argomenti);

    private static (int Exit, string Output) LanciaMotoreIn(string workingDirectory, params string[] argomenti)
    {
        string percorsoMotore = Path.Combine(
            LaboratorioCoerenzaTests.Radice(),
            "generazione-laboratorio",
            "motore-laboratorio.cs");

        var psi = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        psi.ArgumentList.Add("run");
        psi.ArgumentList.Add(percorsoMotore);
        psi.ArgumentList.Add("--");
        foreach (string argomento in argomenti)
            psi.ArgumentList.Add(argomento);

        using var processo = Process.Start(psi)
            ?? throw new InvalidOperationException("Impossibile avviare `dotnet run` per il motore del Laboratorio.");

        Task<string> stdoutTask = processo.StandardOutput.ReadToEndAsync();
        Task<string> stderrTask = processo.StandardError.ReadToEndAsync();

        if (!processo.WaitForExit((int)TimeoutMotore.TotalMilliseconds))
        {
            try { processo.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException($"Timeout ({TimeoutMotore.TotalMinutes} minuti) durante l'esecuzione del motore.");
        }

        Task.WaitAll(stdoutTask, stderrTask);
        string stdout = stdoutTask.Result;
        string stderr = stderrTask.Result;
        string output = string.IsNullOrEmpty(stderr) ? stdout : $"{stdout}\n{stderr}";
        return (processo.ExitCode, output);
    }

    [Fact]
    public void Verifica_SchedeIncluse_TutteOk()
    {
        string dirLab = Path.Combine(LaboratorioCoerenzaTests.Radice(), "laboratorio");
        string[] file = Directory.GetFiles(dirLab, "*.json", SearchOption.AllDirectories)
            .Where(p =>
            {
                string rel = Path.GetRelativePath(dirLab, p).Replace('\\', '/');
                return !rel.StartsWith($"{ArchitetturaService.IdTema}/", StringComparison.Ordinal) &&
                       !rel.StartsWith($"{GitLabService.IdTema}/", StringComparison.Ordinal);
            })
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();
        Assert.NotEmpty(file);

        var (exit, output) = LanciaMotore(["--verifica", .. file]);
        Assert.True(exit == 0, output);

        foreach (string f in file)
            Assert.Contains($"OK {Path.GetFileName(f)}", output);
    }

    [Fact]
    public void SchedeRotte_RifiutateDaValidatoreEMotore()
    {
        string dirRotte = Path.Combine(
            LaboratorioCoerenzaTests.Radice(),
            "wsa.quiz.core.tests",
            "Dati",
            "SchedeRotte");
        string[] file = Directory.GetFiles(dirRotte, "*.json")
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(6, file.Length);

        foreach (string f in file)
        {
            string json = File.ReadAllText(f);
            var (scheda, errori) = ValidatoreImportSchede.Valida(json, []);
            Assert.Null(scheda);
            Assert.NotEmpty(errori);
        }

        var (exit, output) = LanciaMotore(["--verifica", .. file]);
        Assert.Equal(1, exit);

        foreach (string f in file)
            Assert.Contains($"ERRORE {Path.GetFileName(f)}", output);
    }

    [Fact]
    public void Motore_FuoriRepo_ScriveAccantoAllaBozza()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"quaestio-motore-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string sorgente = Path.Combine(LaboratorioCoerenzaTests.Radice(), "laboratorio", "py", "merge-intervalli.json");
            string bozza = Path.Combine(tempDir, "bozza.json");
            File.Copy(sorgente, bozza);

            var (exit, output) = LanciaMotoreIn(tempDir, "bozza.json", "py", "--write");
            Assert.True(exit == 0, output);

            string destinazione = Path.Combine(tempDir, "merge-intervalli.json");
            Assert.True(File.Exists(destinazione), output);

            var (scheda, errori) = ValidatoreImportSchede.Valida(File.ReadAllText(destinazione), []);
            Assert.Empty(errori);
            Assert.NotNull(scheda);
            Assert.Equal("py", scheda.Linguaggio);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Motore_Cpp_ScriveSchedaCompilata()
    {
        // xUnit 2.9.3 non ha Assert.Skip: senza g++ il test esce subito (passa senza verificare nulla).
        try
        {
            var psiGpp = new ProcessStartInfo("g++", "--version")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var gpp = Process.Start(psiGpp);
            if (gpp == null) return;
            gpp.StandardOutput.ReadToEnd();
            gpp.StandardError.ReadToEnd();
            gpp.WaitForExit();
            if (gpp.ExitCode != 0) return; // es. lo shim di macOS senza strumenti di Xcode
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return;
        }

        string tempDir = Path.Combine(Path.GetTempPath(), $"quaestio-motore-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string sorgente = Path.Combine(
                LaboratorioCoerenzaTests.Radice(), "wsa.quiz.core.tests", "Dati", "SchedeCpp", "somma-positivi.json");
            string bozza = Path.Combine(tempDir, "bozza.json");
            File.Copy(sorgente, bozza);

            var (exit, output) = LanciaMotoreIn(tempDir, "bozza.json", "cpp", "--write");
            Assert.True(exit == 0, output);

            string destinazione = Path.Combine(tempDir, "somma-positivi.json");
            Assert.True(File.Exists(destinazione), output);

            var scritta = JsonSerializer.Deserialize<SchedaLab>(File.ReadAllText(destinazione), StorageService.OpzioniLettura)
                ?? throw new InvalidOperationException("Impossibile leggere la scheda scritta");
            Assert.Equal("cpp", scritta.Linguaggio);
            Assert.Contains(scritta.Varianti, v => v.Output.Contains("!out_of_range"));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Motore_FuoriRepo_NonSovrascriveLaBozza()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"quaestio-motore-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string sorgente = Path.Combine(LaboratorioCoerenzaTests.Radice(), "laboratorio", "py", "merge-intervalli.json");
            string bozza = Path.Combine(tempDir, "merge-intervalli.json");
            File.Copy(sorgente, bozza);
            string contenutoIniziale = File.ReadAllText(bozza);

            var (exit, output) = LanciaMotoreIn(tempDir, "merge-intervalli.json", "py", "--write");
            Assert.Equal(1, exit);
            Assert.Contains("ERRORE", output);
            Assert.Equal(contenutoIniziale, File.ReadAllText(bozza));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void Motore_RigaFuoriRange_ErroreNonCrash()
    {
        string percorso = Path.Combine(
            LaboratorioCoerenzaTests.Radice(),
            "wsa.quiz.core.tests",
            "Dati",
            "SchedeRotte",
            "riga-fuori-range.json");

        var (exit, output) = LanciaMotore(percorso, "cs");
        Assert.Equal(1, exit);
        Assert.Contains("ERRORE", output);
        Assert.DoesNotContain("Unhandled exception", output, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Motore_BozzaSenzaCampiCalcolati_Scrive()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"quaestio-motore-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string sorgente = Path.Combine(LaboratorioCoerenzaTests.Radice(), "laboratorio", "py", "merge-intervalli.json");
            string jsonOriginale = File.ReadAllText(sorgente);
            var originale = JsonSerializer.Deserialize<SchedaLab>(jsonOriginale, StorageService.OpzioniLettura)
                ?? throw new InvalidOperationException("Impossibile leggere merge-intervalli.json");

            var nodo = JsonNode.Parse(jsonOriginale)!.AsObject();
            nodo.Remove("linguaggio");
            foreach (var vNode in nodo["varianti"]!.AsArray())
            {
                var vObj = vNode!.AsObject();
                vObj.Remove("output");
                foreach (var iNode in vObj["input"]!.AsArray())
                {
                    var iObj = iNode!.AsObject();
                    iObj.Remove("atteso");
                    iObj.Remove("effettivo");
                }
            }

            string bozza = Path.Combine(tempDir, "bozza.json");
            File.WriteAllText(bozza, nodo.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

            var (exit, output) = LanciaMotoreIn(tempDir, "bozza.json", "py", "--write");
            Assert.True(exit == 0, output);

            string destinazione = Path.Combine(tempDir, "merge-intervalli.json");
            Assert.True(File.Exists(destinazione), output);

            var (scritta, errori) = ValidatoreImportSchede.Valida(File.ReadAllText(destinazione), []);
            Assert.Empty(errori);
            Assert.NotNull(scritta);
            Assert.Equal("py", scritta.Linguaggio);
            Assert.Equal(originale.Varianti.Count, scritta.Varianti.Count);

            for (int vIdx = 0; vIdx < originale.Varianti.Count; vIdx++)
            {
                Assert.Equal(originale.Varianti[vIdx].Output, scritta.Varianti[vIdx].Output);
                for (int iIdx = 0; iIdx < originale.Varianti[vIdx].Input.Count; iIdx++)
                {
                    Assert.Equal(originale.Varianti[vIdx].Input[iIdx].Atteso, scritta.Varianti[vIdx].Input[iIdx].Atteso);
                    Assert.Equal(originale.Varianti[vIdx].Input[iIdx].Effettivo, scritta.Varianti[vIdx].Input[iIdx].Effettivo);
                }
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }
}
