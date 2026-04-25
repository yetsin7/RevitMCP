using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una vista 3D isométrica del modelo. Es el caso más simple — para
/// cámaras en perspectiva con posición y objetivo específicos hay que
/// extender con <c>View3D.CreatePerspective</c>.
/// </summary>
public sealed class Create3DViewCommand : IRevitCommand
{
    public string Name => "create_3d_view";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var viewName = arguments.TryGetProperty("view_name", out var vn) ? vn.GetString() : null;

        var threeDType = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
            .FirstOrDefault(t => t.ViewFamily == ViewFamily.ThreeDimensional)
            ?? throw new InvalidOperationException("No 3D ViewFamilyType available.");

        View3D view;
        using (var tx = new Transaction(doc, "MCP — Create 3D View"))
        {
            tx.Start();
            view = View3D.CreateIsometric(doc, threeDType.Id);
            if (!string.IsNullOrWhiteSpace(viewName)) view.Name = viewName;
            tx.Commit();
        }

        return new { status = "created", view_id = view.Id.Value, name = view.Name };
    }
}
