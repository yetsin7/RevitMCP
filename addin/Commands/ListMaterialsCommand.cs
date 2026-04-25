using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lista todos los materiales del proyecto activo, con id, nombre y
/// color asignado.
/// </summary>
public sealed class ListMaterialsCommand : IRevitCommand
{
    public string Name => "list_materials";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var materials = new FilteredElementCollector(doc)
            .OfClass(typeof(Material))
            .Cast<Material>()
            .OrderBy(m => m.Name)
            .Select(m => new
            {
                id = m.Id.Value,
                name = m.Name,
                color = $"#{m.Color.Red:X2}{m.Color.Green:X2}{m.Color.Blue:X2}",
                transparency = m.Transparency,
                shininess = m.Shininess
            })
            .ToList<object>();

        return new { count = materials.Count, materials };
    }
}
