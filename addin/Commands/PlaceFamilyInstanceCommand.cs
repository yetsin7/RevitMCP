using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Coloca una instancia de una familia en un punto del documento activo.
/// Activa el FamilySymbol si no estaba activado (Revit lo exige antes de
/// crear instancias). Para puertas y ventanas usar comandos especializados.
/// </summary>
public sealed class PlaceFamilyInstanceCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "place_family_instance";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var typeId = new ElementId(arguments.GetProperty("family_type_id").GetInt64());
        var x = arguments.GetProperty("x_mm").GetDouble() / MillimetersPerFoot;
        var y = arguments.GetProperty("y_mm").GetDouble() / MillimetersPerFoot;
        var z = arguments.TryGetProperty("z_mm", out var zEl) ? zEl.GetDouble() / MillimetersPerFoot : 0.0;
        var levelName = arguments.TryGetProperty("level_name", out var lvl) ? lvl.GetString() : null;

        if (doc.GetElement(typeId) is not FamilySymbol symbol)
        {
            throw new InvalidOperationException($"Element {typeId.Value} is not a FamilySymbol.");
        }

        var level = ResolveLevel(doc, levelName);
        FamilyInstance instance;

        using (var tx = new Transaction(doc, "MCP — Place Family Instance"))
        {
            tx.Start();
            if (!symbol.IsActive) symbol.Activate();
            doc.Regenerate();
            instance = doc.Create.NewFamilyInstance(new XYZ(x, y, z), symbol, level, StructuralType.NonStructural);
            tx.Commit();
        }

        return new { status = "placed", instance_id = instance.Id.Value, family_type = symbol.Name, level = level.Name };
    }

    /// <summary>Devuelve el nivel solicitado o el más bajo si no se especifica.</summary>
    private static Level ResolveLevel(Document doc, string? requestedName)
    {
        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().ToList();
        if (levels.Count == 0) throw new InvalidOperationException("Active document has no levels.");
        if (string.IsNullOrWhiteSpace(requestedName)) return levels.OrderBy(l => l.Elevation).First();
        return levels.FirstOrDefault(l => string.Equals(l.Name, requestedName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Level '{requestedName}' not found.");
    }
}
