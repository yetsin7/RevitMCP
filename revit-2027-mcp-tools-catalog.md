# Catálogo exhaustivo de herramientas MCP para Revit 2027

Documento para ampliar un servidor MCP de Revit 2027 conectado a IA/Claude Code.

Objetivo: convertir el MCP actual en un sistema capaz de crear, modificar, analizar, documentar y administrar modelos BIM completos en Revit usando la API de Autodesk Revit.

---

## Estado actual del servidor MCP

Herramientas existentes actualmente:

```txt
ping
launch_revit
list_templates
list_levels
new_project
open_project
create_wall
```

Estas herramientas permiten iniciar Revit, crear/abrir proyectos, listar niveles y crear muros, pero todavía no son suficientes para que la IA diseñe, edite, documente o corrija un proyecto BIM completo.

---

## Principios para diseñar las herramientas MCP

Cada herramienta debe cumplir estas reglas:

1. Tener nombre claro y específico.
2. Recibir parámetros simples en JSON.
3. Devolver siempre resultado estructurado.
4. Incluir `success`, `message`, `element_ids`, `warnings` y `data` cuando aplique.
5. No depender de selección manual salvo que sea intencional.
6. Evitar operaciones destructivas sin confirmación interna o validación.
7. Usar transacciones de Revit correctamente.
8. Validar unidades, niveles, tipos y categorías antes de ejecutar.
9. Devolver IDs reales de Revit para permitir operaciones posteriores.
10. Separar herramientas pequeñas de herramientas inteligentes de alto nivel.

Ejemplo de respuesta estándar:

```json
{
  "success": true,
  "message": "Wall created successfully.",
  "element_ids": [171017],
  "warnings": [],
  "data": {
    "wall_id": 171017,
    "level_id": 311,
    "length_m": 5.0
  }
}
```

---

# 1. Herramientas base del servidor

## 1.1 Conexión y diagnóstico

```txt
ping
health_check
get_server_status
get_revit_connection_status
get_revit_version
get_revit_build_number
get_revit_language
get_current_units
set_current_units
get_available_api_capabilities
```

Propósito:

- Verificar si Revit está abierto.
- Confirmar si el add-in está activo.
- Saber qué versión/build de Revit se está usando.
- Diagnosticar problemas de conexión entre Claude, MCP y Revit.

Prioridad: Alta.

---

## 1.2 Inicio y control de Revit

```txt
launch_revit
close_revit
restart_revit
focus_revit_window
is_revit_running
get_revit_process_info
```

Propósito:

- Abrir Revit desde la IA.
- Reiniciar Revit si el MCP se queda colgado.
- Verificar si el proceso está activo.

Prioridad: Media.

---

## 1.3 Documentos y proyectos

```txt
new_project
open_project
save_project
save_project_as
close_project
list_open_documents
get_active_document
set_active_document
get_document_path
get_document_title
get_project_info
set_project_info
is_document_modified
compact_project_file
```

Propósito:

- Crear, abrir, guardar y cerrar proyectos.
- Leer y editar información general del proyecto.
- Manejar varios documentos abiertos.

Prioridad: Alta.

---

# 2. Plantillas, archivos y configuración inicial

```txt
list_templates
get_template_info
new_project_from_template
list_recent_projects
open_recent_project
set_project_location
get_project_location
set_project_north
set_true_north
set_project_base_point
get_project_base_point
set_survey_point
get_survey_point
```

Propósito:

- Crear modelos desde plantillas específicas.
- Configurar ubicación, norte de proyecto, punto base y punto topográfico.

Prioridad: Media.

---

# 3. Niveles, ejes y planos de referencia

## 3.1 Niveles

```txt
list_levels
get_level_by_name
get_level_by_id
create_level
create_levels_batch
update_level_elevation
rename_level
delete_level
set_level_story_above
set_level_story_below
```

Propósito:

- Crear plantas, sótanos, entrepisos y niveles de cubierta.
- Permitir que la IA ubique elementos correctamente.

Prioridad: Alta.

---

## 3.2 Ejes / grids

