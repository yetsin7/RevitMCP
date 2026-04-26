using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Cambia la escala y el nivel de detalle de una vista.
/// scale: denominador de la escala (50 = 1:50, 100 = 1:100, etc.)
/// detail_level: "Coarse", "Medium" o "Fine" (opcional)
/// view_id: ID de la vista (opcional, usa la activa si se omite)
/// </summary>
public sealed class SetViewScaleCommand : IRevitCommand
{
    public string Name => "set_view_scale";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;

        View view;
        if (arguments.TryGetProperty("view_id", out var vidProp))
        {
            var vid = new ElementId(vidProp.GetInt64());
            view = doc.GetElement(vid) as View
                ?? throw new InvalidOperationException($"View {vid.Value} not found.");
        }
        else
        {
            view = uiDoc.ActiveView;
        }

        using var tx = new Transaction(doc, "MCP — Set View Scale");
        tx.Start();

        if (arguments.TryGetProperty("scale", out var scaleProp))
        {
            var scale = scaleProp.GetInt32();
            if (scale < 1) throw new ArgumentException("scale must be >= 1");
            view.Scale = scale;
        }

        if (arguments.TryGetProperty("detail_level", out var dlProp))
        {
            var dl = dlProp.GetString()?.ToLowerInvariant() switch
            {
                "coarse" => ViewDetailLevel.Coarse,
                "medium" => ViewDetailLevel.Medium,
                "fine"   => ViewDetailLevel.Fine,
                _ => throw new ArgumentException("detail_level must be 'Coarse', 'Medium' or 'Fine'.")
            };
            view.DetailLevel = dl;
        }

        tx.Commit();

        return new
        {
            status = "set",
            view_id = view.Id.Value,
            view_name = view.Name,
            scale = view.Scale,
            detail_level = view.DetailLevel.ToString()
        };
    }
}
