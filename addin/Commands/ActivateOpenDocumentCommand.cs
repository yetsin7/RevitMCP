using System.IO;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Activa un documento ya abierto en Revit cambiando a una vista grafica del
/// proyecto encontrado por ruta, titulo o nombre parcial.
/// </summary>
public sealed class ActivateOpenDocumentCommand : IRevitCommand
{
    public string Name => "activate_open_document";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var target = ReadTarget(arguments);
        var viewName = arguments.TryGetProperty("view_name", out var vp) ? vp.GetString() : null;

        var docs = application.Application.Documents.Cast<Document>().ToList();
        var doc = ResolveDocument(docs, target)
            ?? throw new InvalidOperationException($"No open document matches '{target}'. Use list_open_documents first.");

        var activeDoc = application.ActiveUIDocument?.Document;
        var view = ResolveView(doc, viewName)
            ?? throw new InvalidOperationException($"Document '{doc.Title}' has no graphical view available to activate.");

        var uidoc = new UIDocument(doc);
        uidoc.RequestViewChange(view);

        return new
        {
            status = activeDoc is not null && doc.Equals(activeDoc) ? "already_active" : "activation_requested",
            title = doc.Title,
            path = doc.PathName,
            view_id = view.Id.Value,
            view_name = view.Name,
            note = "Revit applies RequestViewChange asynchronously; call ping after a moment to confirm the active document."
        };
    }

    private static string ReadTarget(JsonElement arguments)
    {
        foreach (var key in new[] { "path", "title", "name" })
        {
            if (arguments.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.String)
            {
                var value = p.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }
        }

        throw new ArgumentException("Provide 'path', 'title', or 'name'.");
    }

    private static Document? ResolveDocument(IEnumerable<Document> docs, string target)
    {
        var normalizedTarget = NormalizePath(target);

        return docs.FirstOrDefault(doc =>
                !string.IsNullOrWhiteSpace(doc.PathName)
                && string.Equals(NormalizePath(doc.PathName), normalizedTarget, StringComparison.OrdinalIgnoreCase))
            ?? docs.FirstOrDefault(doc =>
                string.Equals(doc.Title, target, StringComparison.OrdinalIgnoreCase))
            ?? docs.FirstOrDefault(doc =>
                doc.Title.Contains(target, StringComparison.OrdinalIgnoreCase))
            ?? docs.FirstOrDefault(doc =>
                !string.IsNullOrWhiteSpace(doc.PathName)
                && Path.GetFileNameWithoutExtension(doc.PathName).Contains(target, StringComparison.OrdinalIgnoreCase));
    }

    private static View? ResolveView(Document doc, string? viewName)
    {
        var views = new FilteredElementCollector(doc)
            .OfClass(typeof(View))
            .Cast<View>()
            .Where(IsActivatableView)
            .ToList();

        if (!string.IsNullOrWhiteSpace(viewName))
        {
            var named = views.FirstOrDefault(v => string.Equals(v.Name, viewName, StringComparison.OrdinalIgnoreCase))
                ?? views.FirstOrDefault(v => v.Name.Contains(viewName, StringComparison.OrdinalIgnoreCase));
            if (named is not null) return named;
        }

        return views
            .OrderBy(v => v.ViewType == ViewType.FloorPlan ? 0 : 1)
            .ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private static bool IsActivatableView(View view)
    {
        if (view.IsTemplate) return false;

        return view.ViewType is ViewType.FloorPlan
            or ViewType.CeilingPlan
            or ViewType.ThreeD
            or ViewType.Elevation
            or ViewType.Section
            or ViewType.EngineeringPlan
            or ViewType.AreaPlan
            or ViewType.Detail
            or ViewType.DraftingView;
    }

    private static string NormalizePath(string path)
    {
        try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch { return path; }
    }
}