```txt
list_grids
get_grid_by_name
create_grid
create_grid_line
create_grid_arc
create_grids_batch
rename_grid
move_grid
rotate_grid
delete_grid
```

Propósito:

- Crear retículas estructurales y arquitectónicas.
- Organizar columnas, muros y estructura.

Prioridad: Alta.

---

## 3.3 Planos de referencia

```txt
list_reference_planes
create_reference_plane
rename_reference_plane
move_reference_plane
delete_reference_plane
```

Propósito:

- Crear guías para modelado paramétrico y alineación.

Prioridad: Media.

---

# 4. Selección, consulta e inspección de elementos

```txt
select_element
select_elements
get_selected_elements
clear_selection
get_element_by_id
get_elements_by_ids
get_elements_by_category
get_elements_by_class
get_elements_by_family
get_elements_by_type
get_elements_in_active_view
get_elements_in_view
get_visible_elements_in_view
get_element_name
get_element_category
get_element_type
get_element_family
get_element_level
get_element_location
get_element_curve
get_element_bounding_box
get_element_geometry
get_element_faces
get_element_edges
get_element_solids
get_element_materials
get_element_host
get_hosted_elements
get_dependent_elements
```

Propósito:

- Permitir que la IA entienda qué existe en el modelo.
- Obtener IDs y geometría para modificar, borrar, acotar o analizar.

Prioridad: Muy alta.

---

# 5. Parámetros de elementos

```txt
get_element_parameters
get_element_parameter
set_element_parameter
set_elements_parameter
batch_set_parameters
get_type_parameters
set_type_parameter
get_instance_parameters
set_instance_parameter
get_readonly_parameters
get_missing_parameters
get_parameter_storage_type
```

Propósito:

- Editar nombres, marcas, comentarios, materiales, alturas, fases, clasificación, códigos, etc.
- Esencial para BIM real.

Prioridad: Muy alta.

---

# 6. Transformaciones básicas

```txt
delete_element
delete_elements
move_element
move_elements
copy_element
copy_elements
rotate_element
rotate_elements
mirror_element
mirror_elements
align_elements
offset_element
array_element_linear
array_element_radial
pin_element
unpin_element
is_element_pinned
group_elements
ungroup_elements
create_model_group
place_model_group
```

Propósito:

- Editar el modelo de forma real.
- Corregir errores de diseño.
- Repetir elementos.

Prioridad: Muy alta.

---

# 7. Muros

```txt
create_wall
create_wall_by_points
create_wall_by_curve
create_wall_chain
create_rectangular_room_walls
create_walls_from_polyline
create_curtain_wall
create_stacked_wall
list_wall_types
get_wall_type
change_wall_type
update_wall_height
update_wall_base_constraint
update_wall_top_constraint
update_wall_base_offset
update_wall_top_offset
flip_wall
join_walls
unjoin_walls
allow_wall_join
disallow_wall_join
split_wall
edit_wall_profile
reset_wall_profile
get_wall_layers
create_wall_type
duplicate_wall_type
edit_wall_type_layers
delete_wall
```

Propósito:

- Modelar cerramientos, divisiones, fachadas y muros cortina.
- Crear tipos de muro personalizados.

Prioridad: Muy alta.

---

# 8. Puertas

```txt
list_door_families
list_door_types
load_door_family
place_door
place_door_by_wall_id
place_door_by_room_connection
move_door
flip_door_hand
flip_door_facing
change_door_type
set_door_width
set_door_height
number_doors
tag_door
delete_door
```

Propósito:

- Colocar puertas en muros.
- Cambiar tipos, orientación y numeración.

Prioridad: Alta.

---

# 9. Ventanas

```txt
list_window_families
list_window_types
load_window_family
place_window
place_window_by_wall_id
place_windows_evenly_on_wall
move_window
change_window_type
set_window_sill_height
set_window_head_height
set_window_width
set_window_height
number_windows
tag_window
delete_window
```

Propósito:

- Diseñar fachadas, iluminación natural y ventilación.

Prioridad: Alta.

---

# 10. Pisos / suelos

