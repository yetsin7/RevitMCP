using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Duplica una vista existente. Soporta los tres modos de Revit:
/// Duplicate (solo vista), DuplicateWithDetailing (con anotaciones),
/// DuplicateAsDependent (como vista dependiente).
///
/// Parámetros:
///   view_id    (int) — vista a duplicar.
///   new_name   (string, opcional) — nombre de la copia.
///   mode       (string, default "WithDetailing") — "Simple","WithDetailing","AsDependent".
/// </summary>
public sealed class DuplicateViewCommand : IRevitCommand
{
    public string Name => "duplicate_view";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var viewId = new ElementId(arguments.GetProperty("view_id").GetInt64());
        var view   = doc.GetElement(viewId) as View
            ?? throw new InvalidOperationException($"Element {viewId.Value} is not a View.");

        var modeStr = arguments.TryGetProperty("mode", out var mp) ? mp.GetString() ?? "WithDetailing" : "WithDetailing";
        var mode    = modeStr.ToLowerInvariant() switch
        {
            "simple"         => ViewDuplicateOption.Duplicate,
            "asDependent"    => ViewDuplicateOption.AsDependent,
            "asdependent"    => ViewDuplicateOption.AsDependent,
            _                => ViewDuplicateOption.WithDetailing
        };

        ElementId newId;
        using (var tx = new Transaction(doc, "MCP — Duplicate View"))
        {
            tx.Start();
            newId = view.Duplicate(mode);
            tx.Commit();
        }

        var newView = doc.GetElement(newId) as View;

        if (arguments.TryGetProperty("new_name", out var nnp) && nnp.GetString() is string newName)
        {
            using var tx2 = new Transaction(doc, "MCP — Rename Duplicated View");
            tx2.Start();
            newView!.Name = newName;
            tx2.Commit();
        }

        return new
        {
            status       = "duplicated",
            source_id    = viewId.Value,
            source_name  = view.Name,
            new_id       = newId.Value,
            new_name     = newView?.Name ?? "",
            mode         = modeStr
        };
    }
}
