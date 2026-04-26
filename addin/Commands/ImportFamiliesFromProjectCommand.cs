using System.IO;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Importa familias de puertas y ventanas (u otras categorías) desde un
/// proyecto .rvt existente al proyecto activo. Usa CopyElements entre
/// documentos para transferir los FamilySymbol sin necesidad de .rfa locales.
///
/// Parámetros: source_path (string) — ruta al .rvt fuente.
///             categories  (array de string, opcional) — categorías a importar;
///                          default ["Doors","Windows"].
/// </summary>
public sealed class ImportFamiliesFromProjectCommand : IRevitCommand
{
    public string Name => "import_families_from_project";

    private static readonly BuiltInCategory[] DefaultCategories =
    [
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Windows,
    ];

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var targetDoc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var sourcePath = arguments.GetProperty("source_path").GetString()
            ?? throw new ArgumentException("'source_path' es requerido.");

        if (!File.Exists(sourcePath))
            throw new FileNotFoundException($"Archivo fuente no encontrado: {sourcePath}");

        // Categorías a importar (por defecto puertas y ventanas)
        var categories = (ICollection<BuiltInCategory>)DefaultCategories;
        if (arguments.TryGetProperty("categories", out var catProp) && catProp.ValueKind == JsonValueKind.Array)
        {
            var parsed = new List<BuiltInCategory>();
            foreach (var item in catProp.EnumerateArray())
            {
                var catName = item.GetString() ?? "";
                if (Enum.TryParse<BuiltInCategory>("OST_" + catName, ignoreCase: true, out var bic))
                    parsed.Add(bic);
            }
            if (parsed.Count > 0) categories = parsed;
        }

        // Abre el proyecto fuente usando el overload simple de string
        Document sourceDoc;
        try
        {
            sourceDoc = application.Application.OpenDocumentFile(sourcePath);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"No se pudo abrir el archivo fuente: {ex.GetType().Name}: {ex.Message}");
        }

        var loaded  = new List<object>();
        var skipped = new List<string>();

        try
        {
            foreach (var bic in categories)
            {
                // Recolecta todos los FamilySymbol de esta categoría en el doc fuente
                var symbolIds = new FilteredElementCollector(sourceDoc)
                    .OfClass(typeof(FamilySymbol))
                    .OfCategory(bic)
                    .ToElementIds();

                if (symbolIds.Count == 0) continue;

                try
                {
                    using var tx = new Transaction(targetDoc, $"MCP — Import {bic} families");
                    tx.Start();

                    var copyOptions = new CopyPasteOptions();
                    copyOptions.SetDuplicateTypeNamesHandler(new OverwriteTypeHandler());

                    // Copia los tipos (FamilySymbol) del doc fuente al doc destino
                    ElementTransformUtils.CopyElements(
                        sourceDoc,
                        symbolIds,
                        targetDoc,
                        Transform.Identity,
                        copyOptions);

                    tx.Commit();

                    // Enumera los tipos que quedaron disponibles en el destino
                    var types = new FilteredElementCollector(targetDoc)
                        .OfClass(typeof(FamilySymbol))
                        .OfCategory(bic)
                        .Cast<FamilySymbol>()
                        .Select(s => new { id = s.Id.Value, name = $"{s.Family.Name} : {s.Name}" })
                        .ToList<object>();

                    loaded.Add(new { category = bic.ToString(), count = symbolIds.Count, types });
                }
                catch (Exception ex)
                {
                    skipped.Add($"{bic}: {ex.Message}");
                }
            }
        }
        finally
        {
            sourceDoc.Close(false);
        }

        return new
        {
            status        = "done",
            source        = sourcePath,
            loaded_count  = loaded.Count,
            skipped_count = skipped.Count,
            loaded,
            skipped
        };
    }

    // Handler de conflictos: siempre usa el tipo del documento fuente
    private sealed class OverwriteTypeHandler : IDuplicateTypeNamesHandler
    {
        public DuplicateTypeAction OnDuplicateTypeNamesFound(DuplicateTypeNamesHandlerArgs args)
            => DuplicateTypeAction.UseDestinationTypes;
    }
}
