# ComandosAI-Pro.md

## Objetivo

Este documento define un catálogo de comandos MCP/AI de alto nivel para Revit 2027. La meta es que una IA pueda crear desde cero una casa completa de aproximadamente 100 m², incluyendo arquitectura, estructura, materiales, electricidad, fontanería, documentación, validación BIM y exportación final. Este es un ejemplo meramente, pero obviamente si la IA puede crear una casa completa siguiendo estos comandos, entonces podrá crear casi cualquier cosa.


Este archivo está diseñado para ser usado por Claude Code como guía para implementar herramientas MCP en un add-in de Revit.

---

# 1. Filosofía del sistema

La IA no debe trabajar solamente con comandos atómicos como `create_wall` o `place_door`. Para que sea útil comercialmente, debe tener comandos de alto nivel que coordinen múltiples operaciones internas.

Ejemplo:

```txt
create_complete_house_100m2
```

Este comando debería internamente:

1. Crear proyecto.
2. Crear niveles.
3. Crear grids.
4. Crear muros exteriores.
5. Crear divisiones interiores.
6. Crear habitaciones.
7. Colocar puertas.
8. Colocar ventanas.
9. Crear piso.
10. Crear techo/cubierta.
11. Crear estructura.
12. Crear instalaciones eléctricas.
13. Crear fontanería.
14. Aplicar materiales.
15. Crear vistas.
16. Crear cotas.
17. Crear etiquetas.
18. Crear schedules.
19. Crear láminas.
20. Validar el modelo.
21. Exportar PDF/IFC/DWG si se solicita.

---

# 2. Comandos principales de IA Pro

## 2.1 Crear casa completa

```txt
create_complete_house_100m2
```

### Propósito

Crear una vivienda unifamiliar completa de aproximadamente 100 m² desde cero.

### Parámetros sugeridos

```json
{
  "project_name": "Casa 100m2 IA",
  "area_m2": 100,
  "style": "modern",
  "floors": 1,
  "bedrooms": 3,
  "bathrooms": 2,
  "has_laundry": true,
  "has_kitchen": true,
  "has_living_room": true,
  "has_dining_room": true,
  "has_garage": false,
  "roof_type": "hip_roof",
  "structure_type": "reinforced_concrete_and_masonry",
  "units": "metric",
  "country_code": "NI",
  "generate_documentation": true,
  "generate_mep": true,
  "generate_materials": true
}
```

### Subcomandos internos requeridos

```txt
new_project
set_project_units
set_project_info
create_default_levels
create_structural_grids
generate_house_layout_100m2
create_exterior_walls
create_interior_walls
create_rooms_from_layout
place_doors_from_layout
place_windows_from_layout
create_floor_slab
create_roof_system
create_structural_system
create_electrical_system
create_plumbing_system
apply_architectural_materials
apply_structural_materials
create_plan_views
create_elevations
create_sections
create_3d_view
auto_dimension_all_views
auto_tag_all_views
create_schedules
create_sheets
place_views_on_sheets
run_model_validation
save_project
```

---

# 3. Comandos de preparación del proyecto

## 3.1 Crear nuevo proyecto

```txt
new_project_from_template
```

### Parámetros

```json
{
  "template_name": "Architectural Template",
  "project_name": "Casa 100m2 IA",
  "units": "metric"
}
```

## 3.2 Configurar unidades

```txt
set_project_units
```

### Parámetros

```json
{
  "length": "meters",
  "area": "square_meters",
  "volume": "cubic_meters",
  "angle": "degrees"
}
```

## 3.3 Configurar información del proyecto

```txt
set_project_info
```

### Parámetros

```json
{
  "project_name": "Casa 100m2 IA",
  "client_name": "Cliente",
  "address": "Pendiente",
  "designer": "AI Revit MCP",
  "status": "Concept Design"
}
```

---

# 4. Comandos de niveles y ejes

## 4.1 Crear niveles base

```txt
create_default_levels
```

### Debe crear

```txt
Nivel 0 - Fundación / Foundation Level = -0.30 m
Nivel 1 - Planta Baja / Ground Floor = 0.00 m
Nivel 2 - Cielo / Ceiling Level = 2.70 m
Nivel 3 - Cubierta / Roof Level = 3.20 m
```