```txt
list_floor_types
create_floor
create_floor_by_boundary
create_floor_from_room_boundary
create_floors_from_rooms
edit_floor_boundary
change_floor_type
set_floor_thickness
set_floor_level
set_floor_offset
get_floor_boundary
delete_floor
```

Propósito:

- Crear losas arquitectónicas y estructurales.

Prioridad: Alta.

---

# 11. Techos / ceilings

```txt
list_ceiling_types
create_ceiling
create_ceiling_by_boundary
create_ceiling_from_room
create_ceilings_from_rooms
change_ceiling_type
set_ceiling_height
delete_ceiling
```

Propósito:

- Modelar cielos falsos y plafones.

Prioridad: Media.

---

# 12. Cubiertas / roofs

```txt
list_roof_types
create_roof_by_footprint
create_roof_by_extrusion
create_flat_roof
create_gable_roof
create_hip_roof
edit_roof_boundary
set_roof_slope
set_roof_overhang
change_roof_type
attach_walls_to_roof
detach_walls_from_roof
delete_roof
```

Propósito:

- Crear cubiertas básicas y avanzadas.

Prioridad: Alta.

---

# 13. Columnas

```txt
list_column_types
list_structural_column_types
place_column
place_columns_at_grid_intersections
place_structural_column
change_column_type
set_column_base_level
set_column_top_level
set_column_height
rotate_column
delete_column
```

Propósito:

- Crear estructura vertical.

Prioridad: Alta.

---

# 14. Vigas y estructura horizontal

```txt
list_beam_types
create_beam
create_beams_between_columns
create_beam_system
change_beam_type
set_beam_z_offset
join_beams
cut_beam
delete_beam
```

Propósito:

- Crear vigas, marcos y sistemas estructurales.

Prioridad: Alta.

---

# 15. Cimentaciones

```txt
list_foundation_types
create_isolated_foundation
create_wall_foundation
create_slab_foundation
create_strip_footing
change_foundation_type
delete_foundation
```

Propósito:

- Modelar zapatas, losas y cimentaciones corridas.

Prioridad: Media.

---

# 16. Escaleras

```txt
list_stair_types
create_stairs
create_stair_run
create_stair_landing
create_stairs_between_levels
change_stair_type
set_stair_width
set_riser_count
set_tread_depth
delete_stairs
```

Propósito:

- Crear comunicación vertical.

Prioridad: Alta.

---

# 17. Rampas

```txt
list_ramp_types
create_ramp
create_ramp_between_levels
change_ramp_type
set_ramp_slope
set_ramp_width
delete_ramp
```

Propósito:

- Accesibilidad y circulación.

Prioridad: Media.

---

# 18. Barandales

```txt
list_railing_types
create_railing
create_railing_on_stairs
create_railing_on_ramp
create_railing_by_path
change_railing_type
delete_railing
```

Propósito:

- Completar escaleras, rampas, balcones y terrazas.

Prioridad: Media.

---

# 19. Habitaciones, áreas y espacios

## 19.1 Rooms

```txt
list_rooms
create_room
place_room
place_rooms_in_enclosed_areas
auto_create_rooms_from_walls
rename_room
number_room
number_rooms_batch
get_room_boundaries
get_room_area
get_room_volume
get_room_center
get_room_level
set_room_department
set_room_occupancy
set_room_finish_parameters
create_room_separator
delete_room_separator
tag_room
delete_room
```

Prioridad: Muy alta.

---

## 19.2 Areas

```txt
list_area_schemes
create_area_scheme
list_areas
create_area
place_area
get_area_boundary
get_area_value
tag_area
delete_area
```

Prioridad: Media.

---

## 19.3 MEP spaces

```txt
list_spaces
create_space
place_space
auto_create_spaces_from_rooms
get_space_boundaries
get_space_area
get_space_volume
tag_space
delete_space
```

Prioridad: Media.

---

# 20. Familias y componentes

```txt
list_families
list_family_symbols
list_family_types
load_family
reload_family
load_family_from_path
place_family_instance
place_family_instance_on_level
place_face_based_family
place_wall_based_family
place_ceiling_based_family
place_floor_based_family
place_line_based_family
place_workplane_based_family
change_family_type
duplicate_family_type
rename_family_type
delete_family_type
get_family_parameters
set_family_type_parameter
activate_family_symbol
```

