using Autodesk.Revit.DB;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Utilidades para colocar elementos alojados sobre muros con puntos
/// coherentes respecto al eje del muro y su elevación base real.
/// </summary>
internal static class HostedPlacementUtils
{
    private const double MillimetersPerFoot = 304.8;

    /// <summary>
    /// Proyecta un punto XY sobre el eje del muro para evitar inserciones
    /// fuera del host cuando la IA pasa coordenadas aproximadas.
    /// </summary>
    public static XYZ ProjectPointToWall(Wall wall, double xMm, double yMm, double zOffsetMm = 0)
    {
        if (wall.Location is not LocationCurve lc)
        {
            throw new InvalidOperationException($"Wall {wall.Id.Value} has no usable LocationCurve.");
        }

        var curve = lc.Curve;
        var rawPoint = new XYZ(xMm / MillimetersPerFoot, yMm / MillimetersPerFoot, 0);
        var result = curve.Project(rawPoint)
            ?? throw new InvalidOperationException($"Could not project the point onto wall {wall.Id.Value}.");

        var projected = result.XYZPoint;
        var baseElevation = ResolveWallBaseElevation(wall);
        return new XYZ(projected.X, projected.Y, baseElevation + zOffsetMm / MillimetersPerFoot);
    }

    /// <summary>Intenta resolver la elevación base real del muro.</summary>
    private static double ResolveWallBaseElevation(Wall wall)
    {
        var baseOffset = wall.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET)?.AsDouble() ?? 0.0;
        if (wall.Document.GetElement(wall.LevelId) is Level level)
        {
            return level.Elevation + baseOffset;
        }
        return baseOffset;
    }
}