## 4.2 Crear grids estructurales

```txt
create_structural_grids
```

### Parámetros sugeridos

```json
{
  "grid_spacing_x": [0, 3, 6, 9, 12],
  "grid_spacing_y": [0, 3, 6, 9],
  "label_x": ["A", "B", "C", "D", "E"],
  "label_y": ["1", "2", "3", "4"]
}
```

---

# 5. Comandos de layout arquitectónico

## 5.1 Generar layout de casa de 100 m²

```txt
generate_house_layout_100m2
```

### Propósito

Crear una distribución arquitectónica lógica para una casa de 100 m².

### Ambientes mínimos

```txt
Sala
Comedor
Cocina
Dormitorio principal
Baño principal
Dormitorio 2
Dormitorio 3
Baño común
Lavandería
Pasillo / circulación
Terraza o acceso frontal opcional
```

### Distribución de áreas sugerida

```txt
Sala: 18 m²
Comedor: 10 m²
Cocina: 10 m²
Dormitorio principal: 14 m²
Baño principal: 4 m²
Dormitorio 2: 10 m²
Dormitorio 3: 10 m²
Baño común: 4 m²
Lavandería: 4 m²
Circulación: 10 m²
Muros / ajustes: 6 m²
Total aproximado: 100 m²
```

### Output esperado

Debe devolver un JSON con polígonos o rectángulos de habitaciones:

```json
{
  "rooms": [
    {
      "name": "Sala",
      "number": "101",
      "area_m2": 18,
      "boundary": [[0,0], [6,0], [6,3], [0,3]]
    }
  ]
}
```

## 5.2 Crear muros exteriores

```txt
create_exterior_walls
```

### Parámetros

```json
{
  "boundary": [[0,0], [12,0], [12,8.5], [0,8.5]],
  "wall_type": "Exterior Masonry 150mm + Plaster",
  "base_level": "Nivel 1 - Planta Baja",
  "top_level": "Nivel 2 - Cielo",
  "height": 2.70
}
```

## 5.3 Crear muros interiores

```txt
create_interior_walls
```

### Parámetros

```json
{
  "layout_source": "generated_layout",
  "wall_type": "Interior Partition 100mm",
  "height": 2.70
}
```

## 5.4 Crear habitaciones desde layout

```txt
create_rooms_from_layout
```

### Debe hacer

```txt
Colocar Room en cada ambiente.
Asignar nombre.
Asignar número.
Calcular área.
Validar que esté cerrado.
```

---

# 6. Comandos de puertas y ventanas

## 6.1 Colocar puertas automáticamente

```txt
place_doors_from_layout
```

### Reglas

```txt
Puerta principal: 0.90 m x 2.10 m
Puertas interiores: 0.80 m x 2.10 m
Puertas de baño: 0.70 m x 2.10 m
Puerta lavandería: 0.80 m x 2.10 m
```

### Debe validar

```txt
Cada habitación debe tener acceso.
Las puertas no deben chocar con esquinas.
Las puertas deben alojarse en muros válidos.
```

## 6.2 Colocar ventanas automáticamente

```txt
place_windows_from_layout
```

### Reglas

```txt
Sala: ventanas grandes.
Dormitorios: al menos una ventana por dormitorio.
Cocina: una ventana sobre área de fregadero si es posible.
Baños: ventana alta o ventilación.
Lavandería: ventana o ventilación.
```

### Parámetros sugeridos

```json
{
  "sill_height": 0.90,
  "head_height": 2.10,
  "default_window_type": "Aluminum Sliding Window 1200x1200"
}
```

---

# 7. Comandos de pisos, losas y cubierta

## 7.1 Crear losa de piso

```txt
create_floor_slab
```

### Parámetros

```json
{
  "boundary": "exterior_wall_boundary",
  "floor_type": "Concrete Slab 100mm + Ceramic Finish",
  "level": "Nivel 1 - Planta Baja"
}
```

## 7.2 Crear cubierta completa

```txt
create_roof_system
```

### Parámetros