Propósito:

- Colocar muebles, equipos, símbolos, sanitarios, luminarias, etc.

Prioridad: Muy alta.

---

# 21. Mobiliario y equipamiento arquitectónico

```txt
list_furniture_types
place_furniture
place_furniture_in_room
place_table
place_chair
place_bed
place_sofa
place_casework
place_cabinet
place_countertop
place_plumbing_fixture
place_toilet
place_sink
place_shower
place_bathtub
place_kitchen_equipment
arrange_furniture_in_room
delete_furniture
```

Propósito:

- Permitir que la IA amueble espacios y genere layouts interiores.

Prioridad: Media/Alta.

---

# 22. Materiales

```txt
list_materials
get_material_by_name
create_material
duplicate_material
rename_material
set_material_color
set_material_transparency
set_material_surface_pattern
set_material_cut_pattern
set_material_appearance_asset
assign_material_to_element
assign_material_to_category
assign_material_to_layer
get_element_material_quantities
delete_material
```

Propósito:

- Gestionar acabados, colores, cuantificación y visualización.

Prioridad: Alta.

---

# 23. Tipos compuestos y capas constructivas

```txt
get_wall_type_layers
create_wall_type
duplicate_wall_type
edit_wall_type_layers
set_wall_layer_material
set_wall_layer_thickness

get_floor_type_layers
create_floor_type
duplicate_floor_type
edit_floor_type_layers
set_floor_layer_material
set_floor_layer_thickness

get_roof_type_layers
create_roof_type
duplicate_roof_type
edit_roof_type_layers
set_roof_layer_material
set_roof_layer_thickness
```

Propósito:

- Crear muros, pisos y cubiertas con capas reales.

Prioridad: Alta.

---

# 24. Vistas

```txt
list_views
get_active_view
set_active_view
create_floor_plan
create_ceiling_plan
create_area_plan
create_structural_plan
create_section
create_elevation
create_interior_elevation
create_3d_view
create_isometric_3d_view
create_camera_view
create_walkthrough_view
duplicate_view
duplicate_view_with_detailing
rename_view
delete_view
set_view_scale
set_view_detail_level
set_view_visual_style
set_view_discipline
set_view_phase
set_view_phase_filter
set_view_crop_region
set_view_crop_active
set_view_crop_visible
hide_element_in_view
unhide_element_in_view
isolate_element_in_view
temporary_isolate_category
apply_view_template
remove_view_template
```

Propósito:

- Crear documentación gráfica y vistas de trabajo.

Prioridad: Muy alta.

---

# 25. View templates

```txt
list_view_templates
create_view_template
apply_view_template
update_view_template
rename_view_template
delete_view_template
```

Propósito:

- Estandarizar representación gráfica.

Prioridad: Media/Alta.

---

# 26. Láminas / sheets

```txt
list_sheets
get_sheet_by_number
create_sheet
create_sheets_batch
rename_sheet
set_sheet_number
set_sheet_name
delete_sheet
list_titleblocks
place_titleblock
change_titleblock
place_view_on_sheet
move_viewport_on_sheet
resize_viewport_crop
remove_view_from_sheet
get_sheet_viewports
create_cover_sheet
create_plan_sheet
create_elevation_sheet
create_section_sheet
create_detail_sheet
```

Propósito:

- Crear planos imprimibles automáticamente.

Prioridad: Muy alta.

---

# 27. Cotas y anotaciones

## 27.1 Cotas

```txt
create_dimension
create_aligned_dimension
create_linear_dimension
create_angular_dimension
create_radial_dimension
create_diameter_dimension
create_arc_length_dimension
create_wall_to_wall_dimension
create_grid_dimension
create_room_dimension
auto_dimension_walls
auto_dimension_doors_windows
auto_dimension_floor_plan
delete_dimension
```

Prioridad: Muy alta.

---

## 27.2 Texto y notas

```txt
create_text_note
create_text_note_at_point
update_text_note
move_text_note
delete_text_note
list_text_note_types
change_text_note_type
```

