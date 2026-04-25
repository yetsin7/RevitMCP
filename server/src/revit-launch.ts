/**
 * Funciones para detectar y lanzar el ejecutable de Revit. Esta lógica vive
 * en el servidor MCP (no en el add-in) porque si Revit no está corriendo,
 * no hay add-in al que invocar.
 */

import { spawn } from "node:child_process";
import { existsSync } from "node:fs";
import { join } from "node:path";

const DEFAULT_REVIT_VERSION = "2027";

/** Resuelve la ruta del ejecutable Revit.exe para una versión dada. */
export function resolveRevitExecutable(version: string = DEFAULT_REVIT_VERSION): string {
  const programFiles = process.env.ProgramW6432 ?? process.env["ProgramFiles"] ?? "C:\\Program Files";
  const candidate = join(programFiles, "Autodesk", `Revit ${version}`, "Revit.exe");

  if (!existsSync(candidate)) {
    throw new Error(`Revit ${version} executable not found at ${candidate}.`);
  }
  return candidate;
}

/**
 * Lanza Revit como proceso desacoplado del servidor MCP. Si ya hay una
 * instancia corriendo, Windows simplemente activa la ventana existente,
 * por lo que esta llamada es idempotente.
 */
export function launchRevit(version: string = DEFAULT_REVIT_VERSION): { pid: number | undefined; executable: string } {
  const executable = resolveRevitExecutable(version);
  const child = spawn(executable, [], { detached: true, stdio: "ignore" });
  child.unref();
  return { pid: child.pid, executable };
}
