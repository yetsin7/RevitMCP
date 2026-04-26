using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Agrupa un conjunto de elementos en un Grupo de Revit.
/// Los grupos se pueden colocar varias veces en el modelo.
///
/// Parámetros:
///   element_ids ([int])  — IDs de los elementos a agrupar.
///   group_name  (string) — nombre del nuevo grupo.
/// </summary>
public sealed class CreateGroupCommand : IRevitCommand
{
    public string Name => "create_group";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elemIds = arguments.GetProperty("element_ids")
            .EnumerateArray()
            .Select(e => new ElementId(e.GetInt64()))
            .ToList();

        var groupName = arguments.GetProperty("group_name").GetString()
            ?? throw new ArgumentException("group_name is required.");

        Group group;
        using var tx = new Transaction(doc, "MCP — Create Group");
        tx.Start();
        group = doc.Create.NewGroup(elemIds);
        if (group.GroupType != null)
        {
            try { group.GroupType.Name = groupName; } catch { }
        }
        tx.Commit();

        return new
        {
            status     = "created",
            group_id   = group.Id.Value,
            group_name = group.Name,
            group_type_id = group.GroupType?.Id.Value,
            element_count = elemIds.Count
        };
    }
}
