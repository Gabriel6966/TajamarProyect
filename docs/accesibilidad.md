# Accesibilidad de TajaCar

Este documento explica qué decisiones de accesibilidad tiene la app, por qué se tomaron, a quién benefician y hasta dónde llega el cumplimiento.

**Referencia:** WCAG 2.2 (Web Content Accessibility Guidelines), nivel AA.
**Páginas cubiertas:** Inicio, Calendario, Mi agenda, Ficha de evento, Hackatones, Coche compartido, Chat, Administración y Login.
**Última revisión:** 15 de diciembre de 2026.

## 1. Hasta dónde llegamos

**TajaCar cumple el nivel A completo y el nivel AA en todo lo que se ha podido medir.** Las comprobaciones se hicieron en el navegador con datos reales: contraste (también sobre fondos degradados), nombres accesibles, etiquetas, encabezados, foco visible, tamaño de los objetivos táctiles, atributos ARIA, ids duplicados, `autocomplete` y ajuste a 320 px de ancho.

No se ha podido comprobar con un lector de pantalla ni con personas con discapacidad, y no se pasó axe-core (ver el apartado 5). Por eso la afirmación correcta es "cumple AA en lo medido", no "está certificada como AA".

## 2. Decisiones y por qué se tomaron

### 2.1 Estructura y navegación

| Decisión | Por qué | Criterio WCAG | Quién se beneficia |
|---|---|---|---|
| Idioma `es` en todas las páginas | El lector de pantalla elige la voz y la pronunciación correctas | 3.1.1 | Ceguera, baja visión, dislexia con lectura en voz alta |
| Un título distinto por página | Se sabe dónde se está al cambiar de pestaña o al oír la página | 2.4.2 | Lector de pantalla, quien tiene muchas pestañas abiertas |
| Un solo H1 por página, sin saltos de nivel, con `main` y menús con nombre ("Navegación principal", "Navegación móvil") | Permite saltar por encabezados y por zonas en vez de leerlo todo | 1.3.1, 2.4.6 | Lector de pantalla, movilidad reducida (menos pulsaciones) |
| Enlace "Saltar al contenido" | Evita recorrer 7 enlaces del menú en cada página | 2.4.1 | Teclado, conmutadores, control por voz |
| `aria-current` en el enlace de la página actual | El lector anuncia "página actual"; antes solo se distinguía por el color | 1.3.1, 1.4.1 | Ceguera, baja visión, discapacidad cognitiva |
| En la ficha de un evento, Calendario se marca con `aria-current="true"` | Esa página es hija del calendario, no el calendario mismo | 1.3.1 | Lector de pantalla |

### 2.2 Percepción: contraste, color y tamaño

| Decisión | Por qué | Criterio WCAG | Quién se beneficia |
|---|---|---|---|
| Contraste mínimo de 4,5:1 en el texto | Se lee sin esfuerzo con brillo bajo, al sol o con cansancio visual | 1.4.3 | Baja visión, daltonismo, uso en exteriores |
| Enlace "← Volver al calendario" en azul oscuro (`css/accesibilidad.css`) | El verde de marca daba 3,48:1 sobre el degradado del fondo, por debajo del mínimo | 1.4.3 | Baja visión, daltonismo |
| El hackatón se distingue con la etiqueta "Hackatón" y el símbolo ◆, además del rojo | Nadie debe depender del color para entender la diferencia | 1.4.1 | Daltonismo |
| Sin desbordes a 320 px de ancho | Con zoom al 400 % no hace falta desplazarse en horizontal para leer | 1.4.4, 1.4.10 | Baja visión con zoom, pantallas pequeñas |
| El calendario mensual se desplaza solo dentro de su caja | Es una rejilla de 7 columnas; la norma permite este caso | 1.4.10 | Baja visión con zoom |
| Ninguna imagen sin texto alternativo | Las imágenes decorativas llevan `alt` vacío y no estorban | 1.1.1 | Ceguera, baja visión |

### 2.3 Teclado y foco

| Decisión | Por qué | Criterio WCAG | Quién se beneficia |
|---|---|---|---|
| Todo es alcanzable con Tab, sin `tabindex` positivos | El orden sigue el de la página y no salta | 2.1.1, 2.4.3 | Teclado, conmutadores |
| Foco visible con contorno en todos los elementos | Se ve dónde está el cursor al pulsar Tab | 2.4.7 | Teclado, baja visión |
| `scroll-padding` arriba (5 rem) y abajo (6 rem) | La cabecera fija y la barra inferior del móvil no tapan el elemento enfocado | 2.4.11 | Teclado y lupa de pantalla |
| Objetivos táctiles de al menos 24 × 24 px; los eventos del calendario mensual (clase `evento-mes`) miden 24 px | Se pulsan sin fallar | 2.5.8 | Temblores, movilidad reducida, dedos grandes, móvil en marcha |
| El diálogo de denuncia es un `<dialog>` con título y se cierra con Escape | El foco queda dentro y se vuelve al sitio de origen | 2.1.2, 4.1.2 | Teclado, lector de pantalla |

