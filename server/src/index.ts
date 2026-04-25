#!/usr/bin/env node
/**
 * Punto de entrada del servidor MCP. Bajo el patrón search + execute,
 * solo expone DOS herramientas al cliente IA: search_tools y
 * execute_tool. Las 51 herramientas reales viven en tools_catalog.json
 * y son descubiertas y disparadas dinámicamente.
 *
 * Esto evita context overload (51 schemas en cada request degradan
 * a la mayoría de modelos), mantiene los tokens bajos y permite
 * escalar el catálogo a miles sin penalización.
 */

import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";

import { RevitClient } from "./revit-client.js";
import { launchRevit } from "./revit-launch.js";
import { ToolCatalog } from "./tool-catalog.js";

const client = new RevitClient();

// Recarga el catálogo desde disco en cada llamada para que las nuevas
// herramientas queden disponibles sin reiniciar el servidor MCP.
function getCatalog(): ToolCatalog {
  return ToolCatalog.load();
}

const server = new McpServer({
  name: "revit-mcp",
  version: "0.3.0",
});

/** Convierte un resultado en el formato de respuesta MCP. */
function asTextContent(result: unknown) {
  return {
    content: [{ type: "text" as const, text: JSON.stringify(result, null, 2) }],
  };
}

// ─── Meta-tool 1: search_tools ──────────────────────────────────────

server.tool(
  "search_tools",
  "Busca herramientas Revit que coincidan con una consulta en lenguaje natural. " +
    "Devuelve hasta N candidatos con su nombre, descripción y JSON Schema de parámetros. " +
    "Úsalo SIEMPRE antes de execute_tool para descubrir qué tool aplica al objetivo del usuario " +
    "y qué argumentos necesita. Ejemplos de query: 'create wall', 'borrar elemento', 'crear puerta'.",
  {
    query: z.string().describe("Consulta en lenguaje natural (es o en)."),
    max_results: z.number().int().optional().describe("Máximo de resultados (default 5)."),
  },
  async ({ query, max_results }) => {
    const matches = getCatalog().search(query, max_results ?? 5);
    return asTextContent({
      ok: true,
      count: matches.length,
      tools: matches.map((t) => ({
        name: t.name,
        description: t.description,
        category: t.category,
        risk: t.risk,
        input_schema: t.input_schema,
      })),
    });
  },
);

// ─── Meta-tool 2: execute_tool ──────────────────────────────────────

server.tool(
  "execute_tool",
  "Ejecuta una herramienta de Revit por nombre. SOLO usa nombres devueltos por search_tools — " +
    "nunca inventes nombres. Pasa los argumentos siguiendo el JSON Schema que devolvió search_tools.",
  {
    name: z.string().describe("Nombre exacto de la tool (devuelto por search_tools)."),
    args: z.record(z.unknown()).describe("Argumentos para la tool, según su input_schema."),
  },
  async ({ name, args }) => {
    const catalog = getCatalog();
    if (!catalog.getByName(name)) {
      return asTextContent({
        ok: false,
        error: `Tool '${name}' not in catalog. Use search_tools first.`,
      });
    }
    // Tools que viven en el servidor (no en el add-in): launch_revit.
    if (name === "launch_revit") {
      const launched = launchRevit((args as { version?: string }).version);
      const ready = await client.waitUntilReady();
      return asTextContent({ ok: true, result: { launched, ready } });
    }
    const result = await client.execute(name, args as Record<string, unknown>);
    return asTextContent({ ok: true, result });
  },
);

const transport = new StdioServerTransport();
await server.connect(transport);

// Pista para diagnóstico cuando el server arranca con --debug.
if (process.env.DEBUG) {
  console.error(`Revit MCP server up. Catalog has ${getCatalog().count} tools.`);
}
