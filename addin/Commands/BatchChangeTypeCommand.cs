using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Cambia el tipo de múltiples elementos al mismo tipo nuevo en una sola
/// transacción. Mucho más eficiente que llamar change_element_type por
/// cada elemento cuando todos van al mismo tipo.
/// Parámetros: element_ids (array de int), new_type_id (int).
/// </summary>
public sealed class BatchChangeTypeCommand : IRevitCommand
{
    public string Name => "batch_change_type";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var idsProp = arguments.GetProperty("element_ids");
        var elementIds = idsProp.EnumerateArray()
            .Select(e => new ElementId(e.GetInt64()))
            .ToList();

        if (elementIds.Count == 0)
            return new { status = "skipped", reason = "No element_ids provided." };

        var newTypeId = new ElementId(arguments.GetProperty("new_type_id").GetInt64());
        var newType = doc.GetElement(newTypeId) as ElementType
            ?? throw new InvalidOperationException($"Element {newTypeId.Value} is not a valid type.");

        var changed = new List<long>();
        var failed  = new List<string>();

        using var tx = new Transaction(doc, "MCP — Batch Change Type");
        tx.Start();

        foreach (var eid in elementIds)
        {
            var element = doc.GetElement(eid);
            if (element is null) { failed.Add($"{eid.Value}: not found"); continue; }
            try
            {
                element.ChangeTypeId(newTypeId);
                changed.Add(eid.Value);
            }
            catch (Exception ex)
            {
                failed.Add($"{eid.Value}: {ex.Message}");
            }
        }

        tx.Commit();

        return new
        {
            status        = "done",
            new_type      = newType.Name,
            changed_count = changed.Count,
            failed_count  = failed.Count,
            changed,
            failed = failed.Count > 0 ? failed : null
        };
    }
}
