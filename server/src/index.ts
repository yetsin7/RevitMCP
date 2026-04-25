#!/usr/bin/env node
/**
 * Punto de entrada del servidor MCP. Registra todas las herramientas
 * (tools) que se exponen al cliente IA y las conecta al add-in de Revit
 * vía HTTP local. Usa transporte stdio, compatible con Claude Desktop,
 * Claude Code, OpenAI Agents SDK y mcphost de Ollama.
 *
 * Mantén el listado alineado con el registro de comandos en
 * addin/App.cs (RegisterBuiltInCommands).
 */

import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";

import { RevitClient } from "./revit-client.js";
import { launchRevit } from "./revit-launch.js";

const client = new RevitClient();

const server = new McpServer({
  name: "revit-mcp",
  version: "0.2.0",
});

/** Convierte un resultado del add-in en el formato de respuesta MCP. */
function asTextContent(result: unknown) {
  return {
    content: [{ type: "text" as const, text: JSON.stringify(result, null, 2) }],
  };
}

// ─── Proyecto / salud ───────────────────────────────────────────────

server.tool(
  "ping",
  "Verifica que Revit y el add-in estén respondiendo. Devuelve la versión y el documento activo.",
  {},
  async () => asTextContent(await client.execute("ping")),
);

server.tool(
  "launch_revit",
  "Lanza Revit si no está corriendo y espera a que el add-in esté listo.",
  { version: z.string().optional().describe("Versión de Revit (por defecto 2027).") },
  async ({ version }) => {
    const launched = launchRevit(version);
    const ready = await client.waitUntilReady();
    return asTextContent({ launched, ready });
  },
);

server.tool(
  "list_templates",
  "Lista las plantillas .rte instaladas en Revit.",
  {},
  async () => asTextContent(await client.execute("list_templates")),
);

server.tool(
  "list_levels",
  "Lista los niveles del documento activo, ordenados por elevación.",
  {},
  async () => asTextContent(await client.execute("list_levels")),
);

server.tool(
  "new_project",
  "Crea un nuevo proyecto desde una plantilla y lo abre.",
  { template_path: z.string().optional().describe("Ruta a una plantilla .rte; usa la default si se omite.") },
  async ({ template_path }) => asTextContent(await client.execute("new_project", { template_path })),
);

server.tool(
  "open_project",
  "Abre un archivo .rvt existente y lo activa.",
  { path: z.string().describe("Ruta absoluta al archivo .rvt.") },
  async ({ path }) => asTextContent(await client.execute("open_project", { path })),
);

server.tool(
  "save_project",
  "Guarda el documento activo. Si se da 'path', hace SaveAs; si no, Save sobre el archivo actual.",
  { path: z.string().optional().describe("Ruta opcional para SaveAs.") },
  async ({ path }) => asTextContent(await client.execute("save_project", { path })),
);

// ─── Muros ──────────────────────────────────────────────────────────

server.tool(
  "create_wall",
  "Crea un muro recto entre dos puntos (mm) sobre un nivel del documento activo.",
  {
    x1: z.number().describe("X inicial en mm."),
    y1: z.number().describe("Y inicial en mm."),
    x2: z.number().describe("X final en mm."),
    y2: z.number().describe("Y final en mm."),
    height_mm: z.number().optional().describe("Altura en mm (default 3000)."),
    level_name: z.string().optional().describe("Nivel; si se omite, usa el más bajo."),
  },
  async (args) => asTextContent(await client.execute("create_wall", args)),
);

// ─── Edición de elementos ───────────────────────────────────────────

server.tool(
  "delete_element",
  "Elimina un elemento del documento activo por su id.",
  { element_id: z.number().describe("ElementId numérico.") },
  async (args) => asTextContent(await client.execute("delete_element", args)),
);

server.tool(
  "delete_elements",
  "Elimina varios elementos en una sola transacción.",
  { element_ids: z.array(z.number()).min(1).describe("Lista de ElementIds.") },
  async (args) => asTextContent(await client.execute("delete_elements", args)),
);

