# TajaBot: cómo funciona, privacidad y límites

TajaBot es el asistente del chat. Usa la API de Groq (modelo `openai/gpt-oss-20b` por defecto) con llamadas a herramientas. La clave va fuera del repositorio (`dotnet user-secrets set "Groq:ApiKey" "..." --project src/Tajamar.Web`).

## Qué sabe hacer

| Herramienta | Para qué | Escribe en la base de datos |
|---|---|---|
| `buscar_eventos` | Próximos eventos, asistencia propia | No |
| `consultar_hackatones` | Fechas, estado, plazos, tamaño de equipos | No |
| `buscar_normas` | Cómo funciona la aplicación y sus normas (RAG) | No |
| `preparar_evento` | Preparar el borrador de un evento | No |

## RAG: documentación consultable

- Los documentos están en `src/Tajamar.Web/Asistente/Conocimiento/*.md` y se incrustan en el ensamblado. Se escriben a partir de las especificaciones (`specs/`) y del comportamiento implementado. **Si cambia una regla, hay que actualizar el documento.**
- Cada documento se trocea por apartados (`##`). Hoy son unos 48 fragmentos.
- La búsqueda es léxica (BM25), sin embeddings. Groq no ofrece embeddings, y otro proveedor supondría otra clave, otro servicio y otro punto de fallo. El texto es corto y acotado, y el modelo reformula la pregunta en palabras clave al llamar a la herramienta. Se normalizan los acentos y las mayúsculas, se quitan palabras vacías y las palabras se comparan por sus cinco primeras letras (solicitud, solicitudes y solicitar coinciden).
- Se devuelven como mucho 3 fragmentos, y solo si superan una puntuación mínima. Si no hay nada relevante, la herramienta lo dice y el bot responde que no lo sabe.
- El bot debe responder solo con los fragmentos y nombrar el documento.
- Coste: solo viajan al modelo los 2-3 fragmentos encontrados, no la documentación entera.
- Límite: al ser búsqueda por palabras, una pregunta sin ninguna palabra en común con el documento no encuentra nada. Si hiciera falta entender sinónimos, habría que pasar a embeddings.

## Privacidad

El cifrado no sirve aquí: el modelo tiene que leer el texto. Lo que se hace es no enviar y enmascarar:

1. Las herramientas no envían nombres ni identificadores de personas (lo comprueba un test).
2. Antes de salir hacia la IA se ocultan correos, teléfonos, DNI, NIE e IBAN, tanto en la pregunta como en lo que devuelven las herramientas (`FiltroPrivacidad`). Se sustituyen por `[correo]`, `[teléfono]`, `[documento]` e `[iban]`, y el chat avisa si se ha ocultado algo.
3. Las descripciones de los hackatones siguen yendo al bot (hasta 300 caracteres) y también pasan por el filtro.
4. Las preguntas no se guardan en el servidor.
5. La conexión con Groq va cifrada (HTTPS).

**Lo que no cubre:** los nombres propios escritos en texto libre no se detectan con reglas. Si una descripción dice "contacta con María", ese nombre llegaría a Groq. Además, Groq sigue siendo un tercero que procesa lo que recibe.

## Crear eventos desde el chat

El bot **no puede escribir en la base de datos**. `preparar_evento` valida los datos (los mismos requisitos que el formulario) y devuelve un borrador. El navegador lo muestra en una tarjeta editable y, **solo si la persona pulsa «Publicar evento»**, llama al endpoint normal `POST /api/eventos` con su sesión y su CSRF. Una instrucción oculta en un texto de usuario no puede publicar nada sin ese clic. Los hackatones se crean desde el formulario, no desde el chat.

## Accesibilidad de la tarjeta del borrador

- Es un formulario con un nombre accesible (`aria-labelledby`) y todos los campos con etiqueta visible.
- Al aparecer, el foco pasa a su título, que el lector de pantalla lee.
- Los errores se anuncian (`role="alert"`) y el estado de publicación también (`role="status"`). Tras un error el foco vuelve al botón Publicar.
- Todo se puede hacer con el teclado. Campos y botones miden al menos 44 px y tienen un contorno de foco de 3 px.
- Al publicar, el resultado lleva un enlace al evento y recibe el foco. Al descartar, el foco vuelve a la caja de pregunta.
- Los textos se pintan siempre como texto, nunca como HTML.

## Cómo probarlo

1. `dotnet test` (incluye `BaseConocimientoTests`, `FiltroPrivacidadTests` y `AsistenteTests`).
2. Con la clave de Groq puesta, preguntar: «¿qué pasa si el capitán abandona el equipo?», «¿cuánto dura el plazo de una solicitud?», «crea un evento…».
3. Escribir un correo o un teléfono en la pregunta: el chat avisa de que se han ocultado.
