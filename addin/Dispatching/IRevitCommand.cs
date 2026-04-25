using System.Text.Json;
using Autodesk.Revit.UI;

namespace RevitMcp.AddIn.Dispatching;

/// <summary>
/// Contrato común para todos los comandos del bridge. Cada comando se
/// ejecuta en el hilo principal de Revit con acceso a <see cref="UIApplication"/>.
/// El resultado se serializa como JSON y se devuelve al servidor MCP.
/// </summary>
public interface IRevitCommand
{
    /// <summary>Identificador único usado por el cliente para invocar el comando.</summary>
    string Name { get; }

    /// <summary>
    /// Ejecuta la operación. Recibe la aplicación de Revit y los argumentos
    /// crudos en JSON. Debe lanzar excepción si los argumentos son inválidos
    /// o si la operación falla; el dispatcher la convertirá en respuesta de error.
    /// </summary>
    object? Execute(UIApplication application, JsonElement arguments);
}
