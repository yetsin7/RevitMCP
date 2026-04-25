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
            ParameterValueConverter.Apply(parameter, rawValue);
            tx.Commit();
        }

        return new
        {
            status = "set",
            element_id = elementId.Value,
            parameter_name = parameterName,
            label = ElementSummaryBuilder.BuildLabel(doc, element)
        };
    }
}
