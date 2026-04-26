using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una vista de leyenda (Legend) en el proyecto duplicando una existente.
/// Las leyendas pueden colocarse en múltiples láminas.
///
/// Parámetros:
///   name  (string) — nombre de la nueva leyenda.
///   scale (int, default 50) — escala de la leyenda.
///   source_legend_id (int, opcional) — ID de leyenda a duplicar.
/// </summary>
public sealed class CreateLegendViewCommand : IRevitCommand
{
    public string Name => "create_legend_view";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var name  = arguments.GetProperty("name").GetString()
            ?? throw new ArgumentException("name is required.");
        int scale = arguments.TryGetProperty("scale", out var sp) ? sp.GetInt32() : 50;

        // Buscar una leyenda existente para duplicar
        View? sourceLegend = null;
        if (arguments.TryGetProperty("source_legend_id", out var slp))
        {
            sourceLegend = doc.GetElement(new ElementId(slp.GetInt64())) as View;
        }
        sourceLegend ??= new FilteredElementCollector(doc)
            .OfClass(typeof(View))
            .Cast<View>()
            .FirstOrDefault(v => v.ViewType == ViewType.Legend && !v.IsTemplate);

        if (sourceLegend is null)
            throw new InvalidOperationException("No legend view found to duplicate. Create a Legend view manually first.");

        View legend;
        using var tx = new Transaction(doc, "MCP — Create Legend View");
        tx.Start();

        var newId = sourceLegend.Duplicate(ViewDuplicateOption.Duplicate);
        legend    = doc.GetElement(newId) as View
            ?? throw new InvalidOperationException("Duplicate did not return a View.");

        try { legend.Name = name; } catch { }
        legend.Scale = scale;

        tx.Commit();

        return new
        {
            status    = "created",
            view_id   = legend.Id.Value,
            view_name = legend.Name,
            scale     = legend.Scale
        };
    }
}
