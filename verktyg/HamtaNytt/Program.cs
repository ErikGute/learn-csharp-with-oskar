// =========================================================================
//  Hämta nytt från läraren
//  Körs med hamta-nytt.cmd i repots rotmapp.
//
//   1. Sparar ditt arbete i en commit
//   2. Hämtar lärarens nya version (upstream/main) och slår ihop den med din
//   3. Löser konflikter automatiskt:
//        - DINA filer (din kod, Provkör, Main, svar.txt ...) behåller din version
//        - LÄRARENS filer (README, guider, tester, verktyg ...) får lärarens version
//   4. Pushar, så att läraren ser att du har det nya
// =========================================================================

using System.Diagnostics;
using System.Text.RegularExpressions;

Console.OutputEncoding = System.Text.Encoding.UTF8;
const string Lararen = "OskarRayFrayssinet";
const string LararensRepo = "https://github.com/OskarRayFrayssinet/learn-csharp-with-oskar.git";

var rot = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
var topp = Git(rot, "rev-parse --show-toplevel");
if (topp.Kod != 0)
{
    return Fel("Hittar inget git-repo här. Kör hamta-nytt.cmd i mappen learn-csharp-with-oskar.");
}
rot = topp.Ut.Trim();

Console.WriteLine();
Console.WriteLine("=== Hämtar nytt från läraren ===");

// --- Kontroller -----------------------------------------------------------
var origin = Git(rot, "remote get-url origin").Ut.Trim();
if (origin.Contains(Lararen, StringComparison.OrdinalIgnoreCase))
{
    return Fel("origin pekar på lärarens repo, inte på din fork. Läs raden om 403 under\n"
        + "  \"Om något strular\" i README.md, eller fråga läraren.");
}
if (Git(rot, "remote get-url upstream").Kod != 0)
{
    Steg("Kopplar lärarens repo (upstream)");
    Git(rot, $"remote add upstream {LararensRepo}");
}
if (Git(rot, "config user.email").Ut.Trim().Length == 0)
{
    return Fel("git vet inte vem du är. Gör steg 5 i README.md:\n"
        + "  git config --global user.name \"Förnamn Efternamn\"\n"
        + "  git config --global user.email \"din-epost@exempel.se\"");
}
var gitmapp = Path.Combine(rot, Git(rot, "rev-parse --git-dir").Ut.Trim());
if (Directory.Exists(Path.Combine(gitmapp, "rebase-merge")) || Directory.Exists(Path.Combine(gitmapp, "rebase-apply")))
{
    return Fel("Du är mitt i en rebase. Kör  git rebase --abort  och sedan hamta-nytt.cmd igen.");
}
var gren = Git(rot, "rev-parse --abbrev-ref HEAD").Ut.Trim();
if (gren != "main")
{
    return Fel($"Du står på grenen \"{gren}\". Byt till main först:\n  git switch main");
}

// --- 1. Spara ditt arbete ---------------------------------------------------
var pagaendeMerge = File.Exists(Path.Combine(gitmapp, "MERGE_HEAD"));
var slogIhop = pagaendeMerge;
if (pagaendeMerge)
{
    Steg("En merge pågår redan (du har försökt hämta förut). Den löses nu.");
}
else
{
    if (Git(rot, "status --porcelain").Ut.Trim().Length > 0)
    {
        Steg("Sparar ditt arbete i en commit");
        Git(rot, "add -A");
        Kor(rot, "commit -q -m \"Sparar mitt arbete innan jag hämtar nytt från läraren\"");
    }

    // --- 2. Hämta och slå ihop --------------------------------------------------
    Steg("Hämtar lärarens nya version");
    if (Kor(rot, "fetch upstream").Kod != 0)
    {
        return Fel("Kunde inte hämta från GitHub. Är datorn ansluten till internet?");
    }
    int.TryParse(Git(rot, "rev-list --count HEAD..upstream/main").Ut.Trim(), out var nytt);
    if (nytt == 0)
    {
        Steg("Du har redan allt nytt från läraren");
    }
    else
    {
        Steg($"Slår ihop {nytt} {(nytt == 1 ? "ändring" : "ändringar")} från läraren med ditt arbete");
        slogIhop = true;
        pagaendeMerge = Git(rot, "merge --no-edit upstream/main").Kod != 0;
    }
}

// --- 3. Lös konflikter ------------------------------------------------------
var dinaBehallna = new List<string>();
var lararensTagna = new List<string>();
if (pagaendeMerge)
{
    var konflikter = Rader(Git(rot, "-c core.quotepath=false diff --name-only --diff-filter=U").Ut);
    foreach (var fil in konflikter)
    {
        var din = ArDinFil(fil);
        var steg = Rader(Git(rot, $"ls-files -u -- \"{fil}\"").Ut)
            .Select(r => r.Split('\t')[0].Split(' ').Last())
            .ToHashSet();
        var onskad = din ? "2" : "3"; // 2 = din version, 3 = lärarens version
        if (din && steg.SetEquals(["1", "2", "3"]) && SlaIhopMedDinVersion(rot, fil))
        {
            // Bara raderna som krockar får din version. Lärarens övriga ändringar i filen kommer med.
            Git(rot, $"add -- \"{fil}\"");
        }
        else if (steg.Contains(onskad))
        {
            Git(rot, $"checkout {(din ? "--ours" : "--theirs")} -- \"{fil}\"");
            Git(rot, $"add -- \"{fil}\"");
        }
        else
        {
            Git(rot, $"rm -q -- \"{fil}\""); // den versionen hade tagit bort filen
        }
        (din ? dinaBehallna : lararensTagna).Add(fil);
    }
    if (Rader(Git(rot, "diff --name-only --diff-filter=U").Ut).Count > 0 || Git(rot, "commit -q --no-edit").Kod != 0)
    {
        return Fel("Det gick inte att lösa alla konflikter automatiskt. Visa läraren.\n"
            + "  Vill du backa till hur det var innan:  git merge --abort");
    }
    Steg("Konflikterna är lösta");
}

