using System.IO;
using Autodesk.Revit.DB;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Construye el contenido estándar de una plantilla de Revit:
/// niveles, vistas de planta, alzados del edificio y vista 3D.
/// Todos los métodos trabajan sobre un documento separado (no el activo),
/// usando transacciones individuales para poder ignorar pasos fallidos.
/// </summary>
internal static class TemplateBuilder
{
    private const double MmToFeet = 1.0 / 304.8;

    // ──────────────── NIVELES ────────────────

    /// <summary>
    /// Reemplaza los niveles existentes por los niveles estándar según el tipo
    /// de proyecto. Reutiliza los niveles ya existentes para no romper vistas
    /// que puedan estar asociadas a ellos.
    /// </summary>
    internal static List<Level> ConfigureLevels(Document doc, string type, int floors, double floorHMm)
    {
        var defs = BuildLevelDefs(type, floors, floorHMm);
        var existing = new FilteredElementCollector(doc)
            .OfClass(typeof(Level)).Cast<Level>()
            .OrderBy(l => l.Elevation).ToList();

        using var tx = new Transaction(doc, "MCP — Niveles");
        tx.Start();

        // Reusar y renombrar los existentes
        for (int i = 0; i < defs.Count && i < existing.Count; i++)
        {
            existing[i].Name = defs[i].Name;
            existing[i].Elevation = defs[i].ElevMm * MmToFeet;
        }

        // Crear los adicionales si hacen falta
        for (int i = existing.Count; i < defs.Count; i++)
        {
            var lev = Level.Create(doc, defs[i].ElevMm * MmToFeet);
            lev.Name = defs[i].Name;
            existing.Add(lev);
        }

        tx.Commit();
        return existing.Take(defs.Count).ToList();
    }

    private static List<(string Name, double ElevMm)> BuildLevelDefs(string type, int floors, double floorHMm)
    {
        // Techo mínimo para industrial
        if (type.Equals("industrial", StringComparison.OrdinalIgnoreCase))
            floorHMm = Math.Max(floorHMm, 7000);

        var list = new List<(string, double)> { ("Ground Floor", 0) };

        for (int i = 1; i < floors; i++)
            list.Add(($"Level {i}", i * floorHMm));

        list.Add(("Roof Level", floors * floorHMm));
        return list;
    }

    // ──────────────── VISTAS DE PLANTA ────────────────

    /// <summary>Crea vistas de planta (FloorPlan) para cada nivel sin vista preexistente.</summary>
    internal static void CreateFloorPlanViews(Document doc)
    {
        var vft = GetViewFamilyType(doc, ViewFamily.FloorPlan);
        if (vft is null) return;

        var levels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level)).Cast<Level>()
            .OrderBy(l => l.Elevation).ToList();

        var coveredLevelIds = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
            .Where(v => v.ViewType == ViewType.FloorPlan && !v.IsTemplate)
            .Select(v => v.GenLevel?.Id)
            .Where(id => id is not null)
            .ToHashSet();

        using var tx = new Transaction(doc, "MCP — Plantas de piso");
        tx.Start();
        foreach (var level in levels)
        {
            if (coveredLevelIds.Contains(level.Id)) continue;
            var view = ViewPlan.Create(doc, vft.Id, level.Id);
            view.Name = $"Floor Plan - {level.Name}";
        }
        tx.Commit();
    }

    // ──────────────── ALZADOS ────────────────

    /// <summary>
    /// Crea los 4 alzados del edificio (N/S/E/W) usando un marcador de alzado
    /// centrado en el origen del proyecto, alojado en la primera planta baja.
    /// </summary>
    internal static void CreateBuildingElevations(Document doc)
    {
        // Si ya hay alzados, no duplicar
        var existingCount = new FilteredElementCollector(doc).OfClass(typeof(View))
            .Cast<View>().Count(v => v.ViewType == ViewType.Elevation && !v.IsTemplate);
        if (existingCount >= 4) return;

        var hostPlan = new FilteredElementCollector(doc).OfClass(typeof(ViewPlan))
            .Cast<ViewPlan>()
            .FirstOrDefault(v => v.ViewType == ViewType.FloorPlan && !v.IsTemplate);
        if (hostPlan is null) return;

        var vft = GetViewFamilyType(doc, ViewFamily.Elevation);
        if (vft is null) return;

        using var tx = new Transaction(doc, "MCP — Alzados del edificio");
        tx.Start();
        var marker = ElevationMarker.CreateElevationMarker(doc, vft.Id, XYZ.Zero, 100);
        // índices del marcador: 0=E, 1=S, 2=W, 3=N
        string[] names = ["East Elevation", "South Elevation", "West Elevation", "North Elevation"];
        for (int i = 0; i < 4; i++)
            marker.CreateElevation(doc, hostPlan.Id, i).Name = names[i];
        tx.Commit();
    }

    // ──────────────── VISTA 3D ────────────────

    /// <summary>Crea una vista 3D isométrica si no existe ninguna.</summary>
    internal static void Create3DView(Document doc)
    {
        bool exists = new FilteredElementCollector(doc).OfClass(typeof(View3D))
            .Cast<View3D>().Any(v => !v.IsTemplate);
        if (exists) return;

        var vft = GetViewFamilyType(doc, ViewFamily.ThreeDimensional);
        if (vft is null) return;

        using var tx = new Transaction(doc, "MCP — Vista 3D");
        tx.Start();
        View3D.CreateIsometric(doc, vft.Id);
        tx.Commit();
    }

    // ──────────────── INFORMACIÓN DEL PROYECTO ────────────────

    /// <summary>Escribe campos de información del proyecto con valores de marcador de posición.</summary>
    internal static void SetProjectInfo(Document doc, string projectName, string projectType)
    {
        try
        {
            using var tx = new Transaction(doc, "MCP — Info proyecto");
            tx.Start();
            var info = doc.ProjectInformation;
            info.get_Parameter(BuiltInParameter.PROJECT_NAME)?.Set(projectName);
            info.get_Parameter(BuiltInParameter.PROJECT_NUMBER)?.Set("001");
            info.get_Parameter(BuiltInParameter.PROJECT_STATUS)?.Set("Design Development");
            info.get_Parameter(BuiltInParameter.CLIENT_NAME)?.Set("Client Name");
            info.get_Parameter(BuiltInParameter.PROJECT_ADDRESS)?.Set("Project Address");
            tx.Commit();
        }
        catch { /* la info del proyecto es opcional */ }
    }

    // ──────────────── GUARDAR COMO .RTE ────────────────

    /// <summary>
    /// Guarda el documento como plantilla <c>.rte</c> copiando el archivo
    /// <c>.rvt</c> temporal al destino final con la extensión correcta.
    /// Revit y <c>.rvt</c> comparten el mismo formato binario.
    /// </summary>
    internal static string SaveAsTemplate(Document doc, string rtePath)
    {
        var rvtTemp = Path.ChangeExtension(rtePath, ".rvt_tmp");
        Directory.CreateDirectory(Path.GetDirectoryName(rtePath)!);

        var opts = new SaveAsOptions { OverwriteExistingFile = true };
        doc.SaveAs(rvtTemp, opts);

        if (File.Exists(rtePath)) File.Delete(rtePath);
        File.Move(rvtTemp, rtePath);

        return rtePath;
    }

    // ──────────────── UTILIDADES ────────────────

    private static ViewFamilyType? GetViewFamilyType(Document doc, ViewFamily family) =>
        new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType))
            .Cast<ViewFamilyType>()
            .FirstOrDefault(v => v.ViewFamily == family);
}
