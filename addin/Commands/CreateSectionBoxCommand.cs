using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Configura el Section Box de una vista 3D para mostrar solo la zona indicada.
/// Útil para vistas 3D por cuadrante, nivel o zona específica.
///
/// Parámetros:
///   view_id  (int)    — ID de una vista 3D.
///   min_x_mm, min_y_mm, min_z_mm (number) — esquina mínima del box en mm.
///   max_x_mm, max_y_mm, max_z_mm (number) — esquina máxima del box en mm.
///   enabled  (bool, default true) — activar el section box.
/// </summary>
public sealed class CreateSectionBoxCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "set_section_box";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var viewId = new ElementId(arguments.GetProperty("view_id").GetInt64());
        var view3d = doc.GetElement(viewId) as View3D
            ?? throw new InvalidOperationException("view_id is not a 3D View.");

        bool enabled = !arguments.TryGetProperty("enabled", out var ep) || ep.GetBoolean();

        using var tx = new Transaction(doc, "MCP — Set Section Box");
        tx.Start();

        if (!enabled)
        {
            view3d.IsSectionBoxActive = false;
        }
        else
        {
            double minX = arguments.GetProperty("min_x_mm").GetDouble() * MmToFt;
            double minY = arguments.GetProperty("min_y_mm").GetDouble() * MmToFt;
            double minZ = arguments.GetProperty("min_z_mm").GetDouble() * MmToFt;
            double maxX = arguments.GetProperty("max_x_mm").GetDouble() * MmToFt;
            double maxY = arguments.GetProperty("max_y_mm").GetDouble() * MmToFt;
            double maxZ = arguments.GetProperty("max_z_mm").GetDouble() * MmToFt;

            var box = new BoundingBoxXYZ
            {
                Min = new XYZ(minX, minY, minZ),
                Max = new XYZ(maxX, maxY, maxZ)
            };
            view3d.SetSectionBox(box);
            view3d.IsSectionBoxActive = true;
        }

        tx.Commit();

        return new
        {
            status  = "updated",
            view_id = viewId.Value,
            enabled = view3d.IsSectionBoxActive
        };
    }
}
