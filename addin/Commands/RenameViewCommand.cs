using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Renombra una vista por su ID. También permite cambiar el nombre de
/// una lámina (número y título). Parámetros: view_id (int), new_name
/// (string), new_number (string, solo aplica a láminas).
/// </summary>
public sealed class RenameViewCommand : IRevitCommand
{
    public string Name => "rename_view";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var viewId = new ElementId(arguments.GetProperty("view_id").GetInt64());
        var view   = doc.GetElement(viewId) as View
            ?? throw new InvalidOperationException($"Element {viewId.Value} is not a View.");

        var oldName = view.Name;

        using var tx = new Transaction(doc, "MCP — Rename View");
        tx.Start();

        if (arguments.TryGetProperty("new_name", out var nameProp))
        {
            var newName = nameProp.GetString()
                ?? throw new ArgumentException("new_name cannot be null.");
            view.Name = newName;
        }

        if (view is ViewSheet sheet && arguments.TryGetProperty("new_number", out var numProp))
        {
            var newNumber = numProp.GetString()
                ?? throw new ArgumentException("new_number cannot be null.");
            sheet.SheetNumber = newNumber;
        }

        tx.Commit();

        return new
        {
            status   = "renamed",
            view_id  = viewId.Value,
            old_name = oldName,
            new_name = view.Name
        };
    }
}
