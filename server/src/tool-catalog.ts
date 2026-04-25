/**
 * Carga el catálogo único de herramientas (tools_catalog.json en la raíz
 * del proyecto) y ofrece búsqueda por palabras clave. Es la pieza
 * central del patrón search + execute para el servidor MCP externo.
 *
 * El mismo JSON lo lee también el add-in C# (embebido como recurso),
 * así no hay duplicación de definiciones entre los dos paths.
 */

import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

/** Una entrada del catálogo. */
export interface ToolEntry {
  name: string;
  description: string;
  category: string;
  risk: string;
  tags: string[];
  input_schema: Record<string, unknown>;
}

/** Localiza tools_catalog.json relativo a este archivo compilado en dist/. */
function resolveCatalogPath(): string {
  const here = dirname(fileURLToPath(import.meta.url));
  return join(here, "..", "..", "tools_catalog.json");
}

/** Catálogo cargado en memoria. Singleton implícito a nivel de módulo. */
export class ToolCatalog {
  private readonly tools: ToolEntry[];

  private constructor(tools: ToolEntry[]) {
    this.tools = tools;
  }

  /** Lee y parsea el JSON desde disco. Lanza si el archivo falta o está corrupto. */
  static load(): ToolCatalog {
    const path = resolveCatalogPath();
    const json = readFileSync(path, "utf-8");
    const parsed = JSON.parse(json) as { tools: ToolEntry[] };
    if (!Array.isArray(parsed.tools)) {
      throw new Error(`Invalid catalog at ${path}: missing 'tools' array.`);
    }
    return new ToolCatalog(parsed.tools);
  }

  /** Total de herramientas cargadas. */
  get count(): number {
    return this.tools.length;
  }

  /** Resuelve por nombre exacto (case-insensitive). */
  getByName(name: string): ToolEntry | undefined {
    const lower = name.toLowerCase();
    return this.tools.find((t) => t.name.toLowerCase() === lower);
  }

  /**
   * Busca tools que coincidan con la consulta. Tokeniza la query, puntúa
   * por matches en (nombre × 3) + (tags × 2) + (descripción × 1) +
   * (categoría × 1) y devuelve los `maxResults` con mayor puntaje.
   */
  search(query: string, maxResults = 5): ToolEntry[] {
    if (!query || !query.trim()) {
      return this.tools.slice(0, maxResults);
    }
    const tokens = query.toLowerCase().split(/[\s,;\t]+/).filter(Boolean);
    const scored = this.tools
      .map((t) => ({ tool: t, score: this.scoreTool(t, tokens) }))
      .filter((s) => s.score > 0)
      .sort((a, b) => b.score - a.score)
      .slice(0, maxResults)
      .map((s) => s.tool);
    return scored;
  }

  /** Suma de matches contra los tokens, ponderada por dónde aparece cada uno. */
  private scoreTool(tool: ToolEntry, tokens: string[]): number {
    const name = tool.name.toLowerCase();
    const category = tool.category.toLowerCase();
    const description = tool.description.toLowerCase();
    const tagsLower = tool.tags.map((t) => t.toLowerCase());

    let score = 0;
    for (const token of tokens) {
      if (name.includes(token)) score += 3;
      if (tagsLower.some((t) => t.includes(token))) score += 2;
      if (description.includes(token)) score += 1;
      if (category.includes(token)) score += 1;
    }
    return score;
  }
}
