/**
 * Cliente HTTP que habla con el add-in de Revit corriendo en localhost.
 * Encapsula el formato de petición/respuesta y la gestión de errores
 * para que las herramientas MCP solo trabajen con resultados deserializados.
 */

const DEFAULT_HOST = "127.0.0.1";
const DEFAULT_PORT = 8765;
const DEFAULT_TIMEOUT_MS = 120_000;

/** Forma común de la respuesta del add-in. */
interface AddinResponse {
  ok: boolean;
  result?: unknown;
  error?: string;
}

/**
 * Cliente delgado y estable. Se construye una vez al iniciar el servidor
 * MCP y se reusa para todas las llamadas de herramientas.
 */
export class RevitClient {
  private readonly baseUrl: string;
  private readonly timeoutMs: number;

  constructor(options: { host?: string; port?: number; timeoutMs?: number } = {}) {
    const host = options.host ?? DEFAULT_HOST;
    const port = options.port ?? DEFAULT_PORT;
    this.baseUrl = `http://${host}:${port}/`;
    this.timeoutMs = options.timeoutMs ?? DEFAULT_TIMEOUT_MS;
  }

  /**
   * Envía un comando al add-in y devuelve el resultado deserializado.
   * Lanza si el add-in no responde, si tarda demasiado, o si reporta error.
   */
  async execute(command: string, args: Record<string, unknown> = {}): Promise<unknown> {
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), this.timeoutMs);

    try {
      const response = await fetch(this.baseUrl, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ command, args }),
        signal: controller.signal,
      });

      const payload = (await response.json()) as AddinResponse;

      if (!response.ok || !payload.ok) {
        throw new Error(payload.error ?? `Revit add-in returned status ${response.status}`);
      }
      return payload.result;
    } catch (error) {
      if (error instanceof Error && error.name === "AbortError") {
        throw new Error(`Revit add-in did not respond within ${this.timeoutMs}ms.`);
      }
      if (error instanceof TypeError) {
        throw new Error(
          "Could not reach Revit add-in on localhost:8765. Make sure Revit is running and the add-in is installed.",
        );
      }
      throw error;
    } finally {
      clearTimeout(timer);
    }
  }

  /**
   * Hace ping al add-in con reintentos. Útil después de lanzar Revit
   * para esperar a que el add-in cargue.
   */
  async waitUntilReady(maxWaitMs = 60_000, intervalMs = 1_000): Promise<unknown> {
    const deadline = Date.now() + maxWaitMs;
    let lastError: unknown;
    while (Date.now() < deadline) {
      try {
        return await this.execute("ping");
      } catch (error) {
        lastError = error;
        await new Promise((resolve) => setTimeout(resolve, intervalMs));
      }
    }
    throw new Error(`Revit add-in not ready after ${maxWaitMs}ms: ${(lastError as Error)?.message ?? ""}`);
  }
}
