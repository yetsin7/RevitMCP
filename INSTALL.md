# Installation guide

Three steps: install the Revit add-in, build the MCP server, point your AI client at it.

## Prerequisites

- Windows + **Autodesk Revit 2027** installed
- **.NET 10 SDK** (`dotnet --version` should report `10.x`)
- **Node.js 20+** (`node --version`)

## 1 — Build and install the Revit add-in

From the project root:

```bash
cd addin
dotnet build -c Release
```

The `DeployAddin` MSBuild target automatically copies both the compiled DLL and `RevitMcp.addin` to:

```
%AppData%\Autodesk\Revit\Addins\2027\
```

Restart Revit. The add-in will load on startup and begin listening on `http://127.0.0.1:8765`. There's no UI button — Revit only knows about it because the manifest declared `Type="Application"`.

If Revit shows a *Pending Add-Ins* dialog the first time, mark it as *Always Load*.

## 2 — Build the MCP server

```bash
cd server
npm install
npm run build
```

Produces `server/dist/index.js`, the binary your AI client will spawn over stdio.

Quick smoke test (Revit must be running):

```bash
node dist/index.js
```

It will block reading from stdin — that's correct, an MCP client provides the JSON-RPC traffic. Press Ctrl+C.

## 3 — Wire the MCP server into your AI client

### Claude Desktop

Edit `%AppData%\Claude\claude_desktop_config.json`:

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

Fully quit and restart Claude Desktop.

### Claude Code (CLI)

```bash
claude mcp add --transport stdio revit -- node C:\Dev\Revit-MCP\server\dist\index.js
```

Use `--scope project` to share via `.mcp.json` in the repo, or `--scope user` to make it available across all projects.

### OpenAI Agents SDK (Python)

```python
from agents import Agent, Runner
from agents.mcp import MCPServerStdio

async with MCPServerStdio(
    name="Revit",
    params={"command": "node", "args": ["C:\\Dev\\Revit-MCP\\server\\dist\\index.js"]},
) as revit:
    agent = Agent(name="Architect", mcp_servers=[revit])
    result = await Runner.run(agent, "Crea un muro de 5 metros en el origen.")
    print(result.final_output)
```

### Ollama via mcphost

`%USERPROFILE%\.mcphost.json`:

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

Run with a tool-calling-capable model:

```bash
mcphost -m ollama:qwen2.5-coder:14b
```

## Troubleshooting

**Add-in does not load.** Check that the DLL and `.addin` ended up in `%AppData%\Autodesk\Revit\Addins\2027\`. Revit will show errors at startup if the assembly fails to load — check the Revit journal at `%LocalAppData%\Autodesk\Revit\Autodesk Revit 2027\Journals\`.

**MCP client shows "Could not reach Revit add-in on localhost:8765".** Revit isn't running, the add-in didn't load, or another process is bound to that port. Confirm with `Get-NetTCPConnection -LocalPort 8765` in PowerShell.

**`create_wall` fails with "No active document".** Open or create a project first (use the `new_project` or `open_project` tools).

**Build error referencing RevitAPI.dll.** `RevitMcp.AddIn.csproj` looks for Revit at `%ProgramW6432%\Autodesk\Revit 2027\`. If you installed elsewhere, edit the `<RevitInstallPath>` property.
