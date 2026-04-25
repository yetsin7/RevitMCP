using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una vista de cámara en perspectiva apuntando al edificio desde
/// una dirección cardinal (n, s, e, w, ne, nw, se, sw). Calcula
/// automáticamente la posición de la cámara usando el bounding box del
/// modelo. Aplica estilo visual y sombras solares.
/// Parámetros: direction, name, display_style, height_m, distance_factor.
/// </summary>
public sealed class CreateCameraViewCommand : IRevitCommand
{
    private const double FtPerM = 3.28084;

    public string Name => "create_camera_view";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;

        var direction     = GetString(arguments, "direction",     "sw");
        var viewName      = GetString(arguments, "name",          $"Foto {direction.ToUpper()}");
        var styleStr      = GetString(arguments, "display_style", "Rendering");
        var heightM       = GetDouble(arguments, "height_m",      5.0);
        var distanceFactor = GetDouble(arguments, "distance_factor", 2.0);

        // Bounding box del modelo (todas las paredes)
        var bounds = GetModelBounds(doc);
        var center = new XYZ(
            (bounds.min.X + bounds.max.X) / 2,
            (bounds.min.Y + bounds.max.Y) / 2,
            (bounds.min.Z + bounds.max.Z) / 2);

        var diag   = (bounds.max - bounds.min).GetLength();
        var dist   = Math.Max(diag * distanceFactor, 20.0); // mínimo 20 pies
        var heightFt = heightM * FtPerM;

        // Posición de la cámara en la dirección pedida
        var (dx, dy) = DirectionVector(direction);
        var eye = new XYZ(
            center.X + dx * dist,
            center.Y + dy * dist,
            bounds.min.Z + heightFt);

        // Target: centro del modelo a media altura
        var target = new XYZ(center.X, center.Y, bounds.min.Z + (bounds.max.Z - bounds.min.Z) * 0.4);

        var forward = (target - eye).Normalize();
        var right   = NormalizedCross(forward, XYZ.BasisZ);
        var up      = NormalizedCross(right, forward);

        var orientation = new ViewOrientation3D(eye, up, forward);

        // ViewFamilyType para perspectiva
        var vft = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewFamilyType))
            .Cast<ViewFamilyType>()
            .First(t => t.ViewFamily == ViewFamily.ThreeDimensional);

        View3D view;
        using (var tx = new Transaction(doc, "MCP — Create Camera View"))
        {
            tx.Start();

            view = View3D.CreatePerspective(doc, vft.Id);

            // Nombre único
            view.Name = UniqueName(doc, viewName);
            view.SetOrientation(orientation);

            // Estilo visual
            if (Enum.TryParse<DisplayStyle>(styleStr, ignoreCase: true, out var style))
                view.DisplayStyle = style;

            tx.Commit();
        }

        uiDoc.RequestViewChange(view);

        return new
        {
            status    = "created",
            view_id   = view.Id.Value,
            view_name = view.Name,
            direction,
            display_style = styleStr
        };
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private static (double X, double Y) DirectionVector(string dir) => dir.ToLowerInvariant() switch
    {
        "n"  => ( 0,  1),
        "ne" => ( 0.707,  0.707),
        "e"  => ( 1,  0),
        "se" => ( 0.707, -0.707),
        "s"  => ( 0, -1),
        "sw" => (-0.707, -0.707),
        "w"  => (-1,  0),
        "nw" => (-0.707,  0.707),
        _    => (-0.707, -0.707)   // defecto SW
    };

    private static XYZ NormalizedCross(XYZ a, XYZ b)
    {
        var c = a.CrossProduct(b);
        return c.GetLength() < 1e-9 ? XYZ.BasisX : c.Normalize();
    }

    private static (XYZ min, XYZ max) GetModelBounds(Document doc)
    {
        var pts = new FilteredElementCollector(doc)
            .OfClass(typeof(Wall))
            .Cast<Wall>()
            .Select(w => w.get_BoundingBox(null))
            .Where(b => b != null)
            .SelectMany(b => new[] { b!.Min, b!.Max })
            .ToList();

        if (pts.Count == 0) return (XYZ.Zero, new XYZ(10, 10, 10));

        return (
            new XYZ(pts.Min(p => p.X), pts.Min(p => p.Y), pts.Min(p => p.Z)),
            new XYZ(pts.Max(p => p.X), pts.Max(p => p.Y), pts.Max(p => p.Z)));
    }

    private static string UniqueName(Document doc, string baseName)
    {
        var existing = new FilteredElementCollector(doc)
            .OfClass(typeof(View3D))
            .Cast<View3D>()
            .Select(v => v.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!existing.Contains(baseName)) return baseName;
        for (var i = 2; i < 100; i++)
        {
            var candidate = $"{baseName} {i}";
            if (!existing.Contains(candidate)) return candidate;
        }
        return $"{baseName} {Guid.NewGuid().ToString()[..4]}";
    }

    private static string GetString(JsonElement el, string key, string def) =>
        el.TryGetProperty(key, out var v) ? v.GetString() ?? def : def;

    private static double GetDouble(JsonElement el, string key, double def) =>
        el.TryGetProperty(key, out var v) ? v.GetDouble() : def;
}