Prioridad: Alta.

---

## 27.3 Tags

```txt
create_tag
tag_element
tag_elements
tag_room
tag_area
tag_space
tag_door
tag_window
tag_wall
tag_floor
tag_roof
tag_furniture
tag_all_elements_in_view
move_tag
delete_tag
```

Prioridad: Alta.

---

## 27.4 Spot annotations

```txt
create_spot_elevation
create_spot_coordinate
create_spot_slope
create_level_head_annotation
```

Prioridad: Media.

---

# 28. Detalles 2D

```txt
create_detail_line
create_detail_arc
create_detail_circle
create_detail_rectangle
create_detail_polyline
create_filled_region
create_masking_region
create_insulation
create_detail_component
place_detail_component
create_repeating_detail
create_break_line
create_revision_cloud
delete_detail_element
```

Propósito:

- Crear detalles constructivos y anotaciones 2D.

Prioridad: Media.

---

# 29. Schedules / tablas

```txt
list_schedules
get_schedule_fields
create_schedule
create_door_schedule
create_window_schedule
create_room_schedule
create_wall_schedule
create_floor_schedule
create_furniture_schedule
create_material_takeoff
add_schedule_field
remove_schedule_field
rename_schedule_field
filter_schedule
sort_schedule
group_schedule
format_schedule_field
place_schedule_on_sheet
export_schedule_csv
export_schedule_excel
```

Propósito:

- Crear tablas de puertas, ventanas, materiales, áreas y cantidades.

Prioridad: Muy alta.

---

# 30. Filtros, categorías y visibilidad

```txt
list_categories
get_category_visibility
set_category_visibility
hide_category_in_view
show_category_in_view
create_view_filter
list_view_filters
apply_view_filter
remove_view_filter
set_filter_color
set_filter_line_pattern
set_filter_fill_pattern
set_filter_transparency
hide_elements_by_filter
show_elements_by_filter
```

Propósito:

- Control gráfico del modelo.

Prioridad: Media/Alta.

---

# 31. Fases

```txt
list_phases
create_phase
rename_phase
delete_phase
set_element_phase_created
set_element_phase_demolished
get_element_phase_status
set_view_phase
set_view_phase_filter
```

Propósito:

- Manejar existente, nuevo, demolición y fases futuras.

Prioridad: Media.

---

# 32. Opciones de diseño

```txt
list_design_option_sets
create_design_option_set
list_design_options
create_design_option
set_active_design_option
assign_element_to_design_option
accept_primary_option
delete_design_option
```

Propósito:

- Crear alternativas de diseño.

Prioridad: Media.

---

# 33. Worksets y colaboración

```txt
is_workshared
list_worksets
create_workset
set_active_workset
assign_element_to_workset
borrow_element
relinquish_elements
sync_with_central
reload_latest
create_central_model
```

Propósito:

- Manejar modelos colaborativos.

Prioridad: Media.

---

# 34. Parámetros de proyecto y compartidos

```txt
list_project_parameters
add_project_parameter
remove_project_parameter
list_shared_parameters
load_shared_parameter_file
add_shared_parameter
bind_shared_parameter_to_category
set_parameter_value
batch_set_parameter_values
validate_required_parameters
```

Propósito:

- Añadir datos BIM personalizados.

Prioridad: Alta.

---

# 35. Importación, vinculación y exportación

## 35.1 Importar y vincular

```txt
import_cad
link_cad
link_revit
reload_revit_link
unload_revit_link
remove_revit_link
link_ifc
import_image
place_image
```

Prioridad: Media.

---

## 35.2 Exportar

```txt
export_pdf
export_sheets_to_pdf
export_dwg
export_ifc
export_nwc
export_image
export_3d_view_image
export_schedule_csv
export_model_data_json
export_element_data_json
export_room_data_json
```

Prioridad: Alta.

---

# 36. Mediciones, cantidades y takeoff

```txt
measure_distance
measure_angle
measure_area
measure_volume
calculate_wall_area
calculate_wall_volume
calculate_floor_area
calculate_roof_area
calculate_room_area
calculate_room_volume
calculate_material_quantities
count_elements_by_category
count_elements_by_type
count_doors
count_windows
count_rooms
count_walls
get_project_quantities_summary
```

