using System.IO;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Carga un archivo .rfa al proyecto activo. Devuelve el id de la familia
/// cargada y los nombres de sus tipos disponibles.
/// </summary>
public sealed class LoadFamilyCommand : IRevitCommand
{
    public string Name => "load_family";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var path = arguments.GetProperty("path").GetString()
            ?? throw new ArgumentException("Argument 'path' is required.");

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Family file not found: {path}");
        }

        Family? family;
        bool loaded;
        using (var tx = new Transaction(doc, "MCP — Load Family"))
        {
            tx.Start();
            loaded = doc.LoadFamily(path, out family);
            tx.Commit();
        }

        if (!loaded || family is null)
        {
            return new { status = "already_loaded_or_failed", path };
        }

        var typeNames = family.GetFamilySymbolIds()
            .Select(id => doc.GetElement(id) as FamilySymbol)
            .Where(fs => fs is not null)
            .Select(fs => new { id = fs!.Id.Value, name = fs.Name })
            .ToList<object>();

        return new
        {
            status = "loaded",
            family_id = family.Id.Value,
            family_name = family.Name,
            types = typeNames
        };
    }
}
