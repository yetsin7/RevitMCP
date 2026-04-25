using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Crea una cota lineal alineada en la vista activa, entre dos o más
/// elementos referenciados por id. Toma la "primera" referencia geométrica
/// de cada elemento (típicamente la línea de centro en el caso de muros).
/// Para cotas más sofisticadas (a caras específicas) hace falta extender.
/// </summary>
public sealed class CreateDimensionCommand : IRevitCommand
{
    private const double MillimetersPerFoot = 304.8;

    public string Name => "create_dimension";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;

        var ids = arguments.GetProperty("element_ids").EnumerateArray()
            .Select(e => new ElementId(e.GetInt64())).ToList();
        if (ids.Count < 2)
        {
            throw new ArgumentException("At least 2 element_ids are required.");
        }

        var view = uiDoc.ActiveView;
        if (!view.CanBePrinted)
        {
            throw new InvalidOperationException("Active view does not support dimensions. Switch to a plan or section view.");
        }

        var refArray = new ReferenceArray();
        var anchorPoints = new List<XYZ>();
        foreach (var id in ids)
        {
            var element = doc.GetElement(id)
                ?? throw new InvalidOperationException($"Element {id.Value} not found.");
            var (reference, point) = ResolvePrimaryReference(element)
                ?? throw new InvalidOperationException($"Cannot derive a dimension reference from element {id.Value}.");
            refArray.Append(reference);
            anchorPoints.Add(point);
        }

        // Línea sobre la que se dibuja la cota: paralela al primer segmento, desfasada 1m.
        var first = anchorPoints.First();
        var last = anchorPoints.Last();
        var direction = (last - first).Normalize();
        var perpendicular = new XYZ(-direction.Y, direction.X, 0).Normalize();
        var offset = 1000.0 / MillimetersPerFoot;
        var dimensionLine = Line.CreateBound(first + perpendicular * offset, last + perpendicular * offset);

        Dimension dimension;
        using (var tx = new Transaction(doc, "MCP — Create Dimension"))
        {
            tx.Start();
            dimension = doc.Create.NewDimension(view, dimensionLine, refArray);
            tx.Commit();
        }

        return new { status = "created", dimension_id = dimension.Id.Value, value_mm = dimension.Value * MillimetersPerFoot };
    }

    /// <summary>
    /// Devuelve una referencia geométrica representativa del elemento. Para
    /// elementos basados en curva (muros, vigas) usa la referencia de la
    /// curva de ubicación. Si la referencia es nula, retorna null y el
    /// caller falla con mensaje claro — Revit no siempre expone Reference
    /// fuera de un cómputo de geometría con vista activa.
    /// </summary>
    private static (Reference reference, XYZ point)? ResolvePrimaryReference(Element element)
    {
        if (element.Location is LocationCurve lc && lc.Curve.Reference is not null)
        {
            return (lc.Curve.Reference, lc.Curve.Evaluate(0.5, true));
        }
        if (element is Wall wall && wall.Location is LocationCurve wallCurve)
        {
            var faceReference = HostObjectUtils.GetSideFaces(wall, ShellLayerType.Exterior).FirstOrDefault()
                ?? HostObjectUtils.GetSideFaces(wall, ShellLayerType.Interior).FirstOrDefault();
            if (faceReference is not null)
            {
                return (faceReference, wallCurve.Curve.Evaluate(0.5, true));
            }
        }
        if (element.Location is LocationPoint lp)
        {
            // Para instancias puntuales no podemos generar una Reference de cota
            // sin computar geometría con vista. Eso es un caso a extender.
            return null;
        }
        return null;
    }
}
