using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Http;

/// <summary>
/// Servidor HTTP minimalista basado en <see cref="HttpListener"/> que
/// escucha en localhost y traduce cada POST en una solicitud al
/// <see cref="CommandDispatcher"/>. No expone interfaz pública: solo
/// recibe del proceso del servidor MCP corriendo en la misma máquina.
/// </summary>
public sealed class HttpServer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly int _port;
    private readonly CommandDispatcher _dispatcher;
    private readonly HttpListener _listener;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;

    public HttpServer(int port, CommandDispatcher dispatcher)
    {
        _port = port;
        _dispatcher = dispatcher;
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
    }

    public bool IsListening
    {
        get
        {
            try { return _listener.IsListening; }
            catch (ObjectDisposedException) { return false; }
            catch (HttpListenerException) { return false; }
        }
    }

    /// <summary>Arranca el listener y la hebra que acepta conexiones.</summary>
    public void Start()
    {
        _listener.Start();
        _cts = new CancellationTokenSource();
        _loopTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    /// <summary>Detiene el listener y espera a que termine la hebra de aceptación.</summary>
    public void Stop()
    {
        _cts?.Cancel();
        try { _listener.Stop(); } catch { /* ignorado al cerrar */ }
        try { _loopTask?.Wait(TimeSpan.FromSeconds(2)); } catch { /* ignorado al cerrar */ }
        _listener.Close();
    }

    /// <summary>Bucle principal: acepta una conexión a la vez y la procesa.</summary>
    private async Task AcceptLoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested && _listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (HttpListenerException) { break; }
            catch (ObjectDisposedException) { break; }

            _ = Task.Run(() => HandleRequestAsync(context), token);
        }
    }

    /// <summary>Procesa una sola petición HTTP: parsea, despacha al dispatcher y responde.</summary>
    private async Task HandleRequestAsync(HttpListenerContext context)
    {
        try
        {
            using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
            var body = await reader.ReadToEndAsync().ConfigureAwait(false);

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            var commandName = root.GetProperty("command").GetString()
                ?? throw new InvalidOperationException("Missing 'command' field.");
            var arguments = root.TryGetProperty("args", out var args) ? args.Clone() : default;

            var result = await _dispatcher.EnqueueAsync(commandName, arguments).ConfigureAwait(false);

            await WriteJsonAsync(context, 200, new { ok = true, result }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await WriteJsonAsync(context, 500, new { ok = false, error = ex.Message }).ConfigureAwait(false);
        }
    }

    /// <summary>Escribe una respuesta JSON con el código de estado indicado.</summary>
    private static async Task WriteJsonAsync(HttpListenerContext context, int statusCode, object payload)
    {
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        context.Response.OutputStream.Close();
    }
}
