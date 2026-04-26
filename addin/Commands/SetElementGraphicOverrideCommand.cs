using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Sobreescribe la apariencia gráfica de elementos en una vista.
/// Permite cambiar color de líneas, color de relleno, transparencia
/// y patrón de relleno de elementos específicos.
///
/// Parámetros:
///   view_id       (int) — vista donde aplicar la sobreescritura.
///   element_ids   (array de int) — elementos a modificar.
///   line_color    ({r,g,b}) — color de líneas (0-255).
///   surface_color ({r,g,b}) — color de superficie.
///   transparency  (int 0-100) — transparencia de superficie.
///   reset         (bool, default false) — eliminar sobreescrituras.
/// </summary>
public sealed class SetElementGraphicOverrideCommand : IRevitCommand
{
    public string Name => "set_element_graphic_override";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var viewId = new ElementId(arguments.GetProperty("view_id").GetInt64());
        var view   = doc.GetElement(viewId) as View
            ?? throw new InvalidOperationException($"Element {viewId.Value} is not a View.");

        if (!arguments.TryGetProperty("element_ids", out var idsEl) ||
            idsEl.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("'element_ids' array is required.");

        var elementIds = idsEl.EnumerateArray()
            .Select(e => new ElementId(e.GetInt64()))
            .ToList();

        bool reset = arguments.TryGetProperty("reset", out var rp) && rp.GetBoolean();

        var settings = new OverrideGraphicSettings();

        if (!reset)
        {
            if (arguments.TryGetProperty("line_color", out var lcp))
            {
                var color = ParseColor(lcp);
                settings.SetProjectionLineColor(color);
                settings.SetCutLineColor(color);
            }

            if (arguments.TryGetProperty("surface_color", out var scp))
            {
                var color = ParseColor(scp);
                settings.SetSurfaceForegroundPatternColor(color);
                settings.SetCutForegroundPatternColor(color);
            }

            if (arguments.TryGetProperty("transparency", out var tp))
            {
                settings.SetSurfaceTransparency(Math.Clamp(tp.GetInt32(), 0, 100));
            }
        }

        var applied  = new List<long>();
        var warnings = new List<string>();

        using var tx = new Transaction(doc, "MCP — Set Element Graphic Override");
        tx.Start();

        foreach (var id in elementIds)
        {
            try
            {
                view.SetElementOverrides(id, reset ? new OverrideGraphicSettings() : settings);
                applied.Add(id.Value);
            }
            catch (Exception ex) { warnings.Add($"{id.Value}: {ex.Message}"); }
        }

        tx.Commit();

        return new
        {
            status       = "done",
            view_id      = viewId.Value,
            applied      = applied.Count,
            element_ids  = applied,
            action       = reset ? "reset" : "overridden",
            warnings     = warnings.Count > 0 ? warnings : null
        };
    }

    private static Color ParseColor(JsonElement e) =>
        new Color(
            (byte)e.GetProperty("r").GetInt32(),
            (byte)e.GetProperty("g").GetInt32(),
            (byte)e.GetProperty("b").GetInt32());
}
