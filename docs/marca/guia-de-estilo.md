# Guía de estilo · continuación de TechTalks Tajamar

**Fuente:** https://charlasalumnostajamar.azurewebsites.net, consultada el 4 de diciembre de 2026.
**Alcance:** vistas las pantallas de acceso y registro. Los componentes internos (menú, tarjetas, modales, calendario) salen de la hoja de estilos, sin verlos en pantalla.

## Colores

| Variable | Valor | Uso en la web actual |
|---|---|---|
| `--azul` | `#314B78` | Botón principal, badges |
| `--azul-hover` | `#41619A` | Botón azul al pasar el ratón |
| `--azul-oscuro` | `#20324E` | Cabecera del calendario |
| `--verde` | `#527C58` | Menú activo, botones |
| `--verde-oscuro` | `#40685C` | Botones del calendario |
| `--verde-hover` | `#578E73` | Hover |
| `--verde-medio` | `#749D78` | Menús desplegables |
| `--verde-cabecera` | `#7CA982` | Cabecera de modales |
| `--verde-claro` | `#A9CEAE` | Tarjeta de acceso y registro |
| `--secundario` | `#6A8D92` | Botón secundario |
| `--morado` | `#4651C5` | Contadores |
| `--fondo` | `#FDFAFA` | Fondo de página |
| `--crema` | `#F9F5EC` | Tarjetas |
| `--crema-cabecera` | `#F5ECD5` | Pestañas |
| `--texto` | `#212529` | Texto |

**Fondo de página:** degradado de abajo arriba, verde `rgba(122,168,128,.5)` a `#FDFAFA` al 60 %.

## Tipografía

| Elemento | Fuente |
|---|---|
| Títulos, menú, desplegables | Montserrat (700 en títulos, 28 px en acceso) |
| Párrafos y enlaces | Nunito Sans, 16 px |
| `h2` a `h5`, `span` | Hind Guntur |
| Etiquetas y botón de acceso | Poppins, 15 px |

Para simplificar, la propuesta es usar solo **Montserrat** (títulos) y **Nunito Sans** (resto).

## Formas

| Elemento | Estilo |
|---|---|
| Campos | Radio 6 px, sombra interior suave, foco verde |
| Botones | Radio 6 a 8 px |
| Menú y filtros | Píldora, radio 20 px |
| Tarjetas | Radio 15 px, sombra y leve elevación al pasar |
| Modales | Radio 10 px, cabecera verde |

## Componentes
- **Acceso y registro:** tarjeta verde centrada en dos columnas (ilustración o logo y formulario), botón azul a todo el ancho.
- **Campos obligatorios:** asterisco rojo.
- **Correo:** usuario con el sufijo fijo `@tajamar365.com`.
- **Base:** Bootstrap 5.3.3 e iconos Font Awesome.

## Accesibilidad: mejoras recomendadas

| Combinación | Contraste | Recomendación |
|---|---|---|
| Blanco sobre `#314B78` | 8,7 | Correcto |
| Blanco sobre `#527C58` | 4,8 | Correcto |
| `#3D3D3D` sobre `#527C58` (menú activo) | 2,3 | Usar texto blanco |
| `#3D3D3D` sobre `#749D78` (desplegable) | 3,5 | Usar fondo `#A9CEAE` |
| Blanco sobre `#7CA982` | 2,7 | Usar texto `#212529` |
| Blanco sobre `#6A8D92` | 3,6 | Usar `#577478` |
| `#6C757D` sobre `#A9CEAE` | 2,7 | Usar texto `#212529` |

Para texto normal el mínimo es 4,5.

## Pendiente
- [ ] Revisar las pantallas internas con sesión iniciada
- [ ] Pedir el logo e ilustraciones originales y permiso de uso
