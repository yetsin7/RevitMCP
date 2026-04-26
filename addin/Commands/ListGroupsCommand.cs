using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista todos los grupos del proyecto (GroupType) con nombre, ID y número
/// de instancias colocadas.
/// </summary>
public sealed class ListGroupsCommand : IRevitCommand
{
    public string Name => "list_groups";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var instances = new FilteredElementCollector(doc)
            .OfClass(typeof(Group))
            .Cast<Group>()
            .GroupBy(g => g.GroupType?.Id.Value ?? -1)
            .ToDictionary(g => g.Key, g => g.Count());

        var groups = new FilteredElementCollector(doc)
            .OfClass(typeof(GroupType))
            .Cast<GroupType>()
            .OrderBy(gt => gt.Name)
            .Select(gt => new
            {
                group_type_id = gt.Id.Value,
                name          = gt.Name,
                instance_count = instances.TryGetValue(gt.Id.Value, out var c) ? c : 0
            })
            .ToList();

        return new { status = "ok", count = groups.Count, groups };
    }
}
