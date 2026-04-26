using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Aplica una plantilla de vista (View Template) a una o varias vistas.
/// También puede listar las plantillas disponibles si list_only=true.
///
/// Parámetros:
///   view_ids      (array de int) — vistas a las que aplicar la plantilla.
///   template_name (string) — nombre exacto de la plantilla.
///   template_id   (int, opcional) — ID directo de la plantilla (alternativa al nombre).
///   list_only     (bool, default false) — solo listar plantillas disponibles.
///   remove_template (bool, default false) — eliminar plantilla de las vistas.
/// </summary>
public sealed class ApplyViewTemplateCommand : IRevitCommand
{
    public string Name => "apply_view_template";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        // Modo lista
        bool listOnly = arguments.TryGetProperty("list_only", out var lop) && lop.GetBoolean();
        if (listOnly)
        {
            var templates = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => v.IsTemplate)
                .Select(v => new { id = v.Id.Value, name = v.Name, type = v.ViewType.ToString() })
                .OrderBy(v => v.name)
                .ToList();
            return new { status = "ok", templates };
        }

        // Buscar plantilla
        bool removeTemplate = arguments.TryGetProperty("remove_template", out var rtp) && rtp.GetBoolean();
        View? template = null;

        if (!removeTemplate)
        {
            if (arguments.TryGetProperty("template_id", out var tidProp))
            {
                template = doc.GetElement(new ElementId(tidProp.GetInt64())) as View;
            }
            else if (arguments.TryGetProperty("template_name", out var tnp))
            {
                var name = tnp.GetString() ?? "";
                template = new FilteredElementCollector(doc)
                    .OfClass(typeof(View))
                    .Cast<View>()
                    .FirstOrDefault(v => v.IsTemplate &&
                        string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase));
            }

            if (template == null && !removeTemplate)
                throw new InvalidOperationException("View template not found. Use list_only=true to see available templates.");
        }

        // Vistas objetivo
        IEnumerable<View> targetViews;
        if (arguments.TryGetProperty("view_ids", out var vidsProp) &&
            vidsProp.ValueKind == JsonValueKind.Array && vidsProp.GetArrayLength() > 0)
        {
            targetViews = vidsProp.EnumerateArray()
                .Select(e => doc.GetElement(new ElementId(e.GetInt64())) as View)
                .Where(v => v != null && !v.IsTemplate)
                .Cast<View>();
        }
        else
        {
            // Sin IDs → aplicar a todas las vistas no-plantilla del tipo compatible
            targetViews = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate && v.CanBePrinted);
        }

        var applied  = new List<object>();
        var warnings = new List<string>();

        using var tx = new Transaction(doc, "MCP — Apply View Template");
        tx.Start();

        foreach (var view in targetViews)
        {
            try
            {
                if (removeTemplate)
                {
                    view.ViewTemplateId = ElementId.InvalidElementId;
                    applied.Add(new { view_id = view.Id.Value, name = view.Name, action = "removed" });
                }
                else if (template != null && view.IsValidViewTemplate(template.Id))
                {
                    view.ViewTemplateId = template.Id;
                    applied.Add(new { view_id = view.Id.Value, name = view.Name, action = "applied" });
                }
                else if (template != null)
                {
                    warnings.Add($"Template incompatible with view '{view.Name}' ({view.ViewType})");
                }
            }
            catch (Exception ex)
            {
                warnings.Add($"'{view.Name}': {ex.Message}");
            }
        }

        tx.Commit();

        return new
        {
            status         = "done",
            template_used  = template?.Name ?? "(none — removed)",
            applied_count  = applied.Count,
            applied,
            warnings = warnings.Count > 0 ? warnings : null
        };
    }
}