```json
{
  "roof_type": "hip_roof",
  "slope_degrees": 25,
  "overhang": 0.60,
  "roof_material": "Metal Roof Sheet",
  "support_type": "wood_or_steel_purlins"
}
```

### Subcomandos

```txt
create_roof_by_footprint
create_roof_overhang
create_roof_fascia
create_roof_gutters
place_roof_purlins
apply_roof_material
```

---

# 8. Comandos estructurales

## 8.1 Crear sistema estructural completo

```txt
create_structural_system
```

### Debe crear

```txt
Cimientos corridos bajo muros principales.
Columnas en esquinas y puntos críticos.
Vigas de amarre superior.
Vigas de cimentación si aplica.
Losa de piso.
Elementos estructurales básicos para techo.
```

### Subcomandos

```txt
create_wall_foundations
create_strip_footings
place_structural_columns
create_tie_beams
create_ring_beams
create_roof_support_structure
assign_structural_materials
```

## 8.2 Crear cimientos

```txt
create_wall_foundations
```

### Parámetros

```json
{
  "foundation_type": "Strip Footing 400x250mm",
  "host_walls": "all_load_bearing_walls",
  "material": "Concrete 3000 PSI"
}
```

## 8.3 Colocar columnas estructurales

```txt
place_structural_columns_auto
```

### Reglas

```txt
Colocar columnas en esquinas exteriores.
Colocar columnas en intersecciones importantes de muros.
Separación recomendada: 3 m a 4 m si el sistema lo requiere.
```

## 8.4 Crear vigas de amarre

```txt
create_ring_beams
```

### Parámetros

```json
{
  "beam_type": "Concrete Beam 150x300mm",
  "height_level": "Nivel 2 - Cielo",
  "follow_wall_layout": true
}
```

---

# 9. Comandos de materiales arquitectónicos

## 9.1 Crear biblioteca de materiales base

```txt
create_default_house_materials
```

### Materiales requeridos

```txt
Concrete 3000 PSI
Reinforced Concrete
Concrete Slab Finish
Concrete Block / Masonry
Interior Plaster White
Exterior Plaster Smooth
Ceramic Floor Tile
Bathroom Ceramic Wall Tile
Kitchen Ceramic Backsplash
Aluminum Frame
Clear Glass
Wood Door Finish
Metal Roof Sheet
PVC Pipe Material
Copper Wire Material
White Ceiling Paint
Exterior Paint
```

## 9.2 Aplicar materiales arquitectónicos

```txt
apply_architectural_materials
```

### Debe aplicar

```txt
Muros exteriores: repello exterior + bloque + repello interior.
Muros interiores: partición + acabado blanco.
Pisos: cerámica general.
Baños: cerámica antideslizante + azulejo en paredes húmedas.
Cocina: cerámica + backsplash.
Puertas: madera o MDF.
Ventanas: aluminio y vidrio.
Techo: lámina metálica o teja.
Cielo falso: gypsum o acabado blanco.
```

---

# 10. Comandos eléctricos

## 10.1 Crear sistema eléctrico completo

```txt
create_electrical_system
```

### Debe crear

```txt
Panel eléctrico principal.
Luminarias por habitación.
Interruptores.
Tomacorrientes.
Circuitos básicos.
Canalizaciones/conduits opcionales.
Etiquetas eléctricas.
Schedule eléctrico básico.
```

### Subcomandos

```txt
place_electrical_panel
place_lights_by_room
place_switches_by_room
place_outlets_by_room
create_lighting_circuits
create_power_circuits
create_electrical_conduits
create_electrical_schedule
tag_electrical_elements
```

## 10.2 Colocar luminarias por habitación

```txt
place_lights_by_room
```

### Reglas

```txt
Sala: 2 a 4 luminarias.
Comedor: 1 luminaria central.
Cocina: 2 luminarias.
Dormitorios: 1 luminaria central cada uno.
Baños: 1 luminaria general + 1 sobre espejo si existe.
Lavandería: 1 luminaria.
Pasillos: luminarias según longitud.
```

## 10.3 Colocar tomacorrientes

```txt
place_outlets_by_room
```

### Reglas