### 2.4 Formularios y avisos

| Decisión | Por qué | Criterio WCAG | Quién se beneficia |
|---|---|---|---|
| Todo campo tiene etiqueta visible y asociada | Se sabe qué se pide, sin depender del texto de ejemplo | 1.3.1, 3.3.2 | Lector de pantalla, discapacidad cognitiva, dislexia |
| `autocomplete="username"` y `"current-password"` en el login | El gestor de contraseñas rellena los campos | 1.3.5, 3.3.8 | Temblores, discapacidad cognitiva (no hay que recordar ni escribir) |
| Los errores del login usan `role="alert"` y los avisos `aria-live` | El resultado se anuncia sin tener que buscarlo | 4.1.3 | Ceguera, baja visión |
| El chat de mensajes usa `role="log"` | Los mensajes nuevos se anuncian sin quitar el foco | 4.1.3 | Lector de pantalla |
| Los botones de vista del calendario usan `aria-pressed` | Se sabe qué vista está activa | 4.1.2 | Lector de pantalla |
| Ningún botón, enlace ni campo sin nombre | Todo se puede identificar y activar | 4.1.2 | Lector de pantalla, control por voz |

### 2.5 Contenido y comprensión

| Decisión | Por qué | Criterio WCAG | Quién se beneficia |
|---|---|---|---|
| Cada evento del calendario mensual dice su nombre completo y fecha ("Evento: Charla, Lunes 7 dic · 18:00") | El texto visible se recorta con "…"; el nombre accesible no | 2.4.4, 1.3.1 | Lector de pantalla, baja visión |
| Vistas Semana, Día y Agenda además de la mensual | El calendario mensual es una rejilla visual; hay formas lineales de ver lo mismo | 1.3.2 | Lector de pantalla, discapacidad cognitiva, móvil |
| Respeto de "reducir movimiento" (`prefers-reduced-motion`) en todas las páginas | Quita transiciones y animaciones si el sistema lo pide | 2.3.3 | Trastornos vestibulares, migrañas, TDAH, autismo, sensibilidad al movimiento |
| Lenguaje claro y botones con verbos ("Publicar evento", "Solicitar plaza") | Se entiende qué hace cada botón sin contexto | 2.4.6 | Discapacidad cognitiva, personas que hablan otro idioma |

### 2.6 TajaBot

| Decisión | Por qué | Quién se beneficia |
|---|---|---|
| Se abre desde un botón con nombre y el foco pasa a la caja de texto | No hay que buscar el campo | Teclado, lector de pantalla |
| Se cierra con Escape o con el botón "Minimizar" | Se puede salir sin ratón | Teclado |
| Las respuestas están en una región `role="log"` y se anuncian | Se oye la respuesta sin buscarla | Ceguera, baja visión |
| Si se usa un lector de pantalla, la caja de texto tiene etiqueta aunque no se vea | La entrada es siempre identificable | Lector de pantalla |
| Responde en texto plano, breve y en español | No hay tablas ni listas complejas que leer | Dislexia, discapacidad cognitiva, lector de pantalla |
| Alternativa a buscar en el calendario: se pregunta en lenguaje natural | Algunas personas encuentran más fácil preguntar que navegar | Discapacidad cognitiva, baja visión, movilidad reducida |
| El borrador de un evento es un formulario con etiquetas visibles, foco en su título y errores anunciados | Se puede revisar y corregir con teclado o lector de pantalla antes de publicar | Teclado, lector de pantalla, discapacidad cognitiva |
| Nada se publica sin pulsar un botón, y se puede descartar | Control sobre lo que se hace en nombre de la persona | Discapacidad cognitiva, baja visión, quien comete errores al teclear |
| Campos y botones del borrador de al menos 44 px | Objetivos fáciles de pulsar | Movilidad reducida, temblor, pantallas táctiles |
| Aviso en el chat cuando se ocultan datos personales | La persona sabe qué se ha enviado a la IA | Toda persona usuaria; especialmente discapacidad cognitiva |
| Preguntar cómo funciona algo (normas) en vez de buscar en varias pantallas | Menos navegación para encontrar una regla | Discapacidad cognitiva, baja visión, movilidad reducida |

