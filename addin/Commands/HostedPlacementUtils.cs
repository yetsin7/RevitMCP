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
    /// Maneja muros con curvas en dirección inversa (X negativo) clampando
    /// el parámetro al rango [0,1] de la curva.
    /// </summary>
    public static XYZ ProjectPointToWall(Wall wall, double xMm, double yMm, double zOffsetMm = 0)
    {
        if (wall.Location is not LocationCurve lc)
            throw new InvalidOperationException($"Wall {wall.Id.Value} has no usable LocationCurve.");

        var curve = lc.Curve;
        var rawPoint = new XYZ(xMm / MillimetersPerFoot, yMm / MillimetersPerFoot, 0);

        // Intentar proyección normal
        IntersectionResult? result = null;
        try { result = curve.Project(rawPoint); } catch { /* manejar abajo */ }

        XYZ projected;
        if (result != null)
        {
            projected = result.XYZPoint;
        }
        else
        {
            // Fallback: evaluar en el parámetro más cercano dentro del rango de la curva
            var p0 = curve.GetEndPoint(0);
            var p1 = curve.GetEndPoint(1);
            var length = p0.DistanceTo(p1);
            if (length < 1e-9)
                throw new InvalidOperationException($"Wall {wall.Id.Value} curve has zero length.");

            var dir = (p1 - p0).Normalize();
            var v = rawPoint - p0;
            double dot = v.DotProduct(dir);
            dot = Math.Max(0, Math.Min(length, dot));
            projected = p0 + dir.Multiply(dot);
        }

        var baseElevation = ResolveWallBaseElevation(wall);
        return new XYZ(projected.X, projected.Y, baseElevation + zOffsetMm / MillimetersPerFoot);
    }

    /// <summary>Intenta resolver la elevación base real del muro.</summary>
    private static double ResolveWallBaseElevation(Wall wall)
    {
        var baseOffset = wall.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET)?.AsDouble() ?? 0.0;
        if (wall.Document.GetElement(wall.LevelId) is Level level)
            return level.Elevation + baseOffset;
        return baseOffset;
    }
}