Propósito:

- Permitir presupuesto, análisis y revisión rápida.

Prioridad: Alta.

---

# 37. Revisión BIM y detección de problemas

```txt
list_revit_warnings
get_warning_details
check_unconnected_walls
check_overlapping_elements
check_duplicate_elements
check_unplaced_rooms
check_unbounded_rooms
check_room_enclosure
check_doors_without_rooms
check_windows_without_host
check_elements_missing_parameters
check_elements_without_material
check_elements_outside_levels
check_walls_not_joined
check_short_walls
check_tiny_elements
check_model_health
resolve_warning
```

Propósito:

- Darle a la IA capacidad de auditoría BIM.

Prioridad: Muy alta.

---

# 38. MEP básico

```txt
list_pipe_types
place_pipe
connect_pipes
place_pipe_fitting
place_plumbing_fixture

list_duct_types
place_duct
connect_ducts
place_duct_fitting

list_conduit_types
place_conduit
list_cable_tray_types
place_cable_tray

place_lighting_fixture
place_electrical_fixture
place_mechanical_equipment
create_mep_system
connect_mep_elements
```

Propósito:

- Añadir herramientas iniciales para instalaciones.

Prioridad: Media.

---

# 39. Topografía, masa y sitio

```txt
create_toposolid
edit_toposolid_points
create_property_line
create_building_pad
place_site_component
create_parking_spaces
create_road_path
create_tree
create_planting
```

Propósito:

- Diseñar sitio, terreno y exteriores.

Prioridad: Baja/Media.

---

# 40. Masas conceptuales

```txt
create_mass
create_extrusion_mass
create_blend_mass
create_revolve_mass
create_void_mass
place_mass_family
create_mass_floor
analyze_mass_floor_area
```

Propósito:

- Diseño conceptual y volumetría inicial.

Prioridad: Media.

---

# 41. Herramientas inteligentes de diseño arquitectónico

Estas herramientas son más avanzadas. Internamente pueden llamar muchas herramientas pequeñas.

```txt
create_basic_house
create_basic_apartment
create_basic_office_layout
create_basic_commercial_layout
create_room_grid_layout
create_complete_floor_plan
create_floor_plan_from_json
create_model_from_schema
create_model_from_prompt
modify_model_from_instruction
create_walls_from_room_program
generate_room_layout
generate_circulation_layout
auto_place_doors
auto_place_windows
auto_create_rooms_from_walls
auto_create_floors_from_walls
auto_create_ceilings_from_rooms
auto_furnish_room
auto_furnish_apartment
auto_create_core_layout
auto_create_stair_and_elevator_core
```

Propósito:

- Permitir instrucciones humanas como: “crea una casa de 2 habitaciones y 1 baño”.

Prioridad: Alta, después de implementar las primitivas básicas.

---

# 42. Herramientas inteligentes de documentación

```txt
auto_dimension_view
auto_tag_view
auto_create_plan_views
auto_create_elevations
auto_create_sections
auto_create_sheets
auto_place_views_on_sheets
auto_create_door_window_schedules
auto_create_room_finish_schedule
auto_create_material_takeoff
generate_documentation_package
generate_permit_drawing_set
generate_construction_drawing_set
```

Propósito:

- Que la IA pueda pasar de modelo a planos.

Prioridad: Muy alta.

---

# 43. Herramientas inteligentes de análisis

```txt
analyze_model_summary
analyze_room_program
analyze_area_efficiency
analyze_circulation_efficiency
analyze_natural_light_potential
analyze_door_window_distribution
analyze_code_basic_clearances
analyze_accessibility_basic
analyze_fire_egress_basic
analyze_clash_basic
analyze_design_consistency
suggest_design_improvements
suggest_wall_types
suggest_room_sizes
suggest_door_locations
suggest_window_locations
```

Propósito:

- No solo crear: también revisar y mejorar.

Prioridad: Alta.

---

# 44. Herramientas de seguridad y control

