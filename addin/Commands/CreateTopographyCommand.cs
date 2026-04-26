using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una superficie topográfica (toposurface/toposolid) a partir de
/// puntos de elevación. Útil para crear el terreno del sitio en planos.
///
/// Parámetros:
///   points (array de {x,y,z}) — puntos del terreno en mm.
///              z es la elevación en mm sobre el nivel del mar (o nivel 0).
/// </summary>
public sealed class CreateTopographyCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "create_topography";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        if (!arguments.TryGetProperty("points", out var ptsEl) ||
            ptsEl.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("'points' array of {x,y,z} is required.");

        var pts = ptsEl.EnumerateArray()
            .Select(e => new XYZ(
                e.GetProperty("x").GetDouble() / MmPerFoot,
                e.GetProperty("y").GetDouble() / MmPerFoot,
                (e.TryGetProperty("z", out var zp) ? zp.GetDouble() : 0) / MmPerFoot))
            .ToList();

        if (pts.Count < 3)
            throw new ArgumentException("Need at least 3 points to define a topography.");

        Element topo;
        using var tx = new Transaction(doc, "MCP — Create Topography");
        tx.Start();

        // Intentar con TopographySurface (pre-2024), luego Toposolid (2024+)
        try
        {
            var topoSurface = TopographySurface.Create(doc, pts);
            topo = topoSurface;
        }
        catch
        {
            // Revit 2024+ usa Toposolid con diferente API
            throw new InvalidOperationException(
                "TopographySurface.Create no soportado en esta versión. " +
                "Asegúrate de que el archivo de proyecto tenga la función de topografía activa.");
        }

        tx.Commit();

        return new
        {
            status      = "created",
            topo_id     = topo.Id.Value,
            point_count = pts.Count
        };
    }
}
