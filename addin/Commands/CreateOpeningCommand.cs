using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una apertura rectangular en un muro, suelo o techo.
/// Útil para huecos de instalaciones, escaleras y pasos de estructura.
///
/// Parámetros:
///   host_id    (int)    — ID del muro/suelo/techo que recibe la apertura.
///   x_mm, y_mm (number) — centro de la apertura (coordenadas del modelo).
///   width_mm   (number) — ancho de la apertura.
///   height_mm  (number) — alto (solo muros).
///   is_rectangular (bool, default true) — forma rectangular.
/// </summary>
public sealed class CreateOpeningCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "create_opening";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var hostId  = new ElementId(arguments.GetProperty("host_id").GetInt64());
        var host    = doc.GetElement(hostId)
            ?? throw new InvalidOperationException($"Element {hostId.Value} not found.");

        double cx = arguments.GetProperty("x_mm").GetDouble() * MmToFt;
        double cy = arguments.GetProperty("y_mm").GetDouble() * MmToFt;
        double w  = arguments.GetProperty("width_mm").GetDouble() * MmToFt;

        Opening? opening;
        using var tx = new Transaction(doc, "MCP — Create Opening");
        tx.Start();

        if (host is Wall wall)
        {
            double h = arguments.TryGetProperty("height_mm", out var hp) ? hp.GetDouble() * MmToFt : 2.0;
            var p1 = new XYZ(cx - w / 2, cy - h / 2, 0);
            var p2 = new XYZ(cx + w / 2, cy + h / 2, 0);
            opening = doc.Create.NewOpening(wall, p1, p2);
        }
        else if (host is Floor floor)
        {
            // Apertura rectangular en suelo
            var profile = new CurveArray();
            double half = w / 2;
            double hh   = arguments.TryGetProperty("height_mm", out var hhp) ? hhp.GetDouble() * MmToFt : w;
            profile.Append(Line.CreateBound(new XYZ(cx - half, cy - hh / 2, 0), new XYZ(cx + half, cy - hh / 2, 0)));
            profile.Append(Line.CreateBound(new XYZ(cx + half, cy - hh / 2, 0), new XYZ(cx + half, cy + hh / 2, 0)));
            profile.Append(Line.CreateBound(new XYZ(cx + half, cy + hh / 2, 0), new XYZ(cx - half, cy + hh / 2, 0)));
            profile.Append(Line.CreateBound(new XYZ(cx - half, cy + hh / 2, 0), new XYZ(cx - half, cy - hh / 2, 0)));
            opening = doc.Create.NewOpening(floor, profile, true);
        }
        else if (host is RoofBase roof)
        {
            var profile = new CurveArray();
            double half = w / 2;
            double hh   = arguments.TryGetProperty("height_mm", out var hhp2) ? hhp2.GetDouble() * MmToFt : w;
            profile.Append(Line.CreateBound(new XYZ(cx - half, cy - hh / 2, 0), new XYZ(cx + half, cy - hh / 2, 0)));
            profile.Append(Line.CreateBound(new XYZ(cx + half, cy - hh / 2, 0), new XYZ(cx + half, cy + hh / 2, 0)));
            profile.Append(Line.CreateBound(new XYZ(cx + half, cy + hh / 2, 0), new XYZ(cx - half, cy + hh / 2, 0)));
            profile.Append(Line.CreateBound(new XYZ(cx - half, cy + hh / 2, 0), new XYZ(cx - half, cy - hh / 2, 0)));
            opening = doc.Create.NewOpening(roof, profile, true);
        }
        else
        {
            throw new ArgumentException($"Host element {hostId.Value} is not a Wall, Floor, or Roof.");
        }

        tx.Commit();

        return new
        {
            status     = "created",
            opening_id = opening.Id.Value,
            host_id    = hostId.Value,
            x_mm       = arguments.GetProperty("x_mm").GetDouble(),
            y_mm       = arguments.GetProperty("y_mm").GetDouble(),
            width_mm   = arguments.GetProperty("width_mm").GetDouble()
        };
    }
}
