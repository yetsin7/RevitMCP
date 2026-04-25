using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Asigna un material a un elemento. Si el elemento es un host (muro,
/// piso, cubierta, cielo) y se indica <c>layer_index</c>, asigna el
/// material a esa capa del tipo compuesto. Si no, lo asigna como
/// material principal/override del elemento.
/// </summary>
public sealed class AssignMaterialToElementCommand : IRevitCommand
{
    public string Name => "assign_material_to_element";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elementId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var materialId = new ElementId(arguments.GetProperty("material_id").GetInt64());
        var layerIndex = arguments.TryGetProperty("layer_index", out var li) ? li.GetInt32() : (int?)null;

        var element = doc.GetElement(elementId)
            ?? throw new InvalidOperationException($"Element {elementId.Value} not found.");
        if (doc.GetElement(materialId) is not Material)
        {
            throw new InvalidOperationException($"Element {materialId.Value} is not a Material.");
        }

        using var tx = new Transaction(doc, "MCP — Assign Material");
        tx.Start();

        if (layerIndex.HasValue && element is HostObject host)
        {
            var typeId = host.GetTypeId();
            if (doc.GetElement(typeId) is HostObjAttributes hostType)
            {
                var compound = hostType.GetCompoundStructure();
                if (compound is null)
                {
                    tx.RollBack();
                    throw new InvalidOperationException("Host type has no compound structure to edit.");
                }
                if (layerIndex.Value < 0 || layerIndex.Value >= compound.LayerCount)
                {
                    tx.RollBack();
                    throw new InvalidOperationException($"Layer index {layerIndex.Value} is out of range. Valid range: 0..{compound.LayerCount - 1}.");
                }
                compound.SetMaterialId(layerIndex.Value, materialId);
                hostType.SetCompoundStructure(compound);
                tx.Commit();
                return new
                {
                    status = "assigned_to_layer",
                    element_id = elementId.Value,
                    material_id = materialId.Value,
                    layer_index = layerIndex.Value,
                    label = ElementSummaryBuilder.BuildLabel(doc, element)
                };
            }
        }

        // Fallback: asignación por parámetro Material en la instancia/tipo.
        var matParam = element.LookupParameter("Material") ??
            element.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM) ??
            doc.GetElement(element.GetTypeId())?.LookupParameter("Material") ??
            doc.GetElement(element.GetTypeId())?.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
        if (matParam is null || matParam.IsReadOnly)
        {
            tx.RollBack();
            throw new InvalidOperationException("Element does not expose a writable 'Material' parameter.");
        }
        matParam.Set(materialId);
        tx.Commit();

        return new
        {
            status = "assigned",
            element_id = elementId.Value,
            material_id = materialId.Value,
            label = ElementSummaryBuilder.BuildLabel(doc, element)
        };
    }
}
