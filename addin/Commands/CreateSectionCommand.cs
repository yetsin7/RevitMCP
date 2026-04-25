using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una sección entre dos puntos (mm) en planta. Define el cuadro de
/// sección (BoundingBoxXYZ) con orientación derivada de la línea entre
/// los puntos y profundidad opcional.
/// </summary>
public sealed class CreateSectionCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_section";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var x1 = arguments.GetProperty("x1_mm").GetDouble() / MillimetersPerFoot;
        var y1 = arguments.GetProperty("y1_mm").GetDouble() / MillimetersPerFoot;
        var x2 = arguments.GetProperty("x2_mm").GetDouble() / MillimetersPerFoot;
        var y2 = arguments.GetProperty("y2_mm").GetDouble() / MillimetersPerFoot;
        var depthMm = arguments.TryGetProperty("depth_mm", out var d) ? d.GetDouble() : 5000.0;
        var heightMm = arguments.TryGetProperty("height_mm", out var h) ? h.GetDouble() : 5000.0;

        var sectionType = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
            .FirstOrDefault(t => t.ViewFamily == ViewFamily.Section)
            ?? throw new InvalidOperationException("No Section ViewFamilyType available.");

        var p1 = new XYZ(x1, y1, 0);
        var p2 = new XYZ(x2, y2, 0);
        if (p1.IsAlmostEqualTo(p2))
        {
            throw new ArgumentException("Section points must be different.");
        }
        var midpoint = (p1 + p2) * 0.5;
        var lineDir = (p2 - p1).Normalize();
        var viewDir = new XYZ(-lineDir.Y, lineDir.X, 0);
        var up = XYZ.BasisZ;
        var right = lineDir;
        var halfLength = (p2 - p1).GetLength() * 0.5;

        var box = new BoundingBoxXYZ
        {
            Transform = Transform.Identity
        };
        box.Transform.Origin = midpoint;
        box.Transform.BasisX = right;
        box.Transform.BasisY = up;
        box.Transform.BasisZ = viewDir;
        box.Min = new XYZ(-halfLength, 0, -depthMm / MillimetersPerFoot);
        box.Max = new XYZ(halfLength, heightMm / MillimetersPerFoot, 0);

        ViewSection section;
        using (var tx = new Transaction(doc, "MCP — Create Section"))
        {
            tx.Start();
            section = ViewSection.CreateSection(doc, sectionType.Id, box);
            tx.Commit();
        }

        return new { status = "created", view_id = section.Id.Value, name = section.Name };
    }
}
