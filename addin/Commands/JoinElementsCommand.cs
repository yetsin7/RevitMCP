using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Une o desune la geometría entre pares de elementos (Join Geometry).
/// Controla cómo se intersectan muros, suelos, columnas, vigas, etc.
///
/// Parámetros:
///   element_id_a (int)  — primer elemento.
///   element_id_b (int)  — segundo elemento.
///   action       (string, default "join") — "join" o "unjoin".
///   swap_order   (bool, default false) — intercambia el orden de corte.
/// </summary>
public sealed class JoinElementsCommand : IRevitCommand
{
    public string Name => "join_elements";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var idA = new ElementId(arguments.GetProperty("element_id_a").GetInt64());
        var idB = new ElementId(arguments.GetProperty("element_id_b").GetInt64());

        var elemA = doc.GetElement(idA) ?? throw new InvalidOperationException($"Element {idA.Value} not found.");
        var elemB = doc.GetElement(idB) ?? throw new InvalidOperationException($"Element {idB.Value} not found.");

        var action    = arguments.TryGetProperty("action",     out var ap) ? ap.GetString() ?? "join" : "join";
        bool swapOrder = arguments.TryGetProperty("swap_order", out var sop) && sop.GetBoolean();

        using var tx = new Transaction(doc, "MCP — Join Elements");
        tx.Start();

        if (action.Equals("unjoin", StringComparison.OrdinalIgnoreCase))
        {
            if (JoinGeometryUtils.AreElementsJoined(doc, elemA, elemB))
                JoinGeometryUtils.UnjoinGeometry(doc, elemA, elemB);
        }
        else
        {
            if (!JoinGeometryUtils.AreElementsJoined(doc, elemA, elemB))
                JoinGeometryUtils.JoinGeometry(doc, elemA, elemB);

            if (swapOrder && JoinGeometryUtils.AreElementsJoined(doc, elemA, elemB))
                JoinGeometryUtils.SwitchJoinOrder(doc, elemA, elemB);
        }

        tx.Commit();

        return new
        {
            status       = "done",
            action       = action,
            element_id_a = idA.Value,
            element_id_b = idB.Value,
            are_joined   = JoinGeometryUtils.AreElementsJoined(doc, elemA, elemB)
        };
    }
}
