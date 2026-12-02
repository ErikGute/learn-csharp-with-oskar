using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Kursappen;

/// <summary>
/// Bevakar elevens filer och kör om bygget och testerna för den övning som ändrats.
/// Resultatet skickas direkt till webbsidan (hot-reload) och till lärarpanelen.
/// </summary>
public sealed class Testkorare : IDisposable
{
    private static readonly string[] Ignorera = { "bin", "obj", "labb", "min-dashboard", ".git", ".vs", ".vscode", ".idea", "TestResults", "verktyg", ".github" };
    private static readonly string[] Bevakade = { ".cs", ".csproj", ".txt", ".md", ".json", ".sln", ".props", ".editorconfig" };

    private readonly string rot;
    private readonly string cache;
    private readonly Handelser handelser;
    private readonly object las = new();
    private readonly HashSet<string> vantandeOvningar = new();
    private readonly HashSet<string> vantandeFiler = new();
    private readonly SemaphoreSlim signal = new(0);
    private readonly Dictionary<string, List<Test>> resultat = new();
    private readonly Dictionary<string, List<string>> byggfel = new();
    private readonly Dictionary<string, List<(string Fil, int Rad, string Kod)>> varningar = new();
    private FileSystemWatcher? bevakare;
    private Timer? fordrojning;

    public Testkorare(string rot, Handelser handelser, Func<string> elevnamn)
    {
        this.rot = rot;
        this.handelser = handelser;
        Elevnamn = elevnamn;
        cache = Path.Combine(rot, "min-dashboard");
        Directory.CreateDirectory(cache);
        Ovningar = HittaOvningar();
        LasCache();
    }

    public Func<string> Elevnamn { get; }

    /// <summary>Övningsnummer → testprojekt, t.ex. "04" → ".../04-traning/Traning.Tests/Traning.Tests.csproj".</summary>
    public Dictionary<string, string> Ovningar { get; }

    public bool Kor { get; private set; }

    public string KorText { get; private set; } = "";

    public string Senast { get; private set; } = "";

    public List<(string Tid, int Godkanda, int Totalt)> Historik { get; } = new();

    /// <summary>Anropas efter varje färdig körning (används för att skicka till lärarpanelen).</summary>
    public event Action<object>? Klar;

    public void Starta()
    {
        bevakare = new FileSystemWatcher(rot)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName,
        };
        bevakare.Changed += (_, e) => Andrad(e.FullPath);
        bevakare.Created += (_, e) => Andrad(e.FullPath);
        bevakare.Deleted += (_, e) => Andrad(e.FullPath);
        bevakare.Renamed += (_, e) => Andrad(e.FullPath);
        bevakare.EnableRaisingEvents = true;