```txt
Sala: mínimo 4 tomacorrientes.
Dormitorios: mínimo 3 tomacorrientes cada uno.
Cocina: mínimo 4 tomacorrientes, algunos sobre encimera.
Baños: 1 tomacorriente GFCI cerca del lavamanos.
Lavandería: tomacorriente para lavadora.
```

## 10.4 Colocar interruptores

```txt
place_switches_by_room
```

### Reglas

```txt
Colocar interruptores cerca de puertas.
Altura sugerida: 1.20 m.
No colocarlos detrás de puertas.
```

---

# 11. Comandos de fontanería / plumbing

## 11.1 Crear sistema de fontanería completo

```txt
create_plumbing_system
```

### Debe crear

```txt
Lavamanos.
Inodoros.
Duchas.
Fregadero de cocina.
Lavadora o punto de lavandería.
Tuberías de agua fría.
Tuberías de agua caliente si aplica.
Tuberías sanitarias.
Ventilaciones sanitarias básicas.
Schedule de aparatos sanitarios.
```

### Subcomandos

```txt
place_plumbing_fixtures_by_room
create_cold_water_piping
create_hot_water_piping
create_sanitary_piping
create_plumbing_vents
create_plumbing_schedule
tag_plumbing_elements
```

## 11.2 Colocar aparatos sanitarios

```txt
place_plumbing_fixtures_by_room
```

### Reglas

```txt
Baño principal: inodoro, lavamanos, ducha.
Baño común: inodoro, lavamanos, ducha.
Cocina: fregadero.
Lavandería: toma de lavadora y drenaje.
```

## 11.3 Crear tuberías de agua fría

```txt
create_cold_water_piping
```

### Parámetros

```json
{
  "pipe_material": "PVC/PPR Cold Water",
  "main_diameter_mm": 25,
  "branch_diameter_mm": 13,
  "connect_to": "all_plumbing_fixtures"
}
```

## 11.4 Crear tuberías sanitarias

```txt
create_sanitary_piping
```

### Parámetros

```json
{
  "pipe_material": "PVC Sanitary",
  "main_diameter_mm": 100,
  "branch_diameter_mm": 50,
  "slope_percent": 2
}
```

---

# 12. Comandos HVAC básicos opcionales

## 12.1 Crear ventilación básica

```txt
create_basic_ventilation_system
```

### Debe crear

```txt
Ventilación natural sugerida.
Extractores en baños si no hay ventana directa.
Extractor o campana en cocina.
```

## 12.2 Colocar mini split opcional

```txt
place_mini_split_units
```

### Reglas

```txt
Opcional en sala.
Opcional en dormitorio principal.
Ubicar unidades interiores y exteriores.
Crear líneas básicas de refrigerante si se implementa.
```

---

# 13. Comandos de documentación

## 13.1 Crear vistas arquitectónicas

```txt
create_architectural_views
```

### Debe crear

```txt
Planta arquitectónica.
Planta acotada.
Planta de mobiliario opcional.
Planta de acabados.
Elevación frontal.
Elevación posterior.
Elevación lateral izquierda.
Elevación lateral derecha.
Sección longitudinal.
Sección transversal.
Vista 3D exterior.
Vista 3D interior opcional.
```

## 13.2 Crear vistas estructurales

```txt
create_structural_views
```

### Debe crear

```txt
Planta de cimentación.
Planta estructural.
Planta de vigas.
Detalle básico de columna.
Detalle básico de cimiento.
```

## 13.3 Crear vistas eléctricas

```txt
create_electrical_views
```

### Debe crear

```txt
Planta eléctrica de iluminación.
Planta eléctrica de tomacorrientes.
Diagrama básico de panel si es posible.
```

## 13.4 Crear vistas hidrosanitarias

```txt
create_plumbing_views
```

### Debe crear

```txt
Planta de agua potable.
Planta sanitaria.
Isométrico hidrosanitario básico si es posible.
```

---

# 14. Comandos de cotas, etiquetas y anotaciones

## 14.1 Acotar automáticamente el proyecto

```txt
auto_dimension_project
```

### Debe acotar

