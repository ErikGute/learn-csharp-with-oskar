// =========================================================================
//  KURSAPPEN – din dashboard för kursen
//
//  - Visar din progression och uppdateras av sig själv när du sparar (hot-reload)
//  - Uppslagsbok med sökfunktion
//  - Kopplar upp sig mot lärarpanelen i klassrummet (exit tickets)
//
//  Installera:  installera.cmd i repots rotmapp (ikon i Start-menyn och på skrivbordet)
//  Kör direkt:  dashboard.cmd
//
//  Val:  --repo <mapp>     var kursens repo ligger
//        --inte-oppna      öppna inte webbläsaren
//        uppslagsbok       skapa bara uppslagsbok.html i repots rotmapp
// =========================================================================

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Kursappen;

Console.OutputEncoding = Encoding.UTF8;
var installningar = Installningar.Las();
var rot = Installningar.HittaRepo(Argument("--repo"), installningar.Repo);
if (rot == null)
{
    Console.WriteLine("Hittade inte kursens repo (learn-csharp-with-oskar).");
    Console.WriteLine("Installera om appen med installera.cmd i repots rotmapp.");
    Console.ReadLine();
    return 1;
}
if (installningar.Repo != rot)
{
    installningar.Repo = rot;
    installningar.Spara();
}

var uppslag = File.ReadAllText(Path.Combine(rot, "verktyg", "uppslag.json"));

if (args.Contains("uppslagsbok"))
{
    var mall = LasResurs("uppslagsbok-mall.html");
    var data = JsonSerializer.Serialize(new { uppslag = JsonDocument.Parse(uppslag).RootElement, guideprefix = "", progression = (object?)null });
    File.WriteAllText(Path.Combine(rot, "uppslagsbok.html"), mall.Replace("/*DATA*/", data), new UTF8Encoding(false));
    Console.WriteLine("Skapade uppslagsbok.html");
    return 0;
}

// Installationsprogrammet kör "skriv-version" så att appen vet vilken källkod den byggdes från.
var versionsfil = Path.Combine(AppContext.BaseDirectory, "kalla.txt");
if (args.Contains("skriv-version"))
{
    File.WriteAllText(versionsfil, Kallversion(rot));
    return 0;
}

// Är appen redan igång? Öppna bara webbläsaren.
const int Port = 5281;
if (await RedanIgang(Port))
{
    OppnaWebblasare($"http://localhost:{Port}/");
    return 0;
}

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, PortLedig(Port) ? Port : 0));
var app = builder.Build();

var handelser = new Handelser();
var korare = new Testkorare(rot, handelser, () => installningar.VisningsNamn(rot));
var larare = new Lararkoppling(installningar, handelser);
korare.Klar += larare.NyStatus;

var index = LasResurs("index.html");
app.MapGet("/", () => Results.Content(index, "text/html; charset=utf-8"));
app.MapGet("/api/status", () => Results.Json(korare.Status(), Handelser.Json));
app.MapGet("/api/uppslag", () => Results.Content(uppslag, "application/json; charset=utf-8"));
app.MapGet("/api/larare", () => Results.Json(larare.Lage, Handelser.Json));
app.MapGet("/api/quiz", () => larare.Quiz is { } q ? Results.Json(q) : Results.Json(new { aktiv = false }));
app.MapGet("/api/installningar", () => Results.Json(new { namn = installningar.VisningsNamn(rot), lararpanel = installningar.Lararpanel ?? "" }));
app.MapGet("/api/handelser", handelser.Hantera);
app.MapGet("/api/git", () => Results.Json(installningar.Git(rot), Handelser.Json));
var push = new Pushbevakare(rot);
app.MapGet("/api/push", () => Results.Json(push.Status(), Handelser.Json));
app.MapGet("/api/version", () => Results.Json(new
{
    // Läraren har uppdaterat Kursappen och eleven har hämtat ändringarna, men inte installerat om.
    nyVersion = File.Exists(versionsfil) && File.ReadAllText(versionsfil).Trim() != Kallversion(rot),
}));

