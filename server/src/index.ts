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
  "create_level",
  "Crea un nivel a una elevación dada (mm).",
  {
    elevation_mm: z.number().describe("Elevación del nivel en milímetros (puede ser negativa)."),
    name: z.string().optional().describe("Nombre del nivel."),
  },
  async (args) => asTextContent(await client.execute("create_level", args)),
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

server.tool(
  "create_wall_chain",
  "Crea una cadena de muros conectados a partir de una lista de puntos (mm). Útil para perímetros y formas no rectangulares.",
  {
    points: z.array(z.object({ x_mm: z.number(), y_mm: z.number() })).min(2),
    height_mm: z.number().optional(),
    closed: z.boolean().optional().describe("Si true, cierra la cadena."),
    level_name: z.string().optional(),
  },
  async (args) => asTextContent(await client.execute("create_wall_chain", args)),
);

server.tool(
  "create_rectangular_room_walls",
  "Crea los 4 muros de una habitación rectangular dada por esquina inferior izquierda y dimensiones (mm).",
  {
    x_mm: z.number(),
    y_mm: z.number(),
    width_mm: z.number(),
    depth_mm: z.number(),
    height_mm: z.number().optional(),
    level_name: z.string().optional(),
  },
  async (args) => asTextContent(await client.execute("create_rectangular_room_walls", args)),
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

server.tool(
  "mirror_element",
  "Refleja un elemento respecto a un plano vertical definido por dos puntos.",
  {
    element_id: z.number(),
    plane_x1_mm: z.number(),
    plane_y1_mm: z.number(),
    plane_x2_mm: z.number(),
    plane_y2_mm: z.number(),
    copy: z.boolean().optional().describe("Si true, conserva el original (default false)."),
  },
  async (args) => asTextContent(await client.execute("mirror_element", args)),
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

server.tool(
  "create_ceiling",
  "Crea un cielo (ceiling) a partir de un contorno cerrado en planta.",
  {
    boundary: boundarySchema,
    level_name: z.string().optional(),
    ceiling_type_name: z.string().optional(),
    height_offset_mm: z.number().optional().describe("Altura del cielo sobre el nivel (default 2700)."),
  },
  async (args) => asTextContent(await client.execute("create_ceiling", args)),
);

server.tool(
  "create_floors_from_rooms",
  "Crea un piso debajo de cada habitación de un nivel, siguiendo su contorno. Usar después de auto_create_rooms_from_walls.",
  {
    level_name: z.string().optional(),
    floor_type_name: z.string().optional(),
  },
  async (args) => asTextContent(await client.execute("create_floors_from_rooms", args)),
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

server.tool(
  "auto_create_rooms_from_walls",
  "Detecta regiones cerradas por muros en un nivel y coloca una habitación en cada una automáticamente.",
  { level_name: z.string().optional() },
  async (args) => asTextContent(await client.execute("auto_create_rooms_from_walls", args)),
);

// ─── Auto-colocación ────────────────────────────────────────────────

server.tool(
  "auto_place_doors",
  "Coloca una puerta del tipo dado en el centro de cada muro indicado (o de todos los muros del nivel).",
  {
    door_type_id: z.number().describe("Id del FamilySymbol de la puerta."),
    wall_ids: z.array(z.number()).optional().describe("Si se omite, procesa todos los muros del nivel."),
    level_name: z.string().optional(),
  },
  async (args) => asTextContent(await client.execute("auto_place_doors", args)),
);

server.tool(
  "auto_place_windows",
  "Coloca una ventana del tipo dado en el centro de cada muro indicado (o de todos los muros del nivel).",
  {
    window_type_id: z.number(),
    wall_ids: z.array(z.number()).optional(),
    level_name: z.string().optional(),
    sill_height_mm: z.number().optional(),
  },
  async (args) => asTextContent(await client.execute("auto_place_windows", args)),
);

// ─── Materiales ─────────────────────────────────────────────────────

server.tool(
  "list_materials",
  "Lista todos los materiales del proyecto con id, nombre y color.",
  {},
  async () => asTextContent(await client.execute("list_materials")),
);

server.tool(
  "assign_material_to_element",
  "Asigna un material a un elemento. Para hosts compuestos, opcionalmente a una capa específica.",
  {
    element_id: z.number(),
    material_id: z.number(),
    layer_index: z.number().int().optional().describe("Para muros/pisos compuestos: índice de capa (0 = exterior)."),
  },
  async (args) => asTextContent(await client.execute("assign_material_to_element", args)),
);

// ─── Vistas ─────────────────────────────────────────────────────────

server.tool(
  "list_views",
  "Lista las vistas del proyecto, opcionalmente filtradas por tipo (FloorPlan, Section, Elevation, ThreeD, etc.).",
  { view_type: z.string().optional() },
  async (args) => asTextContent(await client.execute("list_views", args)),
);

server.tool(
  "create_floor_plan",
  "Crea una nueva vista de planta para un nivel.",
  {
    level_name: z.string(),
    view_name: z.string().optional(),
  },
  async (args) => asTextContent(await client.execute("create_floor_plan", args)),
);

server.tool(
  "create_section",
  "Crea una sección entre dos puntos (mm) en planta.",
  {
    x1_mm: z.number(),
    y1_mm: z.number(),
    x2_mm: z.number(),
    y2_mm: z.number(),
    depth_mm: z.number().optional().describe("Profundidad de la sección (default 5000)."),
    height_mm: z.number().optional().describe("Altura visible (default 5000)."),
  },
  async (args) => asTextContent(await client.execute("create_section", args)),
);

server.tool(
  "create_elevation",
  "Crea un alzado en un punto. Requiere vista de planta activa. direction_index: 0=N, 1=E, 2=S, 3=W.",
  {
    x_mm: z.number(),
    y_mm: z.number(),
    direction_index: z.number().int().min(0).max(3).optional(),
  },
  async (args) => asTextContent(await client.execute("create_elevation", args)),
);

server.tool(
  "create_3d_view",
  "Crea una vista 3D isométrica del modelo.",
  { view_name: z.string().optional() },
  async (args) => asTextContent(await client.execute("create_3d_view", args)),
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

server.tool(
  "export_pdf",
  "Exporta vistas/láminas a PDF. Si no se dan view_ids, exporta todas las láminas.",
  {
    folder: z.string().optional().describe("Carpeta de salida; si se omite, %TEMP%."),
    view_ids: z.array(z.number()).optional().describe("Ids de vistas; si se omite, todas las ViewSheet."),
  },
  async (args) => asTextContent(await client.execute("export_pdf", args)),
);

// ─── Validación / cantidades ─────────────────────────────────────────

server.tool(
  "list_revit_warnings",
  "Lista las advertencias activas del documento (Manage → Review Warnings).",
  {},
  async () => asTextContent(await client.execute("list_revit_warnings")),
);

server.tool(
  "count_elements_by_category",
  "Cuenta elementos por categoría. Si se da 'categories', solo cuenta esas.",
  { categories: z.array(z.string()).optional() },
  async (args) => asTextContent(await client.execute("count_elements_by_category", args)),
);

// ─── Generadores inteligentes ────────────────────────────────────────

server.tool(
  "generate_house_layout",
  "Genera la distribución de habitaciones (rectángulos) para una casa según área y dormitorios. No toca Revit — devuelve datos para que la IA los use con create_wall_chain, place_door, etc.",
  {
    area_m2: z.number().optional().describe("Área objetivo total (default 100)."),
    bedrooms: z.number().int().optional().describe("Número de dormitorios (default 3)."),
    bathrooms: z.number().int().optional().describe("Número de baños (default 2)."),
  },
  async (args) => asTextContent(await client.execute("generate_house_layout", args)),
);

const transport = new StdioServerTransport();
await server.connect(transport);