```txt
Dimensiones generales exteriores.
Dimensiones entre ejes.
Dimensiones de habitaciones.
Dimensiones de puertas y ventanas.
Dimensiones estructurales principales.
```

## 14.2 Etiquetar automáticamente

```txt
auto_tag_project
```

### Debe etiquetar

```txt
Habitaciones.
Puertas.
Ventanas.
Muros principales.
Columnas.
Luminarias.
Tomacorrientes.
Aparatos sanitarios.
```

## 14.3 Crear notas generales

```txt
create_general_notes
```

### Notas sugeridas

```txt
Verificar medidas en obra.
No escalar planos.
Materiales sujetos a aprobación del propietario.
Instalaciones deben cumplir normativa local aplicable.
El modelo generado por IA debe ser revisado por profesional responsable.
```

---

# 15. Comandos de schedules / tablas

## 15.1 Crear schedules completos

```txt
create_complete_schedules
```

### Debe crear

```txt
Schedule de puertas.
Schedule de ventanas.
Schedule de habitaciones.
Schedule de acabados.
Schedule de muros.
Schedule de materiales.
Schedule de luminarias.
Schedule de tomacorrientes.
Schedule de aparatos sanitarios.
Schedule estructural básico.
```

## 15.2 Crear tabla de cantidades

```txt
create_quantity_takeoff
```

### Debe calcular

```txt
Área de muros.
Área de piso.
Área de techo.
Cantidad de puertas.
Cantidad de ventanas.
Cantidad de luminarias.
Cantidad de tomacorrientes.
Cantidad de aparatos sanitarios.
Volumen aproximado de concreto.
Longitud aproximada de tuberías.
```

---

# 16. Comandos de láminas

## 16.1 Crear set completo de láminas

```txt
create_complete_sheet_set
```

### Láminas sugeridas

```txt
A001 - Portada / Información general
A101 - Planta arquitectónica
A102 - Planta acotada
A103 - Planta de acabados
A201 - Elevaciones
A301 - Secciones
S101 - Planta de cimentación
S102 - Planta estructural
E101 - Planta eléctrica iluminación
E102 - Planta eléctrica tomacorrientes
P101 - Planta hidrosanitaria agua potable
P102 - Planta sanitaria
Q101 - Tablas y cantidades
3D01 - Vista 3D general
```

## 16.2 Colocar vistas en láminas

```txt
place_views_on_complete_sheet_set
```

### Debe hacer

```txt
Colocar cada vista en su lámina correspondiente.
Ajustar escala.
Centrar viewport.
Asignar nombre de vista.
Verificar que no se salga del titleblock.
```

---

# 17. Comandos de validación BIM

## 17.1 Validar modelo completo

```txt
run_complete_model_validation
```

### Debe revisar

```txt
Muros no conectados.
Habitaciones sin cerrar.
Puertas sin muro anfitrión.
Ventanas sin muro anfitrión.
Elementos duplicados.
Elementos superpuestos.
Elementos sin material.
Elementos sin parámetros mínimos.
Warnings de Revit.
Vistas sin escala correcta.
Láminas sin vistas.
Schedules vacíos.
Circuitos eléctricos sin panel.
Aparatos sanitarios sin conexión.
```

## 17.2 Reparar errores automáticamente

```txt
auto_fix_model_issues
```

### Puede corregir

```txt
Cerrar habitaciones abiertas si es obvio.
Eliminar duplicados exactos.
Asignar materiales faltantes.
Recolocar etiquetas fuera de elementos.
Conectar muros cercanos.
Reasignar puertas/ventanas a muros válidos.
```

---

# 18. Comandos de exportación

## 18.1 Exportar documentación

```txt
export_complete_documentation
```

### Parámetros

```json
{
  "export_pdf": true,
  "export_dwg": true,
  "export_ifc": true,
  "export_schedules_csv": true,
  "output_folder": "C:/RevitAI/Exports/Casa100m2"
}
```

## 18.2 Exportar PDF

```txt
export_sheet_set_pdf
```

## 18.3 Exportar IFC

```txt
export_model_ifc
```

## 18.4 Exportar DWG

```txt
export_views_dwg
```

## 18.5 Exportar datos JSON

