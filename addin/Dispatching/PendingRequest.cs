using System.Text.Json;

namespace RevitMcp.AddIn.Dispatching;

/// <summary>
/// Representa una solicitud pendiente de ejecución en el hilo principal
/// de Revit. La hebra HTTP la encola y queda bloqueada en
/// <see cref="Completion"/> hasta que el dispatcher la resuelve.
/// </summary>
internal sealed class PendingRequest
{
    public PendingRequest(string commandName, JsonElement arguments)
    {
        CommandName = commandName;
        Arguments = arguments;
        Completion = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Nombre del comando solicitado.</summary>
    public string CommandName { get; }

    /// <summary>Argumentos crudos del comando, en JSON.</summary>
    public JsonElement Arguments { get; }

    /// <summary>Promise que la hebra HTTP espera para devolver la respuesta.</summary>
    public TaskCompletionSource<object?> Completion { get; }
}