```txt
preview_operation
validate_operation
confirm_destructive_operation
undo_last_operation
redo_last_operation
create_transaction_checkpoint
rollback_to_checkpoint
get_recent_mcp_operations
log_mcp_operation
```

Propósito:

- Evitar que la IA destruya accidentalmente el modelo.
- Permitir rollback.

Prioridad: Muy alta.

---

# 45. Herramientas de datos JSON/schema

```txt
get_model_schema
get_element_schema
get_supported_tool_schema
validate_input_schema
create_elements_from_json
update_elements_from_json
export_model_to_json
import_model_from_json
```

Propósito:

- Permitir que Claude trabaje con estructuras claras.
- Ideal para flujos IA → JSON → Revit.

Prioridad: Alta.

---

# 46. Herramientas de búsqueda semántica dentro del modelo

```txt
find_elements_by_name
find_elements_by_parameter
find_elements_by_material
find_elements_by_room
find_elements_near_point
find_elements_intersecting_box
find_similar_elements
find_orphaned_elements
find_unhosted_elements
```

Propósito:

- Que la IA pueda encontrar elementos sin depender del usuario.

Prioridad: Alta.

---

# 47. Herramientas para familias externas y librerías

```txt
list_family_library_paths
search_family_library
load_family_from_library
load_common_architectural_families
load_common_door_families
load_common_window_families
load_common_furniture_families
load_common_mep_families
validate_family_loaded
```

Propósito:

- Evitar que la IA falle porque no encuentra tipos/familias.

Prioridad: Alta.

---

# 48. Herramientas de interfaz y navegación

```txt
zoom_to_element
zoom_to_elements
zoom_to_room
zoom_extents
open_view
open_sheet
show_element_in_view
highlight_element
temporary_highlight_elements
reset_temporary_view_modes
```

Propósito:

- Hacer visible lo que la IA hizo.

Prioridad: Media/Alta.

---

# 49. Herramientas de renderizado y visualización

```txt
set_visual_style
set_realistic_view
set_shaded_view
set_hidden_line_view
set_camera_position
create_perspective_view
create_render_view
export_render_image
set_sun_settings
set_shadow_settings
```

Propósito:

- Presentación visual del proyecto.

Prioridad: Media.

---

# 50. Herramientas específicas para Revit 2027 / .NET 10

```txt
get_dotnet_runtime_info
validate_revit_2027_api_compatibility
get_addin_manifest_info
reload_mcp_addin
get_mcp_addin_version
check_api_deprecated_calls
check_revit_2027_breaking_changes
```

Propósito:

- Mantener compatibilidad con Revit 2027 y .NET 10.
- Facilitar mantenimiento del add-in.

Prioridad: Alta.

---

# 51. Prioridad recomendada de implementación

## Fase 1 — Tools esenciales para edición real

Implementar primero:

```txt
get_element_by_id
get_elements_by_category
get_element_parameters
set_element_parameter
delete_element
delete_elements
move_element
copy_element
rotate_element
list_family_types
load_family
place_family_instance
place_door
place_window
create_floor
create_room
create_dimension
create_text_note
create_tag
save_project
```

Con esto la IA ya puede editar, corregir y documentar modelos simples.

---

## Fase 2 — Arquitectura completa básica

```txt
create_wall_chain
create_rectangular_room_walls
create_roof_by_footprint
create_ceiling
create_stairs
create_railing
create_floors_from_rooms
auto_create_rooms_from_walls
auto_place_doors
auto_place_windows
list_materials
assign_material_to_element
```

Con esto la IA ya puede crear una vivienda o planta básica.

---

## Fase 3 — Documentación

```txt
create_floor_plan
create_section
create_elevation
create_3d_view
create_sheet
place_view_on_sheet
auto_dimension_view
auto_tag_view
create_door_schedule
create_window_schedule
create_room_schedule
export_pdf
```

Con esto la IA puede generar planos útiles.

---

## Fase 4 — BIM y control de calidad

```txt
list_revit_warnings
check_unconnected_walls
check_overlapping_elements
check_duplicate_elements
check_unplaced_rooms
check_elements_missing_parameters
calculate_material_quantities
get_project_quantities_summary
```

