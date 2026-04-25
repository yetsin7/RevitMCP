using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve la lista completa de parámetros de un elemento con su nombre,
/// tipo de almacenamiento y valor representado como string. Útil para que
/// la IA inspeccione propiedades antes de modificarlas.
/// </summary>
public sealed class GetElementParametersCommand : IRevitCommand
{
    public string Name => "get_element_parameters";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var element = doc.GetElement(elementId)
            ?? throw new InvalidOperationException($"Element {elementId.Value} not found.");

        var parameters = element.Parameters
            .Cast<Parameter>()
            .Where(p => p.Definition is not null)
            .Select(p => new
            {
                name = p.Definition.Name,
                storage_type = p.StorageType.ToString(),
                read_only = p.IsReadOnly,
                value = ParameterValueAsString(p)
            })
            .OrderBy(p => p.name)
            .ToList<object>();

        return new
        {
            element_id = elementId.Value,
            category = element.Category?.Name,
            element_type = element.GetType().Name,
            parameters_count = parameters.Count,
            parameters
        };
    }

    /// <summary>Convierte el valor de un parámetro a una representación textual segura.</summary>
    private static string ParameterValueAsString(Parameter p) => p.StorageType switch
    {
        StorageType.String => p.AsString() ?? string.Empty,
        StorageType.Integer => p.AsInteger().ToString(),
        StorageType.Double => p.AsDouble().ToString("R"),
        StorageType.ElementId => p.AsElementId().Value.ToString(),
        _ => p.AsValueString() ?? string.Empty
    };
}