server.tool(
  "move_element",
  "Mueve un elemento por un vector (dx, dy, dz) en milímetros.",
  {
    element_id: z.number(),
    dx_mm: z.number(),
    dy_mm: z.number(),
    dz_mm: z.number().optional().describe("Default 0."),
  },
  async (args) => asTextContent(await client.execute("move_element", args)),
);

server.tool(
  "copy_element",
  "Duplica un elemento desplazado por un vector (mm). Devuelve los ids resultantes.",
  {
    element_id: z.number(),
    dx_mm: z.number(),
    dy_mm: z.number(),
    dz_mm: z.number().optional(),
  },
  async (args) => asTextContent(await client.execute("copy_element", args)),
);

server.tool(
  "rotate_element",
  "Rota un elemento alrededor de un eje vertical (Z) que pasa por (center_x, center_y).",
  {
    element_id: z.number(),
    center_x_mm: z.number(),
    center_y_mm: z.number(),
    angle_degrees: z.number().describe("Positivo = sentido antihorario."),
  },
  async (args) => asTextContent(await client.execute("rotate_element", args)),
);

// ─── Inspección ─────────────────────────────────────────────────────

server.tool(
  "get_element_by_id",
  "Devuelve metadata básica de un elemento (nombre, categoría, tipo, nivel).",
  { element_id: z.number() },
  async (args) => asTextContent(await client.execute("get_element_by_id", args)),
);

server.tool(
  "get_elements_by_category",
  "Devuelve todos los elementos de una categoría (ej. 'Walls', 'Doors', 'Rooms').",
  {
    category: z.string().describe("Nombre de categoría tal como aparece en Revit."),
    include_types: z.boolean().optional().describe("Incluir tipos además de instancias (default false)."),
  },
  async (args) => asTextContent(await client.execute("get_elements_by_category", args)),
);

server.tool(
  "get_element_parameters",
  "Devuelve todos los parámetros de un elemento (nombre, tipo, valor).",
  { element_id: z.number() },
  async (args) => asTextContent(await client.execute("get_element_parameters", args)),
);

server.tool(
  "set_element_parameter",
  "Asigna el valor de un parámetro de un elemento (por nombre del parámetro).",
  {
    element_id: z.number(),
    parameter_name: z.string(),
    value: z.union([z.string(), z.number(), z.boolean()]).describe("Valor; el add-in lo convierte al tipo correcto."),
  },
  async (args) => asTextContent(await client.execute("set_element_parameter", args)),
);

server.tool(
  "get_element_geometry",
  "Devuelve bounding box y punto/curva de ubicación de un elemento.",
  { element_id: z.number() },
  async (args) => asTextContent(await client.execute("get_element_geometry", args)),
);

// ─── Familias ───────────────────────────────────────────────────────

server.tool(
  "list_family_types",
  "Lista los tipos de familia cargados, opcionalmente filtrados por categoría (ej. 'Doors', 'Windows').",
  { category: z.string().optional() },
  async (args) => asTextContent(await client.execute("list_family_types", args)),
);

server.tool(
  "load_family",
  "Carga un archivo .rfa al proyecto activo.",
  { path: z.string().describe("Ruta absoluta al archivo .rfa.") },
  async (args) => asTextContent(await client.execute("load_family", args)),
);

server.tool(
  "place_family_instance",
  "Coloca una instancia de familia en un punto del nivel especificado.",
  {
    family_type_id: z.number().describe("Id del FamilySymbol."),
    x_mm: z.number(),
    y_mm: z.number(),
    z_mm: z.number().optional(),
    level_name: z.string().optional(),
  },
  async (args) => asTextContent(await client.execute("place_family_instance", args)),
);

// ─── Hospedados ─────────────────────────────────────────────────────

