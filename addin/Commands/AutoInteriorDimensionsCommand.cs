using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea cotas interiores para cada habitación en una vista.
/// Para cada Room, proyecta líneas de cota a través del centro de la
/// habitación en dirección X e Y, referenciando las caras de los muros
/// de su contorno. Produce dimensiones de luz interior por habitación.
///
/// Parámetros:
///   view_id    (int, opcional)    — vista donde crear las cotas.
///   level_name (string, opcional) — filtrar habitaciones por nivel.
/// </summary>
public sealed class AutoInteriorDimensionsCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;

    public string Name => "auto_interior_dimensions";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc   = uiDoc.Document;
        var view  = ResolveTargetView(doc, uiDoc, arguments);

        if (!view.CanBePrinted)
            throw new InvalidOperationException("La vista destino no acepta cotas.");

        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;

        // Recopilar habitaciones del documento completo (los Rooms no siempre
        // quedan en el colector filtrado por vista aunque sean visibles).
        var roomCollector = new FilteredElementCollector(doc)
            .OfClass(typeof(SpatialElement))
            .OfCategory(BuiltInCategory.OST_Rooms)
            .Cast<Room>()
            .Where(r => r.Area > 0)
            .Where(r => r.Level != null);

        if (!string.IsNullOrWhiteSpace(levelName))
        {
            roomCollector = roomCollector.Where(r =>
                string.Equals(r.Level?.Name, levelName, StringComparison.OrdinalIgnoreCase));
        }

        var rooms = roomCollector.ToList();
        if (rooms.Count == 0)
            return new { status = "skipped", reason = "No rooms found in active view." };

        // Recopilar muros de la vista
        var walls = new FilteredElementCollector(doc, view.Id)
            .OfClass(typeof(Wall))
            .Cast<Wall>()
            .Where(w => w.Location is LocationCurve)
            .ToList();

        var created  = new List<long>();
        var warnings = new List<string>();

        using var tx = new Transaction(doc, "MCP — Auto Interior Dimensions");
        tx.Start();

        foreach (var room in rooms)
        {
            var bb = room.get_BoundingBox(view);
            if (bb is null) continue;

            var cx = (bb.Min.X + bb.Max.X) * 0.5;
            var cy = (bb.Min.Y + bb.Max.Y) * 0.5;

            // Paredes horizontales (tocan la habitación en Y) → cota en X
            var hWalls = walls.Where(w => !IsVertical(w) && TouchesRoom(w, bb)).ToList();
            // Paredes verticales (tocan la habitación en X) → cota en Y
            var vWalls = walls.Where(w => IsVertical(w) && TouchesRoom(w, bb)).ToList();

            // Cota horizontal (mide la luz en X a través del centro)
            if (hWalls.Count >= 2)
            {
                var refs = new ReferenceArray();
                foreach (var w in hWalls.OrderBy(w => GetMid(w).Y))
                {
                    var r = GetFaceRef(w);
                    if (r is not null) refs.Append(r);
                }
                if (refs.Size >= 2)
                {
                    var xMin = hWalls.Min(w => GetMid(w).X) - 0.3;
                    var xMax = hWalls.Max(w => GetMid(w).X) + 0.3;
                    var line = Line.CreateBound(new XYZ(xMin, cy, 0), new XYZ(xMax, cy, 0));
                    TryCreate(doc, view, refs, line, created, warnings, $"Room {room.Name} H");
                }
            }

            // Cota vertical (mide la luz en Y a través del centro)
            if (vWalls.Count >= 2)
            {
                var refs = new ReferenceArray();
                foreach (var w in vWalls.OrderBy(w => GetMid(w).X))
                {
                    var r = GetFaceRef(w);
                    if (r is not null) refs.Append(r);
                }
                if (refs.Size >= 2)
                {
                    var yMin = vWalls.Min(w => GetMid(w).Y) - 0.3;
                    var yMax = vWalls.Max(w => GetMid(w).Y) + 0.3;
                    var line = Line.CreateBound(new XYZ(cx, yMin, 0), new XYZ(cx, yMax, 0));
                    TryCreate(doc, view, refs, line, created, warnings, $"Room {room.Name} V");
                }
            }
        }

        tx.Commit();

        return new
        {
            status        = "done",
            view_id       = view.Id.Value,
            view_name     = view.Name,
            rooms_processed = rooms.Count,
            created_count = created.Count,
            dimension_ids = created,
            warnings      = warnings.Count > 0 ? warnings : null
        };
    }

    private static View ResolveTargetView(Document doc, UIDocument uiDoc, JsonElement arguments)
    {
        if (arguments.TryGetProperty("view_id", out var viewIdProp)
            && viewIdProp.ValueKind is JsonValueKind.Number)
        {
            var viewId = new ElementId(viewIdProp.GetInt64());
            return doc.GetElement(viewId) as View
                ?? throw new InvalidOperationException($"view_id {viewIdProp.GetInt64()} no corresponde a una vista.");
        }

        return uiDoc.ActiveView ?? throw new InvalidOperationException("No active view.");
    }

    private static void TryCreate(Document doc, View view, ReferenceArray refs,
        Line line, List<long> created, List<string> warnings, string label)
    {
        try
        {
            var dim = doc.Create.NewDimension(view, line, refs);
            created.Add(dim.Id.Value);
        }
        catch (Exception ex) { warnings.Add($"{label}: {ex.Message}"); }
    }

    private static bool IsVertical(Wall wall)
    {
        var dir = ((LocationCurve)wall.Location).Curve.GetEndPoint(1) - ((LocationCurve)wall.Location).Curve.GetEndPoint(0);
        return Math.Abs(dir.Normalize().Y) >= Math.Abs(dir.Normalize().X);
    }

    private static XYZ GetMid(Wall wall)
    {
        var c = ((LocationCurve)wall.Location).Curve;
        return c.Evaluate(0.5, true);
    }

    /// <summary>Devuelve true si el muro toca o bordea el bounding box de la habitación.</summary>
    private static bool TouchesRoom(Wall wall, BoundingBoxXYZ bb)
    {
        var c = ((LocationCurve)wall.Location).Curve;
        var p0 = c.GetEndPoint(0);
        var p1 = c.GetEndPoint(1);
        const double tol = 0.5; // ~150 mm de tolerancia

        var xMin = bb.Min.X - tol; var xMax = bb.Max.X + tol;
        var yMin = bb.Min.Y - tol; var yMax = bb.Max.Y + tol;

        bool InBox(XYZ p) => p.X >= xMin && p.X <= xMax && p.Y >= yMin && p.Y <= yMax;
        return InBox(p0) || InBox(p1) || InBox((p0 + p1) * 0.5);
    }

    private static Reference? GetFaceRef(Wall wall)
    {
        var ext = HostObjectUtils.GetSideFaces(wall, ShellLayerType.Exterior);
        if (ext?.Count > 0) return ext[0];
        var itr = HostObjectUtils.GetSideFaces(wall, ShellLayerType.Interior);
        if (itr?.Count > 0) return itr[0];
        return null;
    }
}
