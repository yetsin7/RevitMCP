using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Configura las opciones de visualización de gráficos de la vista activa o
/// de una vista indicada: estilo visual, intensidades de luz/sombra, sombras
/// solares, fondo degradado o cielo, líneas de croquis, atenuación lejana,
/// suavizado, siluetas, transparencia y exposición fotográfica.
/// Parámetros: view_id, display_style, detail_level, sun_intensity,
///   shadow_intensity, cast_shadows, background (gradient|sky|none),
///   sky_color, horizon_color, ground_color, sketchy_lines, sketchy_jitter,
///   sketchy_extension, depth_cueing, transparency, smooth_edges,
///   silhouettes, activate,
///   annotation_categories (object: {"CategoryName": true/false}) — visibilidad por categoría.
/// </summary>
public sealed class ConfigureViewGraphicsCommand : IRevitCommand
{
    public string Name => "configure_view_graphics";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var uiDoc = application.ActiveUIDocument
            ?? throw new InvalidOperationException("No active document.");
        var doc = uiDoc.Document;

        // Resolver vista: por ID o la vista activa
        View view;
        if (arguments.TryGetProperty("view_id", out var vidProp))
        {
            view = doc.GetElement(new ElementId(vidProp.GetInt64())) as View
                ?? throw new ArgumentException($"El elemento {vidProp.GetInt64()} no es una vista.");
        }
        else
        {
            view = uiDoc.ActiveView;
        }

        var changes = new List<string>();

        using (var tx = new Transaction(doc, "MCP — Configure View Graphics"))
        {
            tx.Start();

            // Estilo visual (Wireframe, HiddenLine, Shading, ShadingWithEdges, Rendering, etc.)
            if (arguments.TryGetProperty("display_style", out var dsProp))
            {
                var styleStr = dsProp.GetString() ?? "ShadingWithEdges";
                if (Enum.TryParse<DisplayStyle>(styleStr, ignoreCase: true, out var style))
                {
                    view.DisplayStyle = style;
                    changes.Add($"display_style={style}");
                }
            }

            // Nivel de detalle
            if (arguments.TryGetProperty("detail_level", out var dlProp))
            {
                var dlStr = dlProp.GetString() ?? "Medium";
                if (Enum.TryParse<ViewDetailLevel>(dlStr, ignoreCase: true, out var dl))
                {
                    view.DetailLevel = dl;
                    changes.Add($"detail_level={dl}");
                }
            }

            // Intensidad de luz solar (0-100, slider "Sol")
            if (arguments.TryGetProperty("sun_intensity", out var sunProp))
            {
                view.SunlightIntensity = Clamp(sunProp.GetInt32(), 0, 100);
                changes.Add($"sun_intensity={view.SunlightIntensity}");
            }

            // Intensidad de sombras (0-100, slider "Sombras")
            if (arguments.TryGetProperty("shadow_intensity", out var shProp))
            {
                view.ShadowIntensity = Clamp(shProp.GetInt32(), 0, 100);
                changes.Add($"shadow_intensity={view.ShadowIntensity}");
            }

            // Proyectar sombras solares (activa modo StillImage para el sol)
            if (arguments.TryGetProperty("cast_shadows", out var csProp))
            {
                var sunSettings = view.SunAndShadowSettings;
                if (sunSettings != null)
                {
                    sunSettings.SunAndShadowType = csProp.GetBoolean()
                        ? SunAndShadowType.StillImage
                        : SunAndShadowType.Lighting;
                    changes.Add($"cast_shadows={csProp.GetBoolean()}");
                }
            }

            // Transparencia del modelo (0-100)
            if (arguments.TryGetProperty("transparency", out var transProp))
            {
                var model = view.GetViewDisplayModel();
                model.Transparency = Clamp(transProp.GetInt32(), 0, 100);
                view.SetViewDisplayModel(model);
                changes.Add($"transparency={model.Transparency}");
            }

            // Suavizado de aristas / anti-aliasing
            if (arguments.TryGetProperty("smooth_edges", out var smProp))
            {
                var model = view.GetViewDisplayModel();
                model.SmoothEdges = smProp.GetBoolean();
                view.SetViewDisplayModel(model);
                changes.Add($"smooth_edges={model.SmoothEdges}");
            }

            // Siluetas (requiere un line style válido; solo desactiva, nunca activa sin ID)
            if (arguments.TryGetProperty("silhouettes", out var silProp) && !silProp.GetBoolean())
            {
                try
                {
                    var model = view.GetViewDisplayModel();
                    model.EnableSilhouettes = false;
                    view.SetViewDisplayModel(model);
                    changes.Add("silhouettes=false");
                }
                catch { /* no disponible en esta vista */ }
            }

            // Fondo: gradient, sky, none
            if (arguments.TryGetProperty("background", out var bgProp))
            {
                var bgStr = bgProp.GetString()?.ToLowerInvariant() ?? "gradient";
                var skyC   = ParseColorArg(arguments, "sky_color",     new Color(189, 209, 208));
                var horizC = ParseColorArg(arguments, "horizon_color", new Color(242, 242, 242));
                var gndC   = ParseColorArg(arguments, "ground_color",  new Color(165, 165, 165));

                var bg = bgStr switch
                {
                    "gradient" or "degradado" => ViewDisplayBackground.CreateGradient(skyC, horizC, gndC),
                    "sky"      or "cielo"     => ViewDisplayBackground.CreateSky(),
                    _                         => ViewDisplayBackground.CreateGradient(skyC, horizC, gndC),
                };
                view.SetBackground(bg);
                changes.Add($"background={bgStr}");
            }
            else if (arguments.TryGetProperty("sky_color", out _) ||
                     arguments.TryGetProperty("horizon_color", out _) ||
                     arguments.TryGetProperty("ground_color", out _))
            {
                // Colores pedidos sin especificar tipo → actualiza degradado
                var skyC   = ParseColorArg(arguments, "sky_color",     new Color(189, 209, 208));
                var horizC = ParseColorArg(arguments, "horizon_color", new Color(242, 242, 242));
                var gndC   = ParseColorArg(arguments, "ground_color",  new Color(165, 165, 165));
                view.SetBackground(ViewDisplayBackground.CreateGradient(skyC, horizC, gndC));
                changes.Add("background_colors=updated");
            }

            // Líneas de croquis (sketchy lines)
            if (arguments.TryGetProperty("sketchy_lines", out var skProp) ||
                arguments.TryGetProperty("sketchy_jitter", out _)         ||
                arguments.TryGetProperty("sketchy_extension", out _))
            {
                var sk = view.GetSketchyLines();
                if (arguments.TryGetProperty("sketchy_lines", out var skEnable))
                    sk.EnableSketchyLines = skEnable.GetBoolean();
                if (arguments.TryGetProperty("sketchy_jitter", out var skJ))
                    sk.Jitter = Clamp(skJ.GetInt32(), 0, 10);
                if (arguments.TryGetProperty("sketchy_extension", out var skE))
                    sk.Extension = Clamp(skE.GetInt32(), 0, 10);
                view.SetSketchyLines(sk);
                changes.Add("sketchy_lines=updated");
            }

            // Atenuación lejana (depth cueing) — no disponible en vistas de perspectiva
            if (arguments.TryGetProperty("depth_cueing", out var dcProp))
            {
                try
                {
                    if (view.CanUseDepthCueing())
                    {
                        var dc = view.GetDepthCueing();
                        dc.EnableDepthCueing = dcProp.GetBoolean();
                        view.SetDepthCueing(dc);
                        changes.Add($"depth_cueing={dc.EnableDepthCueing}");
                    }
                    else
                    {
                        changes.Add("depth_cueing=skipped (not supported by view type)");
                    }
                }
                catch { changes.Add("depth_cueing=skipped"); }
            }

            // Visibilidad de categorías por vista (annotation_categories / model_categories)
            if (arguments.TryGetProperty("annotation_categories", out var catsProp))
            {
                foreach (var cat in catsProp.EnumerateObject())
                {
                    var catName = cat.Name;
                    var visible = cat.Value.GetBoolean();
                    Category? found = null;
                    foreach (Category c in doc.Settings.Categories)
                    {
                        if (string.Equals(c.Name, catName, StringComparison.OrdinalIgnoreCase))
                        { found = c; break; }
                        foreach (Category sub in c.SubCategories)
                            if (string.Equals(sub.Name, catName, StringComparison.OrdinalIgnoreCase))
                            { found = sub; break; }
                        if (found is not null) break;
                    }
                    if (found is not null && view.CanCategoryBeHidden(found.Id))
                    {
                        view.SetCategoryHidden(found.Id, !visible);
                        changes.Add($"category_{catName}={visible}");
                    }
                }
            }

            tx.Commit();
        }