```txt
export_model_data_json
```

---

# 19. Comando maestro recomendado

## 19.1 Prompt-to-BIM completo

```txt
prompt_to_complete_bim_house
```

### Propósito

Recibir una instrucción humana y convertirla en un proyecto BIM completo.

### Ejemplo de prompt

```txt
Crea una casa moderna de 100 metros cuadrados, de una planta, con 3 dormitorios, 2 baños, sala, comedor, cocina, lavandería, techo metálico a dos aguas, estructura de concreto y mampostería, instalaciones eléctricas y sanitarias completas, materiales realistas, vistas, cotas, etiquetas, schedules y láminas listas para PDF.
```

### Parámetros técnicos

```json
{
  "prompt": "Crea una casa moderna de 100 metros cuadrados...",
  "target_area_m2": 100,
  "discipline_scope": [
    "architecture",
    "structure",
    "electrical",
    "plumbing",
    "materials",
    "documentation"
  ],
  "output_level": "concept_to_documentation",
  "auto_validate": true,
  "auto_fix": true,
  "export": true
}
```

### Flujo interno completo

```txt
1. parse_user_prompt
2. generate_design_brief
3. create_new_project_from_template
4. set_project_units
5. set_project_info
6. create_default_levels
7. create_structural_grids
8. generate_house_layout_100m2
9. validate_layout_area
10. create_exterior_walls
11. create_interior_walls
12. create_rooms_from_layout
13. place_doors_from_layout
14. place_windows_from_layout
15. create_floor_slab
16. create_roof_system
17. create_structural_system
18. create_default_house_materials
19. apply_architectural_materials
20. apply_structural_materials
21. create_electrical_system
22. create_plumbing_system
23. create_basic_ventilation_system
24. create_architectural_views
25. create_structural_views
26. create_electrical_views
27. create_plumbing_views
28. auto_dimension_project
29. auto_tag_project
30. create_general_notes
31. create_complete_schedules
32. create_quantity_takeoff
33. create_complete_sheet_set
34. place_views_on_complete_sheet_set
35. run_complete_model_validation
36. auto_fix_model_issues
37. save_project
38. export_complete_documentation
```

---

# 20. Tools atómicas necesarias para soportar los comandos Pro

## Proyecto

```txt
ping
launch_revit
get_revit_version
new_project
new_project_from_template
open_project
save_project
save_project_as
close_project
list_templates
set_project_units
get_project_info
set_project_info
```

## Niveles y grids

```txt
list_levels
create_level
update_level
delete_level
rename_level
list_grids
create_grid
update_grid
delete_grid
```

## Elementos generales

```txt
get_element_by_id
get_elements_by_category
get_elements_in_view
get_element_geometry
get_element_bounding_box
get_element_location
get_element_parameters
set_element_parameter
set_element_type
move_element
copy_element
rotate_element
mirror_element
align_elements
delete_element
delete_elements
pin_element
unpin_element
```

## Muros

```txt
list_wall_types
create_wall
create_wall_by_points
create_wall_chain
create_exterior_walls
create_interior_walls
update_wall_type
update_wall_height
flip_wall
join_walls
unjoin_walls
```

## Puertas y ventanas

```txt
list_door_types
list_window_types
place_door
place_window
change_door_type
change_window_type
move_door
move_window
delete_door
delete_window
```

## Pisos y techos

```txt
list_floor_types
create_floor
create_floor_by_boundary
edit_floor_boundary
list_roof_types
create_roof_by_footprint
create_roof_by_extrusion
edit_roof_boundary
create_roof_gutters
create_roof_fascia
```

## Estructura

```txt
list_column_types
place_structural_column
place_structural_columns_auto
list_beam_types
create_beam
create_beam_system
create_wall_foundation
create_strip_footings
create_slab_foundation
create_ring_beams
create_tie_beams
```

## Habitaciones

```txt
create_room
place_room
list_rooms
get_room_boundaries
get_room_area
rename_room
number_room
create_room_separator
delete_room_separator
```

## Familias

```txt
list_families
list_family_types
load_family
reload_family
place_family_instance
place_face_based_family
place_line_based_family
change_family_type
create_new_type
duplicate_type
rename_type
delete_type
```

