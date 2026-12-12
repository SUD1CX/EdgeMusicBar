using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace EdgeMusicBar;

public class TrackState
{
    public string app { get; set; } = "";
    public bool open { get; set; }
    public string title { get; set; } = "";
    public string artist { get; set; } = "";
    public bool isPlaying { get; set; }
    public string shuffle { get; set; } = "off";
    public string repeat { get; set; } = "off";
    public double position { get; set; }
    public double duration { get; set; }
    public double volume { get; set; } = 1.0;
}

public class WebSocketHub : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly ConcurrentDictionary<Guid, (WebSocket Ws, SemaphoreSlim Lock)> _clients = new();
    private readonly CancellationTokenSource _cts = new();

    public event Action<Dictionary<string, TrackState?>>? StatesUpdated;

    public void Start()
    {
        if (!_listener.Prefixes.Contains("http://127.0.0.1:48234/"))
            _listener.Prefixes.Add("http://127.0.0.1:48234/");
        if (!_listener.IsListening)
            _listener.Start();
        Task.Run(AcceptLoop);
    }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var ctx = await _listener.GetContextAsync();
                if (ctx.Request.IsWebSocketRequest)
                {
                    var wsCtx = await ctx.AcceptWebSocketAsync(null);
                    var id = Guid.NewGuid();
                    _clients[id] = (wsCtx.WebSocket, new SemaphoreSlim(1, 1));
                    _ = Task.Run(() => ReceiveLoop(id, wsCtx.WebSocket));
                }
                else
                {
                    ctx.Response.StatusCode = 400;
                    ctx.Response.Close();
                }
            }
            catch when (_cts.IsCancellationRequested) { break; }
            catch { await Task.Delay(500); }
        }
    }

    private async Task ReceiveLoop(Guid id, WebSocket ws)
    {
        var buffer = new byte[16384];
        try
        {
            while (ws.State == WebSocketState.Open && !_cts.IsCancellationRequested)
            {
                using var ms = new System.IO.MemoryStream();
                WebSocketReceiveResult res;
                do
                {
                    res = await ws.ReceiveAsync(buffer, _cts.Token);
                    if (res.MessageType == WebSocketMessageType.Close) return;
                    ms.Write(buffer, 0, res.Count);
                } while (!res.EndOfMessage);

                HandleMessage(Encoding.UTF8.GetString(ms.ToArray()));
            }
        }
        catch { }
        finally
        {
            if (_clients.TryRemove(id, out var entry))
            {
                entry.Lock.Dispose();
                try { entry.Ws.Dispose(); } catch { }
            }
        }
    }

    private void HandleMessage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("type", out var t) || t.GetString() != "state") return;
            if (!doc.RootElement.TryGetProperty("apps", out var appsEl)) return;

            var dict = new Dictionary<string, TrackState?>();
            foreach (var name in new[] { "spotify", "ytmusic", "apple" })
            {
                if (appsEl.TryGetProperty(name, out var val) && val.ValueKind == JsonValueKind.Object)
                    dict[name] = JsonSerializer.Deserialize<TrackState>(val.GetRawText());
                else
                    dict[name] = null;
            }
            StatesUpdated?.Invoke(dict);
        }
        catch { }
    }

    public async Task SendCommandAsync(string app, string action, double? value = null)
    {
        var payload = value.HasValue
            ? JsonSerializer.Serialize(new { type = "command", app, action, value = value.Value })
            : JsonSerializer.Serialize(new { type = "command", app, action });

        var bytes = Encoding.UTF8.GetBytes(payload);
        foreach (var kv in _clients)
        {
            var (ws, sem) = kv.Value;
            if (ws.State != WebSocketState.Open) continue;
            try
            {
                await sem.WaitAsync(500);
                try { await ws.SendAsync(bytes, WebSocketMessageType.Text, true, _cts.Token); }
                finally { sem.Release(); }
            }
            catch { }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _listener.Stop(); } catch { }
        _cts.Dispose();
    }
}