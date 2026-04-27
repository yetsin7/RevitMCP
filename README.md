# Revit MCP

Puente que permite a cualquier cliente de IA compatible con MCP (Claude Desktop, Claude Code, OpenAI Agents SDK, Ollama vía mcphost) controlar **Autodesk Revit 2027** mediante lenguaje natural.

## Arquitectura

```
Cliente IA (Claude / OpenAI / Ollama)
        │  Protocolo MCP (stdio)
        ▼
server/        Servidor MCP en TypeScript
        │  HTTP localhost:8765
        ▼
addin/         Add-in de Revit en C#
        │  ExternalEvent → hilo principal de UI
        ▼
API de Revit 2027
```

Dos componentes:

| Carpeta | Stack | Rol |
|---|---|---|
| `addin/` | C# / .NET 10 / SDK de Revit 2027 | Se carga dentro de Revit, expone una API HTTP local y ejecuta comandos en el hilo de UI mediante `ExternalEvent`. |
| `server/` | TypeScript / `@modelcontextprotocol/sdk` | Habla MCP por stdio con el cliente IA y reenvía las llamadas al add-in. |

## Herramientas disponibles

Más de **100 herramientas MCP** organizadas por categoría:

### Proyecto / estado
| Herramienta | Descripción |
|---|---|
| `ping` | Verificación de estado. Devuelve la versión de Revit y el documento activo. |
| `launch_revit` | Inicia `Revit.exe` si no está en ejecución. |
| `list_templates` | Lista las plantillas `.rte` disponibles en disco. |
| `new_project` | Crea un nuevo proyecto desde una plantilla. |
| `open_project` | Abre un archivo `.rvt` existente. |
| `save_project` | Guarda el proyecto activo. |
| `list_levels` | Devuelve los niveles del documento activo. |
| `get_model_summary` | Resumen completo del modelo: elementos, vistas, láminas, materiales, etc. |
| `clear_project` | Elimina todos los elementos del proyecto activo. |
| `list_recent_projects` | Lista los proyectos abiertos recientemente. |

### Muros
| Herramienta | Descripción |
|---|---|
| `create_wall` | Crea un muro entre dos puntos (mm) en un nivel. |
| `create_wall_chain` | Crea una cadena de muros conectados a partir de una lista de puntos. |
| `create_rectangular_room_walls` | Crea los 4 muros de una habitación rectangular. |
| `create_arc_wall` | Crea un muro curvo. |
| `create_curtain_wall` | Crea un muro cortina. |
| `create_walls_by_outline` | Crea muros siguiendo un contorno de puntos. |
| `get_wall_data` | Devuelve datos detallados de un muro. |
| `set_wall_constraints` | Establece niveles base y superior del muro. |
| `duplicate_and_modify_wall_type` | Duplica un tipo de muro y modifica su espesor/material. |

### Edición de elementos
| Herramienta | Descripción |
|---|---|
| `delete_element` | Elimina un elemento por su id. |
| `delete_elements` | Elimina varios elementos a la vez. |
| `move_element` | Mueve un elemento por un vector (dx, dy, dz) en mm. |
| `copy_element` | Copia un elemento con desplazamiento; devuelve los nuevos ids. |
| `rotate_element` | Rota un elemento alrededor de un eje vertical. |
| `mirror_element` | Refleja un elemento respecto a un plano. |
| `join_elements` | Une dos elementos en Revit. |
| `set_element_parameter` | Asigna un valor de parámetro por nombre. |
| `set_element_graphic_override` | Aplica sobreescritura gráfica a un elemento en una vista. |
| `change_element_type` | Cambia el tipo de un elemento. |
| `batch_change_type` | Cambia el tipo de múltiples elementos. |
| `batch_set_element_parameter` | Asigna un parámetro a múltiples elementos. |

### Inspección
| Herramienta | Descripción |
|---|---|
| `get_element_parameters` | Devuelve todos los parámetros de un elemento. |
| `get_element_geometry` | Devuelve bounding box y localización. |
| `get_element_by_id` | Obtiene un elemento por su id. |
| `get_elements_by_category` | Lista elementos de una categoría. |
| `get_elements_by_category_batch` | Consulta múltiples categorías de una vez. |
| `get_active_view_elements` | Elementos visibles en la vista activa. |
| `get_current_selection` | Devuelve los elementos seleccionados en Revit. |
| `count_elements_by_category` | Cuenta elementos por categoría. |

