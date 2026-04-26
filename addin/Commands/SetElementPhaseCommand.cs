using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Asigna la fase de creación y/o demolición a un elemento.
/// Útil para proyectos de reforma o análisis por fases.
///
/// Parámetros:
///   element_id      (int)    — ID del elemento.
///   phase_created   (string, opcional) — nombre de la fase de creación.
///   phase_demolished(string, opcional) — nombre de la fase de demolición.
/// </summary>
public sealed class SetElementPhaseCommand : IRevitCommand
{
    public string Name => "set_element_phase";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var elemId = new ElementId(arguments.GetProperty("element_id").GetInt64());
        var elem   = doc.GetElement(elemId)
            ?? throw new InvalidOperationException($"Element {elemId.Value} not found.");

        // Obtener fases del proyecto
        var phases = new FilteredElementCollector(doc)
            .OfClass(typeof(Phase))
            .Cast<Phase>()
            .ToDictionary(p => p.Name, p => p, StringComparer.OrdinalIgnoreCase);

        using var tx = new Transaction(doc, "MCP — Set Element Phase");
        tx.Start();

        if (arguments.TryGetProperty("phase_created", out var pcp) && pcp.GetString() is string pcName)
        {
            if (!phases.TryGetValue(pcName, out var phase))
                throw new ArgumentException($"Phase '{pcName}' not found.");
            elem.get_Parameter(BuiltInParameter.PHASE_CREATED)?.Set(phase.Id);
        }

        if (arguments.TryGetProperty("phase_demolished", out var pdp) && pdp.GetString() is string pdName)
        {
            if (!phases.TryGetValue(pdName, out var phase))
                throw new ArgumentException($"Phase '{pdName}' not found.");
            elem.get_Parameter(BuiltInParameter.PHASE_DEMOLISHED)?.Set(phase.Id);
        }

        tx.Commit();

        var phaseCreated    = doc.GetElement(elem.get_Parameter(BuiltInParameter.PHASE_CREATED)?.AsElementId() ?? ElementId.InvalidElementId) as Phase;
        var phaseDemolished = doc.GetElement(elem.get_Parameter(BuiltInParameter.PHASE_DEMOLISHED)?.AsElementId() ?? ElementId.InvalidElementId) as Phase;

        return new
        {
            status            = "updated",
            element_id        = elemId.Value,
            phase_created     = phaseCreated?.Name ?? "",
            phase_demolished  = phaseDemolished?.Name ?? ""
        };
    }
}
