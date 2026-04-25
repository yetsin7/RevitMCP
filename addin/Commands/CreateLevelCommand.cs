using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un nivel a la elevación indicada (mm). Si se da nombre, lo asigna.
/// Útil para configurar la estructura vertical del proyecto antes de
/// modelar (Fundación / Planta Baja / Cielo / Cubierta).
/// </summary>
public sealed class CreateLevelCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_level";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elevationMm = arguments.GetProperty("elevation_mm").GetDouble();
        var name = arguments.TryGetProperty("name", out var nm) ? nm.GetString() : null;

        Level level;
        using (var tx = new Transaction(doc, "MCP — Create Level"))
        {
            tx.Start();
            level = Level.Create(doc, elevationMm / MillimetersPerFoot);
            if (!string.IsNullOrWhiteSpace(name)) level.Name = name;
            tx.Commit();
        }

        return new
        {
            status = "created",
            level_id = level.Id.Value,
            name = level.Name,
            elevation_mm = level.Elevation * MillimetersPerFoot
        };
    }
}