### Familias
| Herramienta | Descripción |
|---|---|
| `list_family_types` | Lista los tipos de familia cargados, opcionalmente por categoría. |
| `load_family` | Carga un archivo `.rfa` en el proyecto activo. |
| `place_family_instance` | Coloca una instancia de familia en un punto de un nivel. |
| `place_furniture_bulk` | Coloca mobiliario en masa en habitaciones. |
| `import_families_from_project` | Importa familias desde otro proyecto `.rvt`. |

### Elementos alojados
| Herramienta | Descripción |
|---|---|
| `place_door` | Coloca una puerta en un muro anfitrión. |
| `place_window` | Coloca una ventana en un muro anfitrión. |
| `auto_place_doors` | Coloca automáticamente una puerta en el centro de cada muro. |
| `auto_place_windows` | Coloca automáticamente una ventana en el centro de cada muro. |

### Losas / techos / cielos / habitaciones
| Herramienta | Descripción |
|---|---|
| `create_floor` | Crea un piso desde un contorno cerrado. |
| `create_polygon_floor` | Crea un piso con forma de polígono personalizado. |
| `create_floors_from_rooms` | Crea un piso bajo cada habitación de un nivel. |
| `create_roof_by_footprint` | Crea un techo plano desde un contorno cerrado. |
| `create_ceiling` | Crea un cielo raso desde un contorno cerrado. |
| `create_ceiling_by_room` | Crea cielos rasos para cada habitación de un nivel. |
| `create_ceilings_from_rooms` | Crea cielos rasos en todas las habitaciones de un nivel. |
| `create_room` | Crea una habitación en un punto dentro de un recinto cerrado. |
| `auto_create_rooms_from_walls` | Crea habitaciones automáticamente en cada región cerrada del nivel. |
| `create_room_separator` | Crea líneas separadoras de habitación. |
| `get_room_data` | Devuelve datos de una habitación. |
| `get_room_boundaries` | Devuelve los límites de una habitación. |
| `grid_create_rooms` | Crea habitaciones en una cuadrícula. |
| `place_room_tags` | Coloca etiquetas de habitación. |

### Estructura
| Herramienta | Descripción |
|---|---|
| `create_beam` | Crea una viga estructural. |
| `create_column` | Crea una columna estructural. |
| `create_staircase` | Crea una escalera. |
| `create_railing` | Crea una barandilla. |
| `create_balcony` | Crea un balcón. |
| `create_opening` | Crea una apertura en un muro, piso o techo. |

### Materiales
| Herramienta | Descripción |
|---|---|
| `list_materials` | Lista los materiales del proyecto con id, nombre y color. |
| `assign_material_to_element` | Asigna un material a un elemento. |
| `batch_assign_material` | Asigna un material a múltiples elementos. |
| `create_material_takeoff` | Crea un schedule de cantidades de material. |

### Vistas
| Herramienta | Descripción |
|---|---|
| `list_views` | Lista las vistas del proyecto, opcionalmente por tipo. |
| `create_floor_plan` | Crea una nueva vista de planta para un nivel. |
| `create_section` | Crea una sección entre dos puntos en planta. |
| `create_elevation` | Crea un marcador de elevación + vista. |
| `create_3d_view` | Crea una vista 3D isométrica. |
| `create_camera_view` | Crea una vista de cámara perspectiva. |
| `create_section_box` | Define el section box de una vista 3D. |
| `create_callout` | Crea una vista de detalle/llamada. |
| `create_legend_view` | Crea una vista de leyenda. |
| `duplicate_view` | Duplica una vista existente. |
| `rename_view` | Renombra una vista. |
| `activate_view` | Activa una vista específica en Revit. |
| `set_view_scale` | Establece la escala de una vista. |
| `set_view_crop_region` | Define la región de recorte de una vista. |
| `configure_3d_view` | Configura opciones de una vista 3D. |
| `configure_view_graphics` | Configura la visibilidad/gráficos de una vista. |
| `apply_view_template` | Aplica una plantilla de vista. |
| `capture_model_views` | Captura imágenes de vistas del modelo. |
| `get_views` | Obtiene información de las vistas. |
| `list_templates` | Lista las plantillas de vista disponibles. |