// --- 4. Pusha ---------------------------------------------------------------
Steg("Pushar till din fork");
var push = Kor(rot, "push -u origin main");
if (push.Kod != 0)
{
    return Fel("Pushen gick inte igenom. Ditt arbete och det nya från läraren finns sparat på datorn.\n"
        + "  Står det 403 eller Permission denied: se \"Om något strular\" i README.md.\n"
        + "  Står det rejected: du har pushat från en annan dator. Kör  git pull --no-rebase --no-edit  och sedan hamta-nytt.cmd igen.");
}

// --- Sammanfattning -----------------------------------------------------------
Console.WriteLine();
Console.ForegroundColor = ConsoleColor.Green;
Console.WriteLine("Klart! Du har lärarens senaste version, och allt är pushat.");
Console.ResetColor();
if (dinaBehallna.Count > 0)
{
    Console.WriteLine();
    Console.WriteLine("Både du och läraren hade ändrat de här filerna. Där ni ändrat samma rader behölls DIN version:");
    dinaBehallna.ForEach(f => Console.WriteLine("  " + f));
}
if (lararensTagna.Count > 0)
{
    Console.WriteLine();
    Console.WriteLine("De här filerna är lärarens. LÄRARENS nya version används:");
    lararensTagna.ForEach(f => Console.WriteLine("  " + f));
}
var andrat = slogIhop ? Git(rot, "diff --name-only HEAD@{1} HEAD").Ut : "";
if (andrat.Contains("verktyg/Kursappen/", StringComparison.Ordinal))
{
    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine("Kursappen har uppdaterats. Stäng Kursappen och dubbelklicka på installera.cmd.");
    Console.ResetColor();
}
return 0;

// ---------------------------------------------------------------------------

// Elevens filer: koden i övningarnas bibliotek, Provkör-programmen, Main, svar och egna projekt i 03.
// Allt annat (README, guider, tester, labbar, verktyg, solution) är lärarens.
static bool ArDinFil(string fil)
{
    fil = fil.Replace('\\', '/');
    if (fil.StartsWith("Main/", StringComparison.Ordinal)
        || fil.EndsWith("/svar.txt", StringComparison.Ordinal)
        || fil == "06-versionering/CHANGELOG.md"
        || Regex.IsMatch(fil, @"\.Provkor/Program\.cs$"))
    {
        return true;
    }
    if (Regex.IsMatch(fil, @"^03-filstruktur/(?!Verktyg/|Filstruktur\.Tests/|README\.md$)"))
    {
        return true; // HejApp, Kalkylator, RaknaApp och elevens egna solutions
    }
    var traff = Regex.Match(fil, @"^\d\d-[^/]+/([^/]+)/[^/]+\.cs$");
    return traff.Success
        && !traff.Groups[1].Value.EndsWith(".Tests", StringComparison.Ordinal)
        && traff.Groups[1].Value is not ("Konfliktlabb" or "Historiklabb" or "Verktyg");
}

// Slår ihop filen rad för rad. Där du och läraren har ändrat samma rader vinner din version.
static bool SlaIhopMedDinVersion(string rot, string fil)
{
    var temp = Git(rot, $"checkout-index --stage=all --temp -- \"{fil}\"");
    var filer = temp.Ut.Split('\t')[0].Trim().Split(' ');
    if (temp.Kod != 0 || filer.Length != 3 || filer.Contains("."))
    {
        return false;
    }
    try
    {
        // git merge-file --ours <din> <gemensam> <lärarens>: resultatet hamnar i <din>
        var ihop = Git(rot, $"merge-file --ours \"{filer[1]}\" \"{filer[0]}\" \"{filer[2]}\"");
        if (ihop.Kod < 0 || ihop.Kod >= 128)
        {
            return false;
        }
        File.Copy(Path.Combine(rot, filer[1]), Path.Combine(rot, fil), overwrite: true);
        return true;
    }
    finally
    {
        foreach (var t in filer)
        {
            File.Delete(Path.Combine(rot, t));
        }
    }
}

static void Steg(string text) => Console.WriteLine("→ " + text);

static int Fel(string text)
{
    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine("✗ " + text);
    Console.ResetColor();
    return 1;
}

static List<string> Rader(string text) =>
    text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(r => r.TrimEnd('\r')).Where(r => r.Length > 0).ToList();

// Kör git tyst. Ut är vanlig utdata, Fel är felmeddelanden (git skriver också varningar där).
static (int Kod, string Ut, string Fel) Git(string mapp, string argument)
{
    var start = new ProcessStartInfo("git", argument)
    {
        WorkingDirectory = mapp,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        StandardOutputEncoding = System.Text.Encoding.UTF8,
        StandardErrorEncoding = System.Text.Encoding.UTF8,
    };
    using var process = Process.Start(start)!;
    var ut = process.StandardOutput.ReadToEndAsync();
    var fel = process.StandardError.ReadToEndAsync();
    process.WaitForExit();
    return (process.ExitCode, ut.Result, fel.Result);
}

// Kör git och visar utdata för eleven.
static (int Kod, string Ut, string Fel) Kor(string mapp, string argument)
{
    var resultat = Git(mapp, argument);
    foreach (var rad in Rader(resultat.Ut + "\n" + resultat.Fel).Where(r => !r.StartsWith("warning: in the working copy", StringComparison.Ordinal)))
    {
        Console.WriteLine("    " + rad);
    }
    return resultat;
}
