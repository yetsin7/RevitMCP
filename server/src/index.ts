#!/usr/bin/env node
/**
 * Punto de entrada del servidor MCP. Registra todas las herramientas
 * (tools) que se exponen al cliente IA y las conecta al add-in de Revit
 * vía HTTP local. Usa transporte stdio, compatible con Claude Desktop,
 * Claude Code, OpenAI Agents SDK y mcphost de Ollama.
 */

import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";

import { RevitClient } from "./revit-client.js";
import { launchRevit } from "./revit-launch.js";

const client = new RevitClient();

const server = new McpServer({
  name: "revit-mcp",
  version: "0.1.0",
});

/** Convierte un resultado del add-in en el formato de respuesta MCP. */
function asTextContent(result: unknown) {
  return {
    content: [{ type: "text" as const, text: JSON.stringify(result, null, 2) }],
  };
}

server.tool(
  "ping",
  "Verifica que Revit y el add-in estén respondiendo. Devuelve la versión de Revit y el documento activo.",
  {},
  async () => asTextContent(await client.execute("ping")),
);

server.tool(
  "launch_revit",
  "Lanza Revit si no está corriendo y espera a que el add-in esté listo.",
  {
    version: z.string().optional().describe("Versión de Revit a lanzar (por defecto 2027)."),
  },
  async ({ version }) => {
    const launched = launchRevit(version);
    const ready = await client.waitUntilReady();
    return asTextContent({ launched, ready });
  },
);

server.tool(
  "list_templates",
  "Lista las plantillas .rte disponibles en la instalación de Revit.",
  {},
  async () => asTextContent(await client.execute("list_templates")),
);

server.tool(
  "list_levels",
  "Lista los niveles del documento activo de Revit, ordenados por elevación.",
  {},
  async () => asTextContent(await client.execute("list_levels")),
);

server.tool(
  "new_project",
  "Crea un nuevo proyecto desde una plantilla y lo abre en Revit.",
  {
    template_path: z
      .string()
      .optional()
      .describe("Ruta absoluta a una plantilla .rte. Si se omite, usa la plantilla por defecto de Revit."),
  },
  async ({ template_path }) => asTextContent(await client.execute("new_project", { template_path })),
);

server.tool(
  "open_project",
  "Abre un archivo .rvt existente y lo activa en Revit.",
  {
    path: z.string().describe("Ruta absoluta al archivo .rvt."),
  },
  async ({ path }) => asTextContent(await client.execute("open_project", { path })),
);

server.tool(
  "create_wall",
  "Crea un muro recto entre dos puntos (mm) sobre un nivel del documento activo.",
  {
    x1: z.number().describe("Coordenada X del punto inicial, en milímetros."),
    y1: z.number().describe("Coordenada Y del punto inicial, en milímetros."),
    x2: z.number().describe("Coordenada X del punto final, en milímetros."),
    y2: z.number().describe("Coordenada Y del punto final, en milímetros."),
    height_mm: z.number().optional().describe("Altura del muro en milímetros (por defecto 3000)."),
    level_name: z.string().optional().describe("Nombre del nivel; si se omite, usa el nivel más bajo."),
  },
  async (args) => asTextContent(await client.execute("create_wall", args)),
);

const transport = new StdioServerTransport();
await server.connect(transport);
