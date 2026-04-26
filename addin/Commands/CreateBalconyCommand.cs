using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea un balcón completo: losa de suelo + barandilla perimetral.
/// El balcón se define por un polígono de puntos en mm.
///
/// Parámetros:
///   points      ([{x_mm,y_mm}]) — vértices del contorno del balcón.
///   level_name  (string)  — nivel donde se coloca el balcón.
///   floor_type_name (string, opcional) — tipo de suelo/losa.
///   railing     (bool, default true) — crear barandilla perimetral.
///   railing_sides ([int], opcional) — índices de los lados con barandilla (0,1,2,…); todos si se omite.
/// </summary>
public sealed class CreateBalconyCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "create_balcony";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var levelName = arguments.GetProperty("level_name").GetString()
            ?? throw new ArgumentException("level_name is required.");

        var level = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .FirstOrDefault(l => l.Name.Equals(levelName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{levelName}' not found.");

        var pts = arguments.GetProperty("points")
            .EnumerateArray()
            .Select(p => new XYZ(
                p.GetProperty("x_mm").GetDouble() * MmToFt,
                p.GetProperty("y_mm").GetDouble() * MmToFt,
                0))
            .ToList();

        if (pts.Count < 3)
            throw new ArgumentException("points must have at least 3 vertices.");

        // Tipo de suelo
        string? floorTypeName = arguments.TryGetProperty("floor_type_name", out var ftp) ? ftp.GetString() : null;
        var floorType = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>()
            .FirstOrDefault(ft => floorTypeName == null
                || ft.Name.Contains(floorTypeName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("No FloorType found.");

        bool autoRailing = !arguments.TryGetProperty("railing", out var rp) || rp.GetBoolean();

        // Construir perfil del suelo
        var profile = new CurveLoop();
        for (int i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            if (!a.IsAlmostEqualTo(b))
                profile.Append(Line.CreateBound(a, b));
        }

        Floor floor;
        ElementId? railingId = null;

        using (var tx = new Transaction(doc, "MCP — Create Balcony"))
        {
            tx.Start();

            floor = Floor.Create(doc, new List<CurveLoop> { profile }, floorType.Id, level.Id);

            if (autoRailing)
            {
                // Barandilla perimetral: usar el mismo contorno
                var railType = new FilteredElementCollector(doc)
                    .OfClass(typeof(RailingType))
                    .Cast<RailingType>()
                    .FirstOrDefault();

                if (railType != null)
                {
                    var railLoop = new CurveLoop();
                    for (int i = 0; i < pts.Count; i++)
                    {
                        var a = pts[i];
                        var b = pts[(i + 1) % pts.Count];
                        if (!a.IsAlmostEqualTo(b))
                            railLoop.Append(Line.CreateBound(a, b));
                    }
                    var railing = Railing.Create(doc, railLoop, railType.Id, level.Id);
                    railingId = railing.Id;
                }
            }

            tx.Commit();
        }

        return new
        {
            status      = "created",
            floor_id    = floor.Id.Value,
            floor_type  = floorType.Name,
            level       = level.Name,
            railing_id  = railingId?.Value,
            vertex_count = pts.Count
        };
    }
}