app.MapPost("/api/kor/{nr}", (string nr) =>
{
    korare.KorOvning(nr);
    return Results.Ok();
});

app.MapPost("/api/kor", () =>
{
    korare.KorAlla();
    return Results.Ok();
});

app.MapPost("/api/installningar", async (HttpRequest req) =>
{
    var data = await JsonDocument.ParseAsync(req.Body);
    var namn = data.RootElement.GetProperty("namn").GetString()?.Trim();
    var adress = data.RootElement.GetProperty("lararpanel").GetString()?.Trim();
    installningar.Namn = string.IsNullOrEmpty(namn) ? null : namn;
    if (!string.IsNullOrEmpty(adress) && !adress.StartsWith("http"))
    {
        adress = "http://" + (adress.Contains(':') ? adress : adress + ":5280");
    }
    installningar.Lararpanel = string.IsNullOrEmpty(adress) ? null : adress;
    installningar.Spara();
    larare.BytAdress();
    handelser.Skicka("status", korare.Status());
    return Results.Ok();
});

app.MapPost("/api/quiz/svar", async (HttpRequest req) =>
{
    var data = await JsonDocument.ParseAsync(req.Body);
    return await larare.SkickaSvar(data.RootElement) ? Results.Ok() : Results.StatusCode(503);
});

await app.StartAsync();
var adress = app.Urls.First().Replace("127.0.0.1", "localhost");
Console.WriteLine("KURSAPPEN");
Console.WriteLine($"Din dashboard: {adress}");
Console.WriteLine("Låt det här fönstret vara öppet. Stäng det för att avsluta appen.");

korare.Starta();
larare.Starta();
if (!args.Contains("--inte-oppna"))
{
    OppnaWebblasare(adress);
}
await app.WaitForShutdownAsync();
return 0;

// ---------------------------------------------------------------------------

string? Argument(string namn)
{
    var i = Array.IndexOf(args, namn);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

// Ett fingeravtryck av Kursappens källkod i repot (ändras när läraren uppdaterar appen).
static string Kallversion(string rot)
{
    var mapp = Path.Combine(rot, "verktyg", "Kursappen");
    var filer = Directory.EnumerateFiles(mapp, "*", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(mapp, f).Replace('\\', '/'))
        .Where(f => !f.StartsWith("bin/", StringComparison.Ordinal) && !f.StartsWith("obj/", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal);
    using var sha = System.Security.Cryptography.SHA256.Create();
    foreach (var fil in filer)
    {
        // radslut räknas inte, så att Windows och git inte ger olika svar
        var text = File.ReadAllText(Path.Combine(mapp, fil)).Replace("\r\n", "\n");
        var bytes = Encoding.UTF8.GetBytes(fil + "\n" + text + "\n");
        sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
    }
    sha.TransformFinalBlock([], 0, 0);
    return Convert.ToHexString(sha.Hash!)[..16];
}

static string LasResurs(string namn)
{
    using var strom = Assembly.GetExecutingAssembly().GetManifestResourceStream(namn)!;
    using var lasare = new StreamReader(strom, Encoding.UTF8);
    return lasare.ReadToEnd();
}

static bool PortLedig(int port)
{
    try
    {
        var lyssnare = new TcpListener(IPAddress.Loopback, port);
        lyssnare.Start();
        lyssnare.Stop();
        return true;
    }
    catch (SocketException)
    {
        return false;
    }
}

static async Task<bool> RedanIgang(int port)
{
    try
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(1) };
        var svar = await http.GetAsync($"http://localhost:{port}/api/status");
        return svar.IsSuccessStatusCode;
    }
    catch (Exception fel) when (fel is HttpRequestException or TaskCanceledException)
    {
        return false;
    }
}

static void OppnaWebblasare(string adress)
{
    try
    {
        Process.Start(new ProcessStartInfo(adress) { UseShellExecute = true });
    }
    catch (System.ComponentModel.Win32Exception)
    {
        Console.WriteLine($"Öppna {adress} i din webbläsare.");
    }
}
