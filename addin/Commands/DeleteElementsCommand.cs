using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Borra múltiples elementos en una sola transacción. Más eficiente que
/// llamar <c>delete_element</c> en bucle y permite a Revit resolver mejor
/// las dependencias.
/// </summary>
public sealed class DeleteElementsCommand : IRevitCommand
{
    public string Name => "delete_elements";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var ids = arguments.GetProperty("element_ids").EnumerateArray()
            .Select(e => new ElementId(e.GetInt64()))
            .ToList();

        if (ids.Count == 0)
        {
            throw new ArgumentException("Argument 'element_ids' must contain at least one id.");
        }

        ICollection<ElementId> deleted;
        using (var tx = new Transaction(doc, "MCP — Delete Elements"))
        {
            tx.Start();
            deleted = doc.Delete(ids);
            tx.Commit();
        }

        return new
        {
            status = "deleted",
            requested_count = ids.Count,
            deleted_count = deleted.Count,
            deleted_ids = deleted.Select(id => id.Value).ToArray()
        };
    }
}
