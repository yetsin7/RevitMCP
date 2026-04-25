using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Borra un elemento del documento activo por su <c>ElementId</c>.
/// Devuelve la cantidad de elementos efectivamente eliminados (Revit
/// puede borrar dependencias en cascada).
/// </summary>
public sealed class DeleteElementCommand : IRevitCommand
{
    public string Name => "delete_element";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        if (doc.GetElement(elementId) is null)
        {
            throw new InvalidOperationException($"Element {elementId.Value} not found.");
        }

        ICollection<ElementId> deleted;
        using (var tx = new Transaction(doc, "MCP — Delete Element"))
        {
            tx.Start();
            deleted = doc.Delete(elementId);
            tx.Commit();
        }

        return new { status = "deleted", deleted_count = deleted.Count, deleted_ids = deleted.Select(id => id.Value).ToArray() };
    }
}
