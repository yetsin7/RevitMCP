using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una vista de detalle/ampliación (callout) a partir de una sección
/// o vista existente. Usa ViewSection.CreateCallout para crear la vista.
///
/// Parámetros:
///   parent_view_id (int) — vista padre donde se muestra el globo de referencia.
///   min_x_mm, min_y_mm, max_x_mm, max_y_mm (number) — zona a ampliar en mm.
///   view_name      (string, opcional) — nombre de la nueva vista.
///   view_scale     (int, default 25) — escala (p.ej. 20, 25, 50).
/// </summary>
public sealed class CreateCalloutCommand : IRevitCommand
{
    private const double MmPerFoot = 304.8;
    public string Name => "create_callout";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var parentId = new ElementId(arguments.GetProperty("parent_view_id").GetInt64());
        var parent   = doc.GetElement(parentId) as View
            ?? throw new InvalidOperationException("parent_view_id is not a View.");

        var minX = arguments.GetProperty("min_x_mm").GetDouble() / MmPerFoot;
        var minY = arguments.GetProperty("min_y_mm").GetDouble() / MmPerFoot;
        var maxX = arguments.GetProperty("max_x_mm").GetDouble() / MmPerFoot;
        var maxY = arguments.GetProperty("max_y_mm").GetDouble() / MmPerFoot;

        var viewName  = arguments.TryGetProperty("view_name", out var vnp) ? vnp.GetString() : null;
        var viewScale = arguments.TryGetProperty("view_scale", out var vsp) ? vsp.GetInt32() : 25;

        // Buscar ViewFamilyType para Detail View (tipo de vista de detalle)
        var detailFamilyType = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewFamilyType))
            .Cast<ViewFamilyType>()
            .FirstOrDefault(vft => vft.ViewFamily == ViewFamily.Detail);

        if (detailFamilyType is null)
            throw new InvalidOperationException("No Detail ViewFamilyType found in document.");

        View callout;
        using (var tx = new Transaction(doc, "MCP — Create Callout"))
        {
            tx.Start();

            // ViewSection.CreateCallout funciona tanto para Floor Plans como para Sections
            callout = ViewSection.CreateCallout(
                doc,
                parentId,
                detailFamilyType.Id,
                new XYZ(minX, minY, 0),
                new XYZ(maxX, maxY, 0));

            callout.Scale = viewScale;

            if (!string.IsNullOrWhiteSpace(viewName))
            {
                try { callout.Name = viewName; }
                catch { /* nombre duplicado — Revit asigna uno automático */ }
            }

            tx.Commit();
        }

        return new
        {
            status     = "created",
            callout_id = callout.Id.Value,
            view_name  = callout.Name,
            parent_id  = parentId.Value,
            scale      = callout.Scale
        };
    }
}
