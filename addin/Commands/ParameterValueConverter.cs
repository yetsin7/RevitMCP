using System.Text.Json;
using Autodesk.Revit.DB;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Convierte valores JSON a tipos de parámetro de Revit, incluyendo
/// conversión automática de milímetros a pies en parámetros de longitud.
/// </summary>
internal static class ParameterValueConverter
{
    private const double MillimetersPerFoot = 304.8;

    /// <summary>Aplica el valor al parámetro según su tipo de almacenamiento.</summary>
    public static void Apply(Parameter parameter, JsonElement value)
    {
        switch (parameter.StorageType)
        {
            case StorageType.String:
                parameter.Set(value.GetString() ?? string.Empty);
                return;
            case StorageType.Integer:
                parameter.Set(value.ValueKind == JsonValueKind.True ? 1 : value.ValueKind == JsonValueKind.False ? 0 : value.GetInt32());
                return;
            case StorageType.Double:
                parameter.Set(ConvertDouble(parameter, value));
                return;
            case StorageType.ElementId:
                parameter.Set(new ElementId(value.GetInt64()));
                return;
            default:
                throw new NotSupportedException($"Unsupported storage type: {parameter.StorageType}");
        }
    }

    /// <summary>
    /// Convierte números a unidades internas cuando el parámetro representa
    /// una longitud. Para el resto deja pasar el valor tal cual.
    /// </summary>
    private static double ConvertDouble(Parameter parameter, JsonElement value)
    {
        var raw = value.GetDouble();
        var spec = parameter.Definition?.GetDataType();
        if (spec == SpecTypeId.Length) return raw / MillimetersPerFoot;
        return raw;
    }
}
