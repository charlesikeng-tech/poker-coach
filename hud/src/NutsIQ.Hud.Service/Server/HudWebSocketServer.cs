using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using NutsIQ.Hud.Service.Stats;
using NutsIQ.Hud.Service.Tables;

namespace NutsIQ.Hud.Service.Server;

/// <summary>
/// Minimal WebSocket server on localhost. Broadcasts table updates to all connected clients.
/// No authentication — the server only listens on loopback.
/// </summary>
public sealed class HudWebSocketServer : IDisposable
{
    private readonly HttpListener _listener;
    private readonly TableTracker _tracker;
    private readonly SessionTracker? _sessionTracker;
    private readonly HudLeakEngine? _leakEngine;
    private readonly Func<IReadOnlyList<SessionInfo>>? _loadSessions;
    private readonly ConcurrentDictionary<Guid, WebSocket> _clients = new();
    private readonly CancellationTokenSource _cts = new();
    private Task? _acceptLoop;

    public int Port { get; }

    public HudWebSocketServer(int port, TableTracker tracker, SessionTracker? sessionTracker = null,
        HudLeakEngine? leakEngine = null, Func<IReadOnlyList<SessionInfo>>? loadSessions = null)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        Port = port;
        _tracker = tracker;
        _sessionTracker = sessionTracker;
        _leakEngine = leakEngine;
        _loadSessions = loadSessions;
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://localhost:{port}/");
    }

    /// <summary>Starts accepting WebSocket connections.</summary>
    public void Start()
    {
        _listener.Start();
        _acceptLoop = AcceptLoopAsync(_cts.Token);
        _tracker.TableUpdated += OnTableUpdated;
        _tracker.HandComplete += OnHandComplete;
        if (_sessionTracker is not null)
            _sessionTracker.SessionUpdated += OnSessionUpdated;
        if (_leakEngine is not null)
        {
            _leakEngine.LeakAlertRaised += OnLeakAlert;
            _leakEngine.SessionRecapReady += OnSessionRecapReady;
        }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var context = await _listener.GetContextAsync().WaitAsync(ct);
                if (context.Request.IsWebSocketRequest)
                {
                    if (!IsAllowedOrigin(context.Request.Headers["Origin"]))
                    {
                        context.Response.StatusCode = 403;
                        context.Response.Close();
                        continue;
                    }

                    _ = HandleClientAsync(context, ct);
                }
                else if (context.Request.HttpMethod == "GET"
                         && context.Request.Url?.AbsolutePath == "/stats")
                {
                    HandleStatsDump(context);
                }
                else if (context.Request.HttpMethod == "GET"
                         && context.Request.Url?.AbsolutePath == "/sessions")
                {
                    HandleSessionsDump(context);
                }
                else
                {
                    context.Response.StatusCode = 400;
                    context.Response.Close();
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (HttpListenerException) when (ct.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task HandleClientAsync(HttpListenerContext httpContext, CancellationToken ct)
    {
        var wsContext = await httpContext.AcceptWebSocketAsync(null);
        var ws = wsContext.WebSocket;
        var id = Guid.NewGuid();
        _clients[id] = ws;

        try
        {
            // Send initial state.
            var tables = _tracker.ActiveTables;
            var snapshots = tables.Select(t =>
            {
                // Include all players (hero too) with their seat numbers.
                var stats = t.Seats
                    .Select(kv =>
                    {
                        var s = _tracker.GetPlayerStats(kv.Key);
                        return s is not null ? s with { SeatNumber = kv.Value } : null;
                    })
                    .Where(s => s is not null)
                    .Cast<PlayerStats>()
                    .ToList();
                return HudProtocol.ToSnapshot(t, stats);
            }).ToList();

            var init = HudProtocol.InitialState(_tracker.HeroName, snapshots, _sessionTracker?.CurrentSession);
            await SendAsync(ws, init, ct);

            // Keep connection alive, read client messages (ping/pong handled by the framework).
            var buffer = new byte[256];
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var result = await ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                    break;
            }
        }
        catch (WebSocketException) { }
        catch (OperationCanceledException) { }
        finally
        {
            _clients.TryRemove(id, out _);
            if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None); }
                catch { /* best effort */ }
            }

            ws.Dispose();
        }
    }

    private void OnTableUpdated(ActiveTable table, IReadOnlyList<PlayerStats> stats)
    {
        var message = HudProtocol.TableUpdate(table, stats);
        _ = BroadcastAsync(message);
    }

    private void OnSessionUpdated(SessionInfo session)
    {
        var message = HudProtocol.SessionUpdate(session);
        _ = BroadcastAsync(message);
    }

    private void OnLeakAlert(HudLeakAlert alert)
    {
        var message = HudProtocol.LeakAlert(alert);
        _ = BroadcastAsync(message);
    }

    private void OnHandComplete(HudHandSummary summary)
    {
        var message = HudProtocol.HandComplete(summary);
        _ = BroadcastAsync(message);
    }

    private void OnSessionRecapReady(SessionInfo session, IReadOnlyList<HudLeakAlert> leaks)
    {
        var message = HudProtocol.SessionEnd(session, leaks);
        _ = BroadcastAsync(message);
    }

    private async Task BroadcastAsync(string message)
    {
        var dead = new List<Guid>();
        foreach (var (id, ws) in _clients)
        {
            if (ws.State != WebSocketState.Open)
            {
                dead.Add(id);
                continue;
            }

            try
            {
                await SendAsync(ws, message, _cts.Token);
            }
            catch
            {
                dead.Add(id);
            }
        }

        foreach (var id in dead) _clients.TryRemove(id, out _);
    }

    /// <summary>Responds with all raw player stat counts as JSON (used by HUD→Backend sync).</summary>
    private void HandleStatsDump(HttpListenerContext context)
    {
        try
        {
            var snapshots = _tracker.GetAllSnapshots();
            var json = HudProtocol.StatsDump(snapshots);
            var bytes = Encoding.UTF8.GetBytes(json);
            context.Response.StatusCode = 200;
            context.Response.ContentType = "application/json";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[stats-dump] {ex.Message}");
            context.Response.StatusCode = 500;
        }
        finally
        {
            context.Response.Close();
        }
    }

    /// <summary>Responds with the last N completed sessions as JSON.</summary>
    private void HandleSessionsDump(HttpListenerContext context)
    {
        try
        {
            var sessions = _loadSessions?.Invoke() ?? [];
            var json = HudProtocol.SessionsDump(sessions);
            var bytes = Encoding.UTF8.GetBytes(json);
            context.Response.StatusCode = 200;
            context.Response.ContentType = "application/json";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[sessions-dump] {ex.Message}");
            context.Response.StatusCode = 500;
        }
        finally
        {
            context.Response.Close();
        }
    }

    /// <summary>
    /// Rejects cross-origin WebSocket connections from unknown sources.
    /// Browsers always send an Origin header on WebSocket upgrades; non-browser clients (Electron
    /// main process, curl, sidecar) typically don't. Allowed origins: absent/empty (non-browser),
    /// file:// (Electron renderer), nutsiq:// (deep link).
    /// </summary>
    private static bool IsAllowedOrigin(string? origin) =>
        string.IsNullOrEmpty(origin)
        || origin.StartsWith("file://", StringComparison.OrdinalIgnoreCase)
        || origin.StartsWith("nutsiq://", StringComparison.OrdinalIgnoreCase);

    private static Task SendAsync(WebSocket ws, string message, CancellationToken ct) =>
        ws.SendAsync(Encoding.UTF8.GetBytes(message), WebSocketMessageType.Text, true, ct);

    public void Dispose()
    {
        _tracker.TableUpdated -= OnTableUpdated;
        _tracker.HandComplete -= OnHandComplete;
        if (_sessionTracker is not null)
            _sessionTracker.SessionUpdated -= OnSessionUpdated;
        if (_leakEngine is not null)
        {
            _leakEngine.LeakAlertRaised -= OnLeakAlert;
            _leakEngine.SessionRecapReady -= OnSessionRecapReady;
        }
        _cts.Cancel();
        _listener.Stop();
        _acceptLoop?.GetAwaiter().GetResult();
        foreach (var ws in _clients.Values) ws.Dispose();
        _cts.Dispose();
    }
}
