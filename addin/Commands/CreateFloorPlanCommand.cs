using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una vista de planta nueva para el nivel indicado. Si ya existe
/// una planta para ese nivel, Revit la duplicaría — Revit puede lanzar
/// si el nivel ya tiene una planta del mismo ViewFamilyType.
/// </summary>
public sealed class CreateFloorPlanCommand : IRevitCommand
{
    public string Name => "create_floor_plan";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var levelName = arguments.GetProperty("level_name").GetString()
            ?? throw new ArgumentException("Argument 'level_name' is required.");
        var viewName = arguments.TryGetProperty("view_name", out var vn) ? vn.GetString() : null;

        var level = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .FirstOrDefault(l => string.Equals(l.Name, levelName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{levelName}' not found.");

        var planType = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
            .FirstOrDefault(t => t.ViewFamily == ViewFamily.FloorPlan)
            ?? throw new InvalidOperationException("No FloorPlan ViewFamilyType available.");

        ViewPlan plan;
        using (var tx = new Transaction(doc, "MCP — Create Floor Plan"))
        {
            tx.Start();
            plan = ViewPlan.Create(doc, planType.Id, level.Id);
            if (!string.IsNullOrWhiteSpace(viewName)) plan.Name = viewName;
            tx.Commit();
        }

        return new { status = "created", view_id = plan.Id.Value, name = plan.Name, level = level.Name };
    }
}
