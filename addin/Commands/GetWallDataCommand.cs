using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Devuelve datos geométricos detallados de uno o más muros:
/// punto inicial/final, longitud, altura, orientación, nivel.
///
/// Parámetros:
///   wall_id  (int, opcional) — ID de un muro específico.
///   view_id  (int, opcional) — lista muros en la vista indicada.
///   (sin parámetros) → lista todos los muros del proyecto.
/// </summary>
public sealed class GetWallDataCommand : IRevitCommand
{
    private const double FtToMm = 304.8;

    public string Name => "get_wall_data";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        IEnumerable<Wall> walls;

        if (arguments.TryGetProperty("wall_id", out var widProp))
        {
            var w = doc.GetElement(new ElementId(widProp.GetInt64())) as Wall
                ?? throw new InvalidOperationException("wall_id is not a Wall.");
            walls = new[] { w };
        }
        else if (arguments.TryGetProperty("view_id", out var vidProp))
        {
            walls = new FilteredElementCollector(doc, new ElementId(vidProp.GetInt64()))
                .OfCategory(BuiltInCategory.OST_Walls)
                .WhereElementIsNotElementType()
                .Cast<Wall>();
        }
        else
        {
            walls = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Walls)
                .WhereElementIsNotElementType()
                .Cast<Wall>();
        }

        var result = walls.Select(w =>
        {
            var level = doc.GetElement(w.LevelId) as Level;
            var loc   = w.Location as LocationCurve;
            var curve = loc?.Curve;
            XYZ? start = null, end = null;
            double? lengthMm = null, curvatureRadius = null;
            bool isArc = false;

            if (curve is Line line)
            {
                start    = line.GetEndPoint(0);
                end      = line.GetEndPoint(1);
                lengthMm = line.Length * FtToMm;
            }
            else if (curve is Arc arc)
            {
                start           = arc.GetEndPoint(0);
                end             = arc.GetEndPoint(1);
                lengthMm        = arc.Length * FtToMm;
                curvatureRadius = arc.Radius * FtToMm;
                isArc           = true;
            }

            double heightMm = (w.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM)?.AsDouble() ?? 0) * FtToMm;

            return new
            {
                wall_id       = w.Id.Value,
                wall_type     = w.WallType.Name,
                level_name    = level?.Name ?? "",
                level_id      = w.LevelId.Value,
                start_x_mm    = start != null ? Math.Round(start.X * FtToMm, 0) : (double?)null,
                start_y_mm    = start != null ? Math.Round(start.Y * FtToMm, 0) : (double?)null,
                end_x_mm      = end   != null ? Math.Round(end.X   * FtToMm, 0) : (double?)null,
                end_y_mm      = end   != null ? Math.Round(end.Y   * FtToMm, 0) : (double?)null,
                length_mm     = lengthMm.HasValue ? Math.Round(lengthMm.Value, 0) : (double?)null,
                height_mm     = Math.Round(heightMm, 0),
                is_arc        = isArc,
                radius_mm     = curvatureRadius.HasValue ? Math.Round(curvatureRadius.Value, 0) : (double?)null,
                flipped       = w.Flipped
            };
        }).ToList();

        return new { status = "ok", count = result.Count, walls = result };
    }
}
