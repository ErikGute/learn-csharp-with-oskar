using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Kursappen;

/// <summary>
/// Kopplar Kursappen till lärarpanelen i klassrummet:
///  - hittar lärarpanelen automatiskt i nätverket (eller använder en adress som eleven skrivit in)
///  - skickar elevens progression efter varje testkörning
///  - hämtar exit ticket-quiz som läraren startar, och skickar svaren
/// Allt går bara inom skolans nätverk.
/// </summary>
public sealed class Lararkoppling
{
    public const int UpptacktsPort = 5282;
    private const string Fraga = "LARARPANEL?";

    private readonly Installningar installningar;
    private readonly Handelser handelser;
    private readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(4) };
    private StatusData? senasteStatus;
    private string? senasteQuiz;

    public Lararkoppling(Installningar installningar, Handelser handelser)
    {
        this.installningar = installningar;
        this.handelser = handelser;
    }

    public string? Adress { get; private set; }

    public bool Ansluten { get; private set; }

    public JsonElement? Quiz { get; private set; }

    public object Lage => new
    {
        ansluten = Ansluten,
        adress = Adress,
        manuell = !string.IsNullOrWhiteSpace(installningar.Lararpanel),
        text = Ansluten ? $"Ansluten till lärarpanelen ({Adress})"
            : string.IsNullOrWhiteSpace(installningar.Lararpanel) ? "Söker efter lärarpanelen i nätverket…"
            : $"Kan inte nå lärarpanelen på {installningar.Lararpanel}",
    };

    public void Starta() => _ = Task.Run(Loop);

    /// <summary>Anropas efter varje testkörning.</summary>
    public void NyStatus(object status)
    {
        senasteStatus = status as StatusData;
        _ = SkickaProgression();
    }

    public void BytAdress()
    {
        Adress = null;
        Ansluten = false;
        handelser.Skicka("larare", Lage);
    }

    private async Task Loop()
    {
        var sedanProgression = DateTime.MinValue;
        while (true)
        {
            try
            {
                if (!Ansluten)
                {
                    Adress = string.IsNullOrWhiteSpace(installningar.Lararpanel)
                        ? await Upptack()
                        : installningar.Lararpanel.TrimEnd('/');
                    if (Adress != null && await Svarar(Adress))
                    {
                        Ansluten = true;
                        handelser.Skicka("larare", Lage);
                        await SkickaProgression();
                        sedanProgression = DateTime.Now;
                    }
                }

                if (Ansluten)
                {
                    await HamtaQuiz();
                    if (DateTime.Now - sedanProgression > TimeSpan.FromSeconds(30))
                    {
                        await SkickaProgression(); // talar om att eleven fortfarande är aktiv
                        sedanProgression = DateTime.Now;
                    }
                }
            }
            catch (Exception fel) when (fel is HttpRequestException or TaskCanceledException or SocketException)
            {
                if (Ansluten)
                {
                    Ansluten = false;
                    handelser.Skicka("larare", Lage);
                }
            }
            await Task.Delay(Ansluten ? 3000 : 5000);
        }
    }

    /// <summary>Skickar en fråga till hela nätverket. Lärarpanelen svarar med sin adress.</summary>
    private static async Task<string?> Upptack()
    {
        using var udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
        var fraga = Encoding.UTF8.GetBytes(Fraga);
        await udp.SendAsync(fraga, fraga.Length, new IPEndPoint(IPAddress.Broadcast, UpptacktsPort));
        await udp.SendAsync(fraga, fraga.Length, new IPEndPoint(IPAddress.Loopback, UpptacktsPort));

        using var vanta = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            var svar = await udp.ReceiveAsync(vanta.Token);
            var text = Encoding.UTF8.GetString(svar.Buffer);
            if (text.StartsWith("LARARPANEL "))
            {
                var port = text["LARARPANEL ".Length..].Trim();
                return $"http://{svar.RemoteEndPoint.Address}:{port}";
            }
        }
        catch (OperationCanceledException)
        {
            // ingen lärarpanel svarade
        }
        return null;
    }

    private async Task<bool> Svarar(string adress)
    {
        try
        {
            var svar = await http.GetAsync($"{adress}/api/hej");
            return svar.IsSuccessStatusCode;
        }
        catch (Exception fel) when (fel is HttpRequestException or TaskCanceledException or UriFormatException or InvalidOperationException)
        {
            return false;
        }
    }

    private async Task SkickaProgression()
    {
        if (!Ansluten || Adress == null || senasteStatus == null)
        {
            return;
        }
        var s = senasteStatus;
        await http.PostAsJsonAsync($"{Adress}/api/elev/progression", new
        {
            id = installningar.Id,
            namn = s.Elev,
            github = installningar.GithubNamn(installningar.Repo),
            felOrigin = installningar.Git(installningar.Repo).OriginFel,
            dator = Environment.MachineName,
            godkanda = s.Godkanda,
            totalt = s.Totalt,
            kodtips = s.Kodtips.Count,
            nasta = s.Nasta,
            ovningar = s.Ovningar.Where(o => o.Kord).Select(o => new
            {
                nr = o.Nr,
                namn = o.Namn,
                godkanda = o.Godkanda,
                totalt = o.Totalt,
                byggfel = o.Byggfel.Count > 0,
                provkord = o.Provkorning?.Tid,
            }),
        }, Handelser.Json);
    }

    private async Task HamtaQuiz()
    {
        var svar = await http.GetAsync($"{Adress}/api/quiz/aktiv?elev={Uri.EscapeDataString(installningar.Id)}");
        string nyckel;
        if (svar.StatusCode == HttpStatusCode.NoContent)
        {
            Quiz = null;
            nyckel = "";
        }
        else
        {
            var json = await svar.Content.ReadAsStringAsync();
            Quiz = JsonDocument.Parse(json).RootElement.Clone();
            nyckel = json;
        }
        if (nyckel != senasteQuiz)
        {
            senasteQuiz = nyckel;
            handelser.Skicka("quiz", (object?)Quiz ?? new { aktiv = false });
        }
    }

    public async Task<bool> SkickaSvar(JsonElement svar)
    {
        if (!Ansluten || Adress == null)
        {
            return false;
        }
        var data = new
        {
            elev = installningar.Id,
            namn = senasteStatus?.Elev ?? installningar.Namn ?? Environment.UserName,
            quiz = svar.GetProperty("quiz").GetString(),
            svar = svar.GetProperty("svar"),
        };
        var resultat = await http.PostAsJsonAsync($"{Adress}/api/quiz/svar", data, Handelser.Json);
        senasteQuiz = null; // hämta om, så att sidan visar att svaret är skickat
        return resultat.IsSuccessStatusCode;
    }
}