### Anotaciones
| Herramienta | Descripción |
|---|---|
| `create_dimension` | Cota alineada entre 2+ elementos. |
| `auto_dimension_walls` | Acota automáticamente todos los muros de una vista. |
| `auto_interior_dimensions` | Cota automática de divisiones interiores. |
| `create_text_note` | Crea una nota de texto en la vista activa. |
| `create_tag` | Etiqueta un elemento en la vista activa. |
| `tag_all_in_view` | Etiqueta todos los elementos etiquetables de una vista. |
| `create_spot_elevation` | Crea una cota de elevación puntual. |
| `create_detail_line` | Crea líneas de detalle en una vista. |
| `create_filled_region` | Crea una región rellena (hachura). |

### Documentación
| Herramienta | Descripción |
|---|---|
| `create_sheet` | Crea una nueva lámina con el primer bloque de título disponible. |
| `place_view_on_sheet` | Coloca una vista en una lámina. |
| `move_viewport` | Mueve un viewport dentro de una lámina. |
| `align_viewports_on_sheet` | Alinea automáticamente viewports en una lámina. |
| `list_sheets` | Lista las láminas del proyecto. |
| `get_sheet_contents` | Devuelve el contenido de una lámina. |
| `get_title_block_parameters` | Parámetros del bloque de título. |
| `set_title_block_parameters` | Establece parámetros del bloque de título. |
| `create_schedule` | Crea un schedule. |
| `get_schedule_data` | Obtiene datos de un schedule. |
| `create_revision` | Crea una revisión de proyecto. |
| `list_revisions` | Lista las revisiones del proyecto. |
| `export_pdf` | Exporta vistas o láminas a PDF. |
| `export_dwg` | Exporta vistas a DWG. |
| `export_image` | Exporta una vista como imagen PNG/JPG. |

### Configuración del proyecto
| Herramienta | Descripción |
|---|---|
| `set_project_info` | Establece los datos de información del proyecto. |
| `create_level` | Crea un nivel nuevo. |
| `create_grid` | Crea un eje de cuadrícula. |
| `create_topography` | Crea una topografía. |
| `create_linear_array` | Crea un arreglo lineal de elementos. |
| `list_phases` | Lista las fases del proyecto. |
| `set_element_phase` | Asigna una fase a un elemento. |
| `list_groups` | Lista los grupos del proyecto. |
| `create_group` | Crea un grupo de elementos. |
| `place_group` | Coloca una instancia de grupo. |
| `list_revit_warnings` | Lista las advertencias de Revit. |
| `list_system_types` | Lista los tipos de sistema disponibles. |
| `create_view_filter` | Crea un filtro de vista. |
| `create_project_template` | Genera una plantilla desde el proyecto activo. |
| `execute_revit_command` | Ejecuta un comando nativo de Revit por su id. |
| `scan_keyboard_shortcuts` | Escanea y devuelve los atajos de teclado de Revit. |

## Inicio rápido

Ver [`INSTALAR.md`](./INSTALAR.md) para la guía completa. Versión corta:

```bash
# 1. Compilar e instalar el add-in de Revit
cd addin
dotnet build -c Release
# El target de MSBuild copia automáticamente la DLL + .addin a
# %AppData%\Autodesk\Revit\Addins\2027\

# 2. Compilar el servidor MCP
cd ../server
npm install
npm run build

# 3. Apuntar tu cliente IA a server/dist/index.js
```

Los fragmentos de configuración para Claude Desktop, Claude Code, OpenAI Agents SDK y mcphost están en [`INSTALAR.md`](./INSTALAR.md).

## Compatibilidad

- Revit 2027
- Windows 10 / 11
- .NET 10 SDK
- Node.js 20+

## Licencia

MIT
