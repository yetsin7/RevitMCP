@echo off
:: Compila y despliega el add-in. Usa --no-incremental para forzar rebuild
:: completo sin cache de MSBuild. Ejecutar con Revit CERRADO.

set PROJ=addin\RevitMcp.AddIn.csproj
set DST=%APPDATA%\Autodesk\Revit\Addins\2027

echo [1/2] Compilando sin cache...
dotnet build "%PROJ%" -c Release --no-incremental

echo.
echo [2/2] Verificando deploy en %DST%...
dir "%DST%\RevitMcp.AddIn.dll" | findstr /i "RevitMcp"

echo.
echo Listo. Abre Revit para cargar la version nueva.
pause