        // Första gången: bygg om allt från början så att alla kodtips kommer med.
        lock (las)
        {
            foreach (var nr in Ovningar.Keys)
            {
                vantandeOvningar.Add(nr);
            }
            vantandeFiler.Add("*");
        }
        _ = Task.Run(Arbeta);
        signal.Release();
    }

    /// <summary>Kör om alla övningar (knappen "Kör alla tester").</summary>
    public void KorAlla()
    {
        lock (las)
        {
            foreach (var nr in Ovningar.Keys)
            {
                vantandeOvningar.Add(nr);
            }
        }
        signal.Release();
    }

    private void Andrad(string sokvag)
    {
        var relativ = Path.GetRelativePath(rot, sokvag).Replace('\\', '/');
        var delar = relativ.Split('/');
        if (delar.Any(d => Ignorera.Contains(d)) || relativ.StartsWith(".."))
        {
            return;
        }
        var filnamn = delar[^1];
        if (!Bevakade.Any(filnamn.EndsWith) && filnamn != ".editorconfig")
        {
            return;
        }

        lock (las)
        {
            var nr = Regex.Match(delar[0], @"^(\d\d)-").Groups[1].Value;
            if (nr.Length > 0 && Ovningar.ContainsKey(nr))
            {
                vantandeOvningar.Add(nr);
            }
            else if (delar.Length == 1 && (filnamn.EndsWith(".props") || filnamn == ".editorconfig"))
            {
                foreach (var alla in Ovningar.Keys)
                {
                    vantandeOvningar.Add(alla);
                }
            }
            vantandeFiler.Add(relativ);
        }

        // Vänta tills eleven har slutat spara en stund innan testerna körs.
        fordrojning?.Dispose();
        fordrojning = new Timer(_ => signal.Release(), null, 1200, Timeout.Infinite);
    }

    private async Task Arbeta()
    {
        while (true)
        {
            await signal.WaitAsync();
            List<string> ovningar;
            HashSet<string> filer;
            lock (las)
            {
                ovningar = vantandeOvningar.OrderBy(n => n).ToList();
                filer = new HashSet<string>(vantandeFiler);
                vantandeOvningar.Clear();
                vantandeFiler.Clear();
            }
            if (ovningar.Count == 0)
            {
                continue;
            }

            var heltNytt = filer.Contains("*");
            Kor = true;
            foreach (var nr in ovningar)
            {
                KorText = $"Kör testerna för {nr} {Testresultat.Ovningsnamn.GetValueOrDefault(nr, "")}";
                handelser.Skicka("korning", new { kor = true, text = KorText });
                try
                {
                    await KorOvning(nr, heltNytt, filer);
                }
                catch (Exception fel)
                {
                    // Ett oväntat fel får inte stoppa appen. Visa det och fortsätt med nästa övning.
                    Console.WriteLine($"Fel när övning {nr} kördes: {fel.Message}");
                    byggfel[nr] = new() { $"Kursappen kunde inte köra testerna: {fel.Message}" };
                }
            }
            Kor = false;
            KorText = "";
            Senast = DateTime.Now.ToString("HH:mm:ss");

            var status = Status();
            if (status.Byggt)
            {
                Historik.Add((DateTime.Now.ToString("yyyy-MM-dd HH:mm"), status.Godkanda, status.Totalt));
                if (Historik.Count > 300)
                {
                    Historik.RemoveAt(0);
                }
            }
            SparaCache();
            var data = Status();
            handelser.Skicka("status", data);
            Klar?.Invoke(data);
        }
    }

    private async Task KorOvning(string nr, bool heltNytt, HashSet<string> andradeFiler)
    {
        var projekt = Ovningar[nr];
        var bygg = new List<string> { "build", projekt, "-nologo", "-v", "q" };
        if (heltNytt)
        {
            bygg.Add("--no-incremental");
        }

        var (kod, utdata) = await Dotnet(bygg.ToArray());
        if (kod != 0 && utdata.Contains("being used by another process"))
        {
            await Task.Delay(2000); // Visual Studio bygger samtidigt, försök igen
            (kod, utdata) = await Dotnet(bygg.ToArray());
        }

        UppdateraVarningar(nr, utdata, heltNytt, andradeFiler);

        if (kod != 0)
        {
            byggfel[nr] = utdata.Split('\n')
                .Where(r => r.Contains(": error "))
                .Select(r => r.Trim().Replace(rot + Path.DirectorySeparatorChar, "").Replace('\\', '/'))
                .Select(r => r.Contains(" [") ? r[..r.LastIndexOf(" [")] : r)
                .Distinct().Take(10).ToList();
            if (byggfel[nr].Count == 0)
            {
                byggfel[nr] = new() { "Bygget misslyckades. Bygg i Visual Studio (Ctrl+Shift+B) för att se felet." };
            }
            return;
        }

        byggfel.Remove(nr);
        Directory.CreateDirectory(Path.Combine(cache, "testresultat"));
        var trx = Path.Combine(cache, "testresultat", $"{nr}.trx");
        File.Delete(trx);
        await Dotnet("test", projekt, "--no-build", "-nologo", "--logger", $"trx;LogFileName={nr}.trx",
            "--results-directory", Path.Combine(cache, "testresultat"));
        if (File.Exists(trx))
        {
            resultat[nr] = Testresultat.LasFil(trx);
        }
    }

    private void UppdateraVarningar(string nr, string utdata, bool heltNytt, HashSet<string> andradeFiler)
    {
        var nya = Kodgranskning.Varningar(rot, utdata);
        var mapp = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(Ovningar[nr]))!) + "/";

        // Filer som har ändrats (eller allt i övningen första gången) får sina varningar ersatta.
        foreach (var fil in varningar.Keys.ToList())
        {
            if ((heltNytt && fil.StartsWith(mapp)) || andradeFiler.Contains(fil))
            {
                varningar.Remove(fil);
            }
        }
        foreach (var grupp in nya.GroupBy(v => v.Fil))
        {
            varningar[grupp.Key] = grupp.ToList();
        }
    }

    /// <summary>Allt som webbsidan och lärarpanelen behöver veta.</summary>
    public StatusData Status()
    {
        var tester = Testresultat.Sortera(resultat.Values.SelectMany(t => t));
        var ovningar = Ovningar.Keys.OrderBy(n => n).Select(nr =>
        {
            var lista = resultat.GetValueOrDefault(nr) ?? new List<Test>();
            return new OvningData(nr, Testresultat.Ovningsnamn.GetValueOrDefault(nr, $"Övning {nr}"),
                lista.Count(t => t.Ok), lista.Count, byggfel.GetValueOrDefault(nr) ?? new List<string>());
        }).Where(o => o.Totalt > 0 || o.Byggfel.Count > 0).ToList();

        var kodtips = Kodgranskning.Forklara(varningar.Values.SelectMany(v => v).Concat(Kodgranskning.EgnaKontroller(rot)));
        var nasta = tester.FirstOrDefault(t => !t.Ok);

        return new StatusData
        {
            Elev = Elevnamn(),
            Tid = Senast,
            Kor = Kor,
            KorText = KorText,
            Byggt = tester.Count > 0,
            Godkanda = tester.Count(t => t.Ok),
            Totalt = tester.Count,
            Nasta = nasta == null ? null : new { namn = nasta.Namn, meddelande = nasta.Meddelande },
            Ovningar = ovningar,
            Tester = tester.Select(t => new { namn = t.Namn, nr = t.Nr, ok = t.Ok, meddelande = t.Meddelande }).ToList<object>(),
            Historik = Historik.Select(h => new { tid = h.Tid, godkanda = h.Godkanda, totalt = h.Totalt }).ToList<object>(),
            Kodtips = kodtips.Select(k => new { fil = k.Fil, rad = k.Rad, kod = k.Kod, problem = k.Problem, losning = k.Losning }).ToList<object>(),
        };
    }

    private Dictionary<string, string> HittaOvningar()
    {
        var hittade = new Dictionary<string, string>();
        foreach (var mapp in Directory.EnumerateDirectories(rot))
        {
            var traff = Regex.Match(Path.GetFileName(mapp), @"^(\d\d)-");
            if (!traff.Success)
            {
                continue;
            }
            var projekt = Directory.EnumerateFiles(mapp, "*.Tests.csproj", SearchOption.AllDirectories)
                .FirstOrDefault(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));
            if (projekt != null)
            {
                hittade[traff.Groups[1].Value] = projekt;
            }
        }
        return hittade;
    }

    private async Task<(int Kod, string Utdata)> Dotnet(params string[] argument)
    {
        // För att kunna testa appen utan riktiga övningar: KURSAPPEN_DOTNET pekar ut ett eget kommando.
        var program = Environment.GetEnvironmentVariable("KURSAPPEN_DOTNET") ?? "dotnet";
        var start = new ProcessStartInfo(program)
        {
            WorkingDirectory = rot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in argument)
        {
            start.ArgumentList.Add(a);
        }
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";

        using var process = Process.Start(start)!;
        var ut = process.StandardOutput.ReadToEndAsync();
        var fel = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await ut + await fel);
    }

    // ---- Spara mellan körningar, så att sidan inte är tom när appen startar --------------------

    private sealed record Cache(Dictionary<string, List<Test>> Resultat, List<string[]> Historik);

    private string CacheFil => Path.Combine(cache, "kursappen-cache.json");

    private void SparaCache()
    {
        var data = new Cache(resultat, Historik.Select(h => new[] { h.Tid, h.Godkanda.ToString(), h.Totalt.ToString() }).ToList());
        File.WriteAllText(CacheFil, JsonSerializer.Serialize(data));
    }

    private void LasCache()
    {
        try
        {
            if (!File.Exists(CacheFil))
            {
                return;
            }
            var data = JsonSerializer.Deserialize<Cache>(File.ReadAllText(CacheFil));
            if (data == null)
            {
                return;
            }
            foreach (var (nr, lista) in data.Resultat)
            {
                resultat[nr] = lista;
            }
            Historik.AddRange(data.Historik.Select(h => (h[0], int.Parse(h[1]), int.Parse(h[2]))));
        }
        catch (Exception fel) when (fel is JsonException or IOException or FormatException)
        {
            // trasig cache: börja om
        }
    }

    public void Dispose()
    {
        bevakare?.Dispose();
        fordrojning?.Dispose();
    }
}

public sealed record OvningData(string Nr, string Namn, int Godkanda, int Totalt, List<string> Byggfel);

public sealed class StatusData
{
    public string Elev { get; init; } = "";
    public string Tid { get; init; } = "";
    public bool Kor { get; init; }
    public string KorText { get; init; } = "";
    public bool Byggt { get; init; }
    public int Godkanda { get; init; }
    public int Totalt { get; init; }
    public object? Nasta { get; init; }
    public List<OvningData> Ovningar { get; init; } = new();
    public List<object> Tester { get; init; } = new();
    public List<object> Historik { get; init; } = new();
    public List<object> Kodtips { get; init; } = new();
}
