using System.Collections.Concurrent;
using System.Text.Json;
using Autodesk.Revit.UI;

namespace RevitMcp.AddIn.Dispatching;

/// <summary>
/// Manejador de eventos externos de Revit. Cada vez que el servidor HTTP
/// recibe una solicitud, encola la operación y dispara
/// <see cref="ExternalEvent.Raise"/>; Revit eventualmente invoca
/// <see cref="Execute"/> en el hilo principal y aquí drenamos la cola.
///
/// Este patrón es obligatorio: cualquier llamada a la API de Revit fuera
/// del hilo principal lanza <c>InvalidOperationException</c>.
/// </summary>
public sealed class CommandDispatcher : IExternalEventHandler
{
    /// <summary>
    /// Activo mientras se ejecuta un comando MCP. El manejador de diálogos
    /// en App.cs lo usa para auto-aceptar cuadros de diálogo solo durante
    /// la ejecución de comandos de la IA, no en uso manual de Revit.
    /// </summary>
    internal static bool IsExecutingCommand = false;

    private readonly CommandRegistry _registry;
    private readonly ConcurrentQueue<PendingRequest> _queue = new();
    private ExternalEvent? _externalEvent;

    public CommandDispatcher(CommandRegistry registry)
    {
        _registry = registry;
    }

    /// <summary>
    /// Asocia el ExternalEvent creado externamente. Debe llamarse una sola vez,
    /// justo después de <see cref="ExternalEvent.Create"/>.
    /// </summary>
    public void AttachExternalEvent(ExternalEvent externalEvent)
    {
        _externalEvent = externalEvent;
    }

    /// <summary>
    /// Encola una solicitud y solicita a Revit que ejecute el evento externo.
    /// Devuelve un <see cref="Task"/> que se completa cuando el dispatcher
    /// procesa la solicitud en el hilo principal.
    /// </summary>
    public Task<object?> EnqueueAsync(string commandName, JsonElement arguments)
    {
        if (_externalEvent is null)
        {
            throw new InvalidOperationException("ExternalEvent not attached. Call AttachExternalEvent first.");
        }

        var request = new PendingRequest(commandName, arguments);
        _queue.Enqueue(request);
        _externalEvent.Raise();
        return request.Completion.Task;
    }

    /// <summary>
    /// Invocado por Revit en el hilo principal. Drena toda la cola en cada
    /// disparo del evento para no perder solicitudes que lleguen mientras
    /// se procesa otra. Activa <see cref="IsExecutingCommand"/> para que
    /// los diálogos modales de Revit se acepten automáticamente.
    /// </summary>
    public void Execute(UIApplication app)
    {
        while (_queue.TryDequeue(out var request))
        {
            IsExecutingCommand = true;
            try
            {
                var command = _registry.Resolve(request.CommandName)
                    ?? throw new InvalidOperationException($"Unknown command: {request.CommandName}");

                var result = command.Execute(app, request.Arguments);
                request.Completion.TrySetResult(result);

                // Registrar mutación para el sistema de captura automática
                Commands.ModelChangeTracker.RecordMutation(request.CommandName);
            }
            catch (Exception ex)
            {
                request.Completion.TrySetException(ex);
            }
            finally
            {
                IsExecutingCommand = false;
            }
        }
    }

    /// <summary>Nombre humano del handler, mostrado en logs de Revit.</summary>
    public string GetName() => "Revit MCP Dispatcher";
}
