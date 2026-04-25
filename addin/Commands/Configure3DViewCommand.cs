using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Configura una vista 3D: activa estilo visual, alterna perspectiva y
/// la convierte en vista activa. Parámetros opcionales:
/// view_id, display_style (ShadingWithEdges por defecto), perspective (bool), activate (bool).
/// </summary>
public sealed class Configure3DViewCommand : IRevitCommand
{
    public string Name => "configure_3d_view";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;

        // Resolver vista 3D: por ID explícito o la primera disponible
        View3D view3d;
        if (arguments.TryGetProperty("view_id", out var vidProp))
        {
            var el = doc.GetElement(new ElementId(vidProp.GetInt64()));
            view3d = el as View3D
                ?? throw new ArgumentException($"El elemento {vidProp.GetInt64()} no es una vista 3D.");
        }
        else
        {
            view3d = new FilteredElementCollector(doc)
                .OfClass(typeof(View3D))
                .Cast<View3D>()
                .FirstOrDefault(v => !v.IsTemplate)
                ?? throw new InvalidOperationException("No hay ninguna vista 3D en el proyecto.");
        }

        var displayStyleStr = arguments.TryGetProperty("display_style", out var dsProp)
            ? dsProp.GetString() ?? "ShadingWithEdges"
            : "ShadingWithEdges";

        var setPerspective = arguments.TryGetProperty("perspective", out var pProp)
            && pProp.GetBoolean();

        var activate = !arguments.TryGetProperty("activate", out var aProp)
            || aProp.GetBoolean();

        var changes = new List<string>();

        using (var tx = new Transaction(doc, "MCP — Configure 3D View"))
        {
            tx.Start();

            // Estilo visual
            if (Enum.TryParse<DisplayStyle>(displayStyleStr, ignoreCase: true, out var style))
            {
                view3d.DisplayStyle = style;
                changes.Add($"display_style={style}");
            }
            else
            {
                changes.Add($"display_style '{displayStyleStr}' no reconocido — sin cambio");
            }

            // Perspectiva
            if (setPerspective && !view3d.IsPerspective)
            {
                view3d.ToggleToPerspective();
                changes.Add("perspective=true");
            }
            else if (setPerspective && view3d.IsPerspective)
            {
                changes.Add("perspective ya activo");
            }

            tx.Commit();
        }

        // Activar la vista después del commit
        if (activate)
        {
            uiDoc.RequestViewChange(view3d);
            changes.Add("activate=true");
        }

        return new
        {
            status    = "configured",
            view_id   = view3d.Id.Value,
            view_name = view3d.Name,
            changes
        };
    }
}
