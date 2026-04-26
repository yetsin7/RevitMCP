using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Cambia el tipo de sistema de un elemento (muro, suelo, techo, cubierta)
/// por otro tipo del mismo host. Usa list_system_types para obtener los IDs
/// de tipo disponibles antes de llamar a este comando.
/// Parámetros: element_id (int), new_type_id (int).
/// </summary>
public sealed class ChangeElementTypeCommand : IRevitCommand
{
    public string Name => "change_element_type";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var newTypeId = new ElementId(arguments.GetProperty("new_type_id").GetInt64());

        var element = doc.GetElement(elementId)
            ?? throw new InvalidOperationException($"Element {elementId.Value} not found.");
        var newType = doc.GetElement(newTypeId) as ElementType
            ?? throw new InvalidOperationException($"Element {newTypeId.Value} is not a type.");

        var oldTypeName = (doc.GetElement(element.GetTypeId()) as ElementType)?.Name ?? "unknown";

        using (var tx = new Transaction(doc, "MCP — Change Element Type"))
        {
            tx.Start();
            element.ChangeTypeId(newTypeId);
            tx.Commit();
        }

        return new
        {
            status = "changed",
            element_id = elementId.Value,
            old_type = oldTypeName,
            new_type = newType.Name,
            label = ElementSummaryBuilder.BuildLabel(doc, element)
        };
    }
}
