using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Asigna un valor a un parámetro de un elemento, identificado por nombre.
/// Detecta el tipo de almacenamiento del parámetro y convierte el valor
/// recibido al tipo correcto.
/// </summary>
public sealed class SetElementParameterCommand : IRevitCommand
{
    public string Name => "set_element_parameter";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var parameterName = arguments.GetProperty("parameter_name").GetString()
            ?? throw new ArgumentException("Argument 'parameter_name' is required.");
        var rawValue = arguments.GetProperty("value");

        var element = doc.GetElement(elementId)
            ?? throw new InvalidOperationException($"Element {elementId.Value} not found.");

        var parameter = element.LookupParameter(parameterName)
            ?? throw new InvalidOperationException($"Parameter '{parameterName}' not found on element {elementId.Value}.");

        if (parameter.IsReadOnly)
        {
            throw new InvalidOperationException($"Parameter '{parameterName}' is read-only.");
        }

        using (var tx = new Transaction(doc, $"MCP — Set {parameterName}"))
        {
            tx.Start();
            ApplyValue(parameter, rawValue);
            tx.Commit();
        }

        return new { status = "set", element_id = elementId.Value, parameter_name = parameterName };
    }

    /// <summary>Aplica el valor convirtiéndolo al tipo de almacenamiento del parámetro.</summary>
    private static void ApplyValue(Parameter parameter, JsonElement value)
    {
        switch (parameter.StorageType)
        {
            case StorageType.String:
                parameter.Set(value.GetString() ?? string.Empty);
                break;
            case StorageType.Integer:
                parameter.Set(value.ValueKind == JsonValueKind.True ? 1 : value.ValueKind == JsonValueKind.False ? 0 : value.GetInt32());
                break;
            case StorageType.Double:
                parameter.Set(value.GetDouble());
                break;
            case StorageType.ElementId:
                parameter.Set(new ElementId(value.GetInt64()));
                break;
            default:
                throw new NotSupportedException($"Unsupported storage type: {parameter.StorageType}");
        }
    }
}