Con esto la IA puede revisar el modelo.

---

## Fase 5 — Tools inteligentes de alto nivel

```txt
create_basic_house
create_basic_apartment
create_complete_floor_plan
create_model_from_prompt
modify_model_from_instruction
generate_documentation_package
analyze_model_and_suggest_improvements
```

Con esto la IA se vuelve un asistente de diseño completo.

---

# 52. Formato recomendado para cada tool MCP

Cada herramienta debería documentarse así:

```md
## tool_name

Descripción: Qué hace la herramienta.

Parámetros:

- parameter_name: tipo, requerido/opcional, descripción.

Ejemplo de entrada:

```json
{
  "parameter": "value"
}
```

Ejemplo de salida:

```json
{
  "success": true,
  "message": "Operation completed.",
  "element_ids": [],
  "warnings": [],
  "data": {}
}
```

Errores comunes:

- Element not found.
- Invalid level.
- Invalid family type.
- Transaction failed.
```

---

# 53. Tools mínimas obligatorias para que la IA diseñe bien

Si hay que escoger solo las más importantes, implementar estas:

```txt
get_element_by_id
get_elements_by_category
get_element_geometry
get_element_parameters
set_element_parameter
delete_element
move_element
copy_element
rotate_element
create_wall_by_points
create_wall_chain
create_rectangular_room_walls
list_wall_types
change_wall_type
list_door_types
place_door
list_window_types
place_window
create_floor_by_boundary
create_roof_by_footprint
create_room
auto_create_rooms_from_walls
list_family_types
load_family
place_family_instance
list_materials
assign_material_to_element
create_floor_plan
create_section
create_elevation
create_3d_view
create_sheet
place_view_on_sheet
create_dimension
auto_dimension_view
create_tag
auto_tag_view
create_text_note
create_door_schedule
create_window_schedule
create_room_schedule
export_pdf
list_revit_warnings
check_model_health
```

---

# 54. Prompt sugerido para Claude Code

Usar este prompt con Claude Code:

```txt
Quiero ampliar mi servidor MCP de Revit 2027. Actualmente solo expone estas tools:

ping, launch_revit, list_templates, list_levels, new_project, open_project, create_wall

Necesito que revises el código existente del add-in/MCP y agregues progresivamente las herramientas descritas en este documento.

Prioridad inmediata:

1. delete_element
2. get_element_by_id
3. get_elements_by_category
4. get_element_parameters
5. set_element_parameter
6. move_element
7. copy_element
8. rotate_element
9. list_family_types
10. load_family
11. place_family_instance
12. place_door
13. place_window
14. create_floor_by_boundary
15. create_room
16. create_dimension
17. create_text_note
18. create_tag
19. create_sheet
20. place_view_on_sheet

Requisitos técnicos:

- Usar la API oficial de Revit 2027.
- Usar transacciones correctamente.
- Devolver respuestas JSON consistentes.
- Manejar errores sin romper el servidor.
- Devolver los ElementId creados o modificados.
- Validar parámetros antes de ejecutar.
- Mantener compatibilidad con .NET 10 si el proyecto ya está migrado.
- No cambiar la arquitectura completa si no es necesario.
- Agregar tests o ejemplos de payload JSON para cada tool.
- Documentar cada tool nueva.

Primero inspecciona la estructura actual del proyecto, identifica dónde se registran las tools MCP y luego implementa la Fase 1 completa.
```

---

# 55. Resultado esperado

Cuando este MCP esté completo, la IA debería poder:

- Abrir y crear proyectos.
- Crear niveles, ejes y vistas.
- Crear muros, pisos, techos, puertas, ventanas, escaleras y habitaciones.
- Borrar, mover, copiar, rotar y modificar elementos.
- Cargar familias y colocar componentes.
- Crear cotas, textos, tags y detalles.
- Crear sheets y colocar vistas.
- Crear schedules.
- Exportar PDF, DWG, IFC e imágenes.
- Revisar errores del modelo.
- Calcular cantidades.
- Generar documentación básica.
- Crear modelos completos desde instrucciones o JSON.

