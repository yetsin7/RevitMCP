# Revit MCP

Bridge that lets any MCP-compatible AI client (Claude Desktop, Claude Code, OpenAI Agents SDK, Ollama via mcphost) drive **Autodesk Revit 2027** through natural language.

## Architecture

```
AI client (Claude / OpenAI / Ollama)
        │  MCP protocol (stdio)
        ▼
server/        TypeScript MCP server
        │  HTTP localhost:8765
        ▼
addin/         C# Revit add-in
        │  ExternalEvent → main UI thread
        ▼
Revit 2027 API
```

Two pieces:

| Folder | Stack | Role |
|---|---|---|
| `addin/` | C# / .NET 10 / Revit 2027 SDK | Loads inside Revit, exposes a local HTTP API, executes commands on the UI thread via `ExternalEvent`. |
| `server/` | TypeScript / `@modelcontextprotocol/sdk` | Speaks MCP over stdio with the AI client, forwards calls to the add-in. |

## Available tools

| Tool | What it does |
|---|---|
| `ping` | Health check. Returns Revit version + active document. |
| `launch_revit` | Starts `Revit.exe` if not running. |
| `list_templates` | Lists `.rte` templates available on disk. |
| `new_project` | Creates a new project from a template. |
| `open_project` | Opens an existing `.rvt` file. |
| `list_levels` | Returns levels in the active document. |
| `create_wall` | Creates a wall between two points (mm) on a level. |

## Quick start

See [`INSTALL.md`](./INSTALL.md) for the full guide. Short version:

```bash
# 1. Build and install the Revit add-in
cd addin
dotnet build -c Release
# Build target auto-copies DLL + .addin to %AppData%\Autodesk\Revit\Addins\2027\

# 2. Build the MCP server
cd ../server
npm install
npm run build

# 3. Point your AI client at server/dist/index.js
```

Configuration snippets for Claude Desktop, Claude Code, OpenAI Agents SDK and mcphost are in [`INSTALL.md`](./INSTALL.md).