server.tool(
  "place_door",
  "Coloca una puerta en un muro existente.",
  {
    door_type_id: z.number().describe("Id del FamilySymbol de la puerta."),
    host_wall_id: z.number().describe("Id del muro anfitrión."),
    x_mm: z.number().describe("X del centro de la puerta, en el muro."),
    y_mm: z.number(),
  },
  async (args) => asTextContent(await client.execute("place_door", args)),
);

server.tool(
  "place_window",
  "Coloca una ventana en un muro existente.",
  {
    window_type_id: z.number(),
    host_wall_id: z.number(),
    x_mm: z.number(),
    y_mm: z.number(),
    sill_height_mm: z.number().optional().describe("Altura del antepecho (default 900)."),
  },
  async (args) => asTextContent(await client.execute("place_window", args)),
);

// ─── Pisos y cubiertas ──────────────────────────────────────────────

const boundarySchema = z
  .array(z.object({ x_mm: z.number(), y_mm: z.number() }))
  .min(3)
  .describe("Polígono cerrado: lista de al menos 3 puntos (x_mm, y_mm).");

server.tool(
  "create_floor",
  "Crea un piso a partir de un contorno cerrado en planta (mm).",
  {
    boundary: boundarySchema,
    level_name: z.string().optional(),
    floor_type_name: z.string().optional(),
  },
  async (args) => asTextContent(await client.execute("create_floor", args)),
);

server.tool(
  "create_roof_by_footprint",
  "Crea una cubierta plana a partir de un contorno cerrado en planta (mm).",
  {
    boundary: boundarySchema,
    level_name: z.string().optional(),
    roof_type_name: z.string().optional(),
  },
  async (args) => asTextContent(await client.execute("create_roof_by_footprint", args)),
);

// ─── Habitaciones ───────────────────────────────────────────────────

server.tool(
  "create_room",
  "Crea una habitación en un punto del nivel; debe estar dentro de un recinto cerrado para tener área válida.",
  {
    x_mm: z.number(),
    y_mm: z.number(),
    level_name: z.string().optional(),
    name: z.string().optional(),
    number: z.string().optional(),
  },
  async (args) => asTextContent(await client.execute("create_room", args)),
);

// ─── Anotación ──────────────────────────────────────────────────────

server.tool(
  "create_dimension",
  "Crea una cota lineal alineada en la vista activa entre 2+ elementos (típicamente muros).",
  {
    element_ids: z.array(z.number()).min(2).describe("Ids de los elementos a acotar (al menos 2)."),
  },
  async (args) => asTextContent(await client.execute("create_dimension", args)),
);

server.tool(
  "create_text_note",
  "Crea una nota de texto en la vista activa, en el punto indicado (mm).",
  {
    x_mm: z.number(),
    y_mm: z.number(),
    text: z.string(),
  },
  async (args) => asTextContent(await client.execute("create_text_note", args)),
);

server.tool(
  "create_tag",
  "Crea una etiqueta sobre un elemento en la vista activa.",
  {
    element_id: z.number(),
    x_mm: z.number().optional().describe("Posición; si se omite, centra sobre el elemento."),
    y_mm: z.number().optional(),
  },
  async (args) => asTextContent(await client.execute("create_tag", args)),
);

// ─── Documentación ──────────────────────────────────────────────────

server.tool(
  "create_sheet",
  "Crea una nueva lámina (ViewSheet) usando el primer cajetín cargado.",
  {
    number: z.string().describe("Número de lámina (ej. 'A-101')."),
    name: z.string().describe("Nombre descriptivo de la lámina."),
  },
  async (args) => asTextContent(await client.execute("create_sheet", args)),
);

server.tool(
  "place_view_on_sheet",
  "Coloca una vista existente sobre una lámina.",
  {
    sheet_id: z.number(),
    view_id: z.number(),
    x_mm: z.number().optional().describe("Posición; si se omite, (0,0)."),
    y_mm: z.number().optional(),
  },
  async (args) => asTextContent(await client.execute("place_view_on_sheet", args)),
);

const transport = new StdioServerTransport();
await server.connect(transport);
