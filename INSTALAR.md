# Guía de instalación

Tres pasos: instala el add-in de Revit, compila el servidor MCP y conéctalo a tu cliente IA.

## Requisitos previos

- Windows + **Autodesk Revit 2027** instalado
- **.NET 10 SDK** (ejecuta `dotnet --version`; debe mostrar `10.x`)
- **Node.js 20+** (ejecuta `node --version`)

## Paso 1 — Compilar e instalar el add-in de Revit

Desde la raíz del proyecto:

```bash
cd addin
dotnet build -c Release
```

El target de MSBuild `DeployAddin` copia automáticamente tanto la DLL compilada como `RevitMcp.addin` a:

```
%AppData%\Autodesk\Revit\Addins\2027\
```

Reinicia Revit. El add-in se cargará al arrancar y comenzará a escuchar en `http://127.0.0.1:8765`.

Si Revit muestra un diálogo de *Add-ins pendientes* la primera vez, márcalo como *Cargar siempre*.

## Paso 2 — Compilar el servidor MCP

```bash
cd server
npm install
npm run build
```

Genera `server/dist/index.js`, el binario que tu cliente IA ejecutará por stdio.

Prueba rápida (Revit debe estar en ejecución):

```bash
node dist/index.js
```

Se bloqueará esperando datos en stdin — eso es correcto; el cliente MCP proporciona el tráfico JSON-RPC. Presiona Ctrl+C para salir.

## Paso 3 — Conectar el servidor MCP a tu cliente IA

### Claude Desktop

Edita `%AppData%\Claude\claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "revit": {
      "command": "node",
      "args": ["C:\\Dev\\Revit-MCP\\server\\dist\\index.js"]
    }
  }
}
```

Cierra completamente Claude Desktop y vuelve a abrirlo.

### Claude Code (CLI)

```bash
claude mcp add --transport stdio revit -- node C:\Dev\Revit-MCP\server\dist\index.js
```

Usa `--scope project` para compartirlo vía `.mcp.json` en el repositorio, o `--scope user` para que esté disponible en todos los proyectos.

### OpenAI Agents SDK (Python)

```python
from agents import Agent, Runner
from agents.mcp import MCPServerStdio

async with MCPServerStdio(
    name="Revit",
    params={"command": "node", "args": ["C:\\Dev\\Revit-MCP\\server\\dist\\index.js"]},
) as revit:
    agent = Agent(name="Arquitecto", mcp_servers=[revit])
    result = await Runner.run(agent, "Crea un muro de 5 metros en el origen.")
    print(result.final_output)
```

### Ollama vía mcphost

Archivo `%USERPROFILE%\.mcphost.json`:

```json
{
  "mcpServers": {
    "revit": {
      "command": "node",
      "args": ["C:\\Dev\\Revit-MCP\\server\\dist\\index.js"]
    }
  }
}
```

Ejecuta con un modelo con soporte de herramientas:

```bash
mcphost -m ollama:qwen2.5-coder:14b
```

## Solución de problemas

**El add-in no carga.** Verifica que la DLL y el `.addin` estén en `%AppData%\Autodesk\Revit\Addins\2027\`. Revit mostrará errores al arrancar si el ensamblado no se puede cargar — revisa el diario de Revit en `%LocalAppData%\Autodesk\Revit\Autodesk Revit 2027\Journals\`.

**El cliente MCP muestra "No se pudo llegar al add-in de Revit en localhost:8765".** Revit no está en ejecución, el add-in no cargó o hay otro proceso usando ese puerto. Confirma con `Get-NetTCPConnection -LocalPort 8765` en PowerShell.

**`create_wall` falla con "No hay documento activo".** Abre o crea un proyecto primero (usa las herramientas `new_project` u `open_project`).

**Error de compilación que menciona RevitAPI.dll.** `RevitMcp.AddIn.csproj` busca Revit en `%ProgramW6432%\Autodesk\Revit 2027\`. Si lo instalaste en otra ruta, edita la propiedad `<RevitInstallPath>` en el `.csproj`.