### 2.7 Coche compartido

| Decisión | Por qué | Quién se beneficia |
|---|---|---|
| El mapa tiene alternativa: lista de trayectos y campos de latitud y longitud | El mapa (Leaflet) se maneja con ratón; con los campos se publica y busca sin él | Teclado, lector de pantalla |
| Al elegir un evento, el destino y la hora de salida se rellenan solos | Hay menos datos que escribir | Temblores, discapacidad cognitiva, móvil |
| Las coordenadas que muestra la API son aproximadas | Se protege la privacidad (no se expone la dirección de nadie) | Todas las personas usuarias, y en especial quien teme por su seguridad |

### 2.8 Aplicación instalable y sin conexión

| Decisión | Por qué | Quién se beneficia |
|---|---|---|
| App instalable (PWA) y página "sin conexión" con aviso | Se abre como una app y se explica qué pasa si no hay red | Móvil con mala cobertura; personas que necesitan una interfaz estable |

## 3. A quién beneficia, de forma resumida

| Grupo | Qué mejora para ellos |
|---|---|
| **Ceguera y baja visión** | Nombres accesibles, `aria-current`, `aria-live`, contraste, zoom sin desbordes, orden de encabezados |
| **Daltonismo** | El color nunca es la única pista (etiqueta y ◆); contraste suficiente |
| **Solo teclado, conmutadores, control por voz** | Tab sin trampas, foco visible y no tapado, "Saltar al contenido", Escape en diálogos y TajaBot |
| **Movilidad reducida y temblores** | Objetivos de 24 px, `autocomplete`, campos rellenados al elegir un evento |
| **Dislexia** | Texto claro, etiquetas visibles, lectura en voz alta con idioma correcto |
| **Discapacidad cognitiva, TDAH, autismo** | Lenguaje claro, menú con página actual, menos movimiento, vistas lineales, TajaBot |
| **Trastornos vestibulares y migrañas** | Sin animaciones si el sistema lo pide |
| **Móvil, mala cobertura, uso al sol** | Sin desbordes a 320 px, contraste alto, app instalable, página sin conexión |

Estas mejoras no son solo para quien tiene una discapacidad permanente. También ayudan a quien tiene una lesión temporal (un brazo en cabestrillo), a quien usa el móvil en la calle y a quien lee con brillo bajo.

## 4. Lo que no cubre y por qué

| Pendiente | Efecto | Decisión |
|---|---|---|
| El mapa no se maneja con las flechas del teclado | Teclado y lector de pantalla solo usan la alternativa de coordenadas | No se hace; hay alternativa funcional y el coste es de 2 horas o más |
| El calendario mensual no es una tabla con cabeceras de día | Un lector de pantalla no lee "lunes" al recorrer cada celda | No se hace; existen las vistas Semana, Día y Agenda |
| Subtítulos o descripción de imágenes | No hay imágenes de contenido | No aplica |

## 5. Límites de la comprobación

- **Lector de pantalla:** no se ha probado con NVDA, el Narrador de Windows ni VoiceOver. Conviene recorrer cuatro flujos antes de la demo (unos 30 minutos): login, publicar evento, publicar trayecto y TajaBot.
- **axe-core y Lighthouse:** no se pudo cargar axe en el navegador durante la auditoría, así que se midió con comprobaciones propias. Para confirmarlo: Chrome → F12 → Lighthouse → solo "Accesibilidad" → Analizar, en Inicio, Calendario y Coche compartido.
- **Contraste:** se midió con los datos del día. Un color de evento nuevo o un estado distinto podría dar otro resultado.
- **Foco no tapado (2.4.11):** la protección está añadida, pero no se ha recorrido toda la app con Tab en un móvil real.
- **Personas reales:** no ha habido pruebas con usuarios con discapacidad. La auditoría detecta fallos técnicos, no sustituye esa prueba.

## 6. Cómo se mantiene

- Los estilos de accesibilidad comunes están en `src/Tajamar.Web/wwwroot/css/accesibilidad.css` y se enlazan en todas las páginas con menú. Cualquier página nueva debe enlazarlo.
- Antes de cada PR que toque HTML o CSS: todo botón con nombre, todo campo con etiqueta, textos nuevos con contraste de 4,5:1 y objetivos de al menos 24 px.
- Los menús nuevos marcan la página actual con `aria-current="page"`.
- Repetir Lighthouse antes de cada entrega.
