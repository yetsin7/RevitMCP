using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Agrega un perfil de barrido (sweep) o reveal al tipo de muro para crear
/// molduras, zócalos, cornisas o ranuras decorativas.
/// Modifica el tipo de muro (afecta a todos los muros de ese tipo).
///
/// Parámetros:
///   wall_id      (int)    — ID de un muro cuyo tipo se modificará.
///   sweep_kind   (string, default "sweep") — "sweep" o "reveal".
///   profile_name (string, opcional) — nombre del perfil; usa el primero disponible si se omite.
///   distance_mm  (number, default 0) — distancia desde la base en mm.
///   from_top     (bool, default false) — medir desde la parte superior.
///   side         (string, default "exterior") — "exterior" o "interior".
/// </summary>
public sealed class CreateWallSweepCommand : IRevitCommand
{
    private const double MmToFt = 1.0 / 304.8;

    public string Name => "create_wall_sweep";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var wallId = new ElementId(arguments.GetProperty("wall_id").GetInt64());
        var wall   = doc.GetElement(wallId) as Wall
            ?? throw new InvalidOperationException("wall_id is not a Wall.");

        var sweepKindStr = arguments.TryGetProperty("sweep_kind", out var skp)
            ? skp.GetString() ?? "sweep" : "sweep";
        bool isReveal = sweepKindStr.Equals("reveal", StringComparison.OrdinalIgnoreCase);

        double distFt = arguments.TryGetProperty("distance_mm", out var dp)
            ? dp.GetDouble() * MmToFt : 0.0;
        bool fromTop = arguments.TryGetProperty("from_top", out var ftp) && ftp.GetBoolean();

        bool isExterior = !arguments.TryGetProperty("side", out var sp)
            || !sp.GetString()!.Equals("interior", StringComparison.OrdinalIgnoreCase);

        string? profileName = arguments.TryGetProperty("profile_name", out var pnp) ? pnp.GetString() : null;

        // Buscar perfil (FamilySymbol de categoría OST_ProfileFamilies)
        var profileSymbol = new FilteredElementCollector(doc)
            .OfClass(typeof(FamilySymbol))
            .OfCategory(BuiltInCategory.OST_ProfileFamilies)
            .Cast<FamilySymbol>()
            .FirstOrDefault(fs => profileName == null
                || fs.Name.Contains(profileName, StringComparison.OrdinalIgnoreCase)
                || fs.Family.Name.Contains(profileName, StringComparison.OrdinalIgnoreCase));

        if (profileSymbol is null)
            throw new InvalidOperationException("No profile family found. Load a profile family (OST_ProfileFamilies) first.");

        var wallType          = wall.WallType;
        var compoundStructure = wallType.GetCompoundStructure();
        if (compoundStructure is null)
            throw new InvalidOperationException("Wall type has no compound structure. Cannot add sweep.");

        using var tx = new Transaction(doc, "MCP — Create Wall Sweep");
        tx.Start();

        var sweepInfo = new WallSweepInfo(
            isReveal ? Autodesk.Revit.DB.WallSweepType.Reveal : Autodesk.Revit.DB.WallSweepType.Sweep,
            !fromTop);   // measureFromBottom = !fromTop

        sweepInfo.Distance         = distFt;
        sweepInfo.ProfileId        = profileSymbol.Id;
        sweepInfo.IsProfileFlipped = !isExterior;

        compoundStructure.AddWallSweep(sweepInfo);
        wallType.SetCompoundStructure(compoundStructure);

        tx.Commit();

        return new
        {
            status      = "created",
            wall_id     = wallId.Value,
            wall_type   = wallType.Name,
            sweep_kind  = sweepKindStr,
            profile     = profileSymbol.Name,
            distance_mm = arguments.TryGetProperty("distance_mm", out _) ? distFt / MmToFt : 0,
            from_top    = fromTop,
            side        = isExterior ? "exterior" : "interior"
        };
    }
}
