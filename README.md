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

## Available tools (45)

### Project / health
| Tool | What it does |
|---|---|
| `ping` | Health check. Returns Revit version + active document. |
| `launch_revit` | Starts `Revit.exe` if not running. |
| `list_templates` | Lists `.rte` templates available on disk. |
| `new_project` | Creates a new project from a template. |
| `open_project` | Opens an existing `.rvt` file. |
| `list_levels` | Returns levels in the active document. |

### Walls
| Tool | What it does |
|---|---|
| `create_wall` | Creates a wall between two points (mm) on a level. |
| `create_wall_chain` | Creates a chain of connected walls from a list of points. |
| `create_rectangular_room_walls` | Creates the 4 walls of a rectangular room. |

### Element editing
| Tool | What it does |
|---|---|
| `delete_element` | Deletes an element by id. |
| `move_element` | Moves an element by a (dx, dy, dz) vector in mm. |
| `copy_element` | Copies an element with offset; returns new ids. |
| `rotate_element` | Rotates an element around a vertical axis. |

### Inspection
| Tool | What it does |
|---|---|
| `get_element_parameters` | Returns all parameters of an element. |
| `set_element_parameter` | Assigns a parameter value by name. |
| `get_element_geometry` | Returns bounding box and location. |

### Families
| Tool | What it does |
|---|---|
| `list_family_types` | Lists loaded family types, optionally by category. |
| `load_family` | Loads a `.rfa` file into the active project. |
| `place_family_instance` | Places a family instance at a point on a level. |

### Hosted elements
| Tool | What it does |
|---|---|
| `place_door` | Places a door on a host wall. |
| `place_window` | Places a window on a host wall. |

### Slabs / roofs / ceilings / rooms
| Tool | What it does |
|---|---|
| `create_floor` | Creates a floor from a closed boundary. |
| `create_roof_by_footprint` | Creates a flat roof from a closed boundary. |
| `create_ceiling` | Creates a ceiling from a closed boundary. |
| `create_floors_from_rooms` | Creates a floor under each room of a level following its boundary. |
| `create_room` | Creates a room at a point inside a closed enclosure. |
| `auto_create_rooms_from_walls` | Auto-places rooms in every enclosed region on a level. |

### Auto-placement
| Tool | What it does |
|---|---|
| `auto_place_doors` | Places one door at the centre of each given (or all) walls. |
| `auto_place_windows` | Places one window at the centre of each given (or all) walls. |

### Materials
| Tool | What it does |
|---|---|
| `list_materials` | Lists project materials with id, name and color. |
| `assign_material_to_element` | Assigns a material to an element (or to a layer of a host). |

### Views
| Tool | What it does |
|---|---|
| `list_views` | Lists views in the project, optionally by type. |
| `create_floor_plan` | Creates a new plan view for a level. |
| `create_section` | Creates a section between two points in plan. |
| `create_elevation` | Creates an elevation marker + view. Requires active plan. |
| `create_3d_view` | Creates an isometric 3D view. |

### Annotation
| Tool | What it does |
|---|---|
| `create_dimension` | Aligned dimension between 2+ elements (walls). |
| `create_text_note` | Creates a text note in the active view. |
| `create_tag` | Tags an element in the active view. |

### Documentation
| Tool | What it does |
|---|---|
| `create_sheet` | Creates a new sheet using the first available titleblock. |
| `place_view_on_sheet` | Places a view on a sheet. |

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