        // Activar la vista si se pide (fuera de transacción)
        var activate = !arguments.TryGetProperty("activate", out var aProp) || aProp.GetBoolean();
        if (activate)
        {
            uiDoc.RequestViewChange(view);
            changes.Add("activated=true");
        }

        return new
        {
            status    = "configured",
            view_id   = view.Id.Value,
            view_name = view.Name,
            changes
        };
    }

    // Parsea color de los argumentos o devuelve el color por defecto
    private static Color ParseColorArg(JsonElement args, string key, Color fallback)
    {
        if (!args.TryGetProperty(key, out var prop)) return fallback;
        return ParseColor(prop.GetString()) ?? fallback;
    }

    // Parsea "R,G,B" o "#RRGGBB" a Revit Color
    private static Color? ParseColor(string? colorStr)
    {
        if (string.IsNullOrWhiteSpace(colorStr)) return null;
        colorStr = colorStr.Trim();
        if (colorStr.StartsWith('#') && colorStr.Length == 7)
        {
            return new Color(
                Convert.ToByte(colorStr.Substring(1, 2), 16),
                Convert.ToByte(colorStr.Substring(3, 2), 16),
                Convert.ToByte(colorStr.Substring(5, 2), 16));
        }
        var parts = colorStr.Split(',');
        if (parts.Length == 3 &&
            byte.TryParse(parts[0].Trim(), out var r) &&
            byte.TryParse(parts[1].Trim(), out var g) &&
            byte.TryParse(parts[2].Trim(), out var b))
            return new Color(r, g, b);
        return null;
    }

    private static int Clamp(int v, int min, int max) => Math.Max(min, Math.Min(max, v));
}