## Materiales

```txt
list_materials
create_material
duplicate_material
assign_material_to_element
assign_material_to_layer
set_material_color
set_material_texture
set_material_appearance
delete_material
```

## Electricidad

```txt
place_electrical_panel
place_lighting_fixture
place_electrical_fixture
place_switch
place_outlet
create_lighting_circuit
create_power_circuit
connect_electrical_elements
create_conduit
create_electrical_schedule
```

## Fontanería

```txt
place_plumbing_fixture
place_pipe
connect_pipe_to_fixture
create_cold_water_piping
create_hot_water_piping
create_sanitary_piping
create_plumbing_vent
create_plumbing_schedule
```

## Vistas

```txt
list_views
create_floor_plan
create_ceiling_plan
create_section
create_elevation
create_3d_view
create_camera_view
duplicate_view
rename_view
delete_view
set_view_scale
set_view_detail_level
set_view_visual_style
set_view_crop_region
apply_view_template
hide_element_in_view
unhide_element_in_view
```

## Anotaciones

```txt
create_dimension
create_aligned_dimension
create_linear_dimension
create_angular_dimension
create_spot_elevation
create_text_note
create_tag
tag_element
tag_room
tag_door
tag_window
tag_all_elements_in_view
delete_annotation
```

## Schedules

```txt
list_schedules
create_schedule
create_door_schedule
create_window_schedule
create_room_schedule
create_material_takeoff
add_schedule_field
remove_schedule_field
filter_schedule
sort_schedule
export_schedule
```

## Sheets

```txt
list_sheets
create_sheet
rename_sheet
delete_sheet
place_view_on_sheet
move_viewport_on_sheet
remove_view_from_sheet
list_titleblocks
load_titleblock
```

## Validación

```txt
check_unconnected_walls
check_overlapping_elements
check_duplicate_elements
check_unplaced_rooms
check_room_enclosure
check_door_without_room
check_window_without_host
check_elements_missing_parameters
list_revit_warnings
resolve_warning
run_model_validation
```

## Exportación

```txt
export_pdf
export_dwg
export_ifc
export_nwc
export_image
export_schedule_csv
export_model_data_json
```

---

# 21. Prioridad de implementación

## Fase 1 - Mínimo vendible

```txt
create_complete_house_100m2
generate_house_layout_100m2
create_exterior_walls
create_interior_walls
place_doors_from_layout
place_windows_from_layout
create_floor_slab
create_roof_system
create_rooms_from_layout
auto_dimension_project
auto_tag_project
create_complete_sheet_set
export_sheet_set_pdf
```

## Fase 2 - Profesional

```txt
create_structural_system
create_default_house_materials
apply_architectural_materials
apply_structural_materials
create_complete_schedules
create_quantity_takeoff
run_complete_model_validation
auto_fix_model_issues
```

## Fase 3 - MEP

```txt
create_electrical_system
place_lights_by_room
place_outlets_by_room
place_switches_by_room
create_plumbing_system
place_plumbing_fixtures_by_room
create_cold_water_piping
create_sanitary_piping
```

## Fase 4 - Producto comercial fuerte

```txt
prompt_to_complete_bim_house
create_complete_documentation_package
export_complete_documentation
analyze_model_and_suggest_improvements
create_multiple_design_options
compare_design_options
```

---

# 22. Advertencia importante

Este sistema puede generar modelos BIM conceptuales o preliminares, pero cualquier proyecto real debe ser revisado y firmado por profesionales competentes según las normativas locales: arquitecto, ingeniero estructural, eléctrico e hidrosanitario.

La IA puede acelerar el modelado, documentación y coordinación, pero no debe reemplazar la responsabilidad técnica profesional.

---

# 23. Resumen comercial

El comando que más valor comercial tendría no es `create_wall`, sino:

```txt
prompt_to_complete_bim_house
```

Porque vende una idea clara:

```txt
Prompt → Proyecto BIM completo → Planos → Cantidades → PDF/IFC/DWG
```

Este es el tipo de funcionalidad que puede diferenciar el producto frente a un plugin común de Revit.
