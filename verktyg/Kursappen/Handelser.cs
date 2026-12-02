using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;

namespace Kursappen;

/// <summary>
/// Skickar händelser till webbsidan direkt när något ändras (Server-Sent Events).
/// Det är det som gör att sidan uppdateras av sig själv.
/// </summary>
public sealed class Handelser
{
    private readonly ConcurrentDictionary<Guid, Channel<string>> klienter = new();

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Skicka(string typ, object data)
    {
        var meddelande = $"event: {typ}\ndata: {JsonSerializer.Serialize(data, Json)}\n\n";
        foreach (var klient in klienter.Values)
        {
            klient.Writer.TryWrite(meddelande);
        }
    }

    public async Task Hantera(HttpContext http)
    {
        http.Response.Headers.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache";
        var id = Guid.NewGuid();
        var kanal = Channel.CreateUnbounded<string>();
        klienter[id] = kanal;
        var avbryt = http.RequestAborted;
        try
        {
            await http.Response.WriteAsync(": ansluten\n\n", avbryt);
            await http.Response.Body.FlushAsync(avbryt);
            while (!avbryt.IsCancellationRequested)
            {
                using var vanta = CancellationTokenSource.CreateLinkedTokenSource(avbryt);
                vanta.CancelAfter(TimeSpan.FromSeconds(20));
                try
                {
                    var meddelande = await kanal.Reader.ReadAsync(vanta.Token);
                    await http.Response.WriteAsync(meddelande, avbryt);
                }
                catch (OperationCanceledException) when (!avbryt.IsCancellationRequested)
                {
                    await http.Response.WriteAsync(": hej\n\n", avbryt); // håller anslutningen vid liv
                }
                await http.Response.Body.FlushAsync(avbryt);
            }
        }
        catch (OperationCanceledException)
        {
            // webbsidan stängdes
        }
        finally
        {
            klienter.TryRemove(id, out _);
        }
    }
}
