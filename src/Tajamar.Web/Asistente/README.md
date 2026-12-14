# Asistente con la API de Groq

> Implementado como agente con dos herramientas de solo lectura (`buscar_eventos` y `consultar_hackatones`).
> El equipo cambió Claude por Groq. Clave en la variable de entorno `Groq__ApiKey`; nunca en el repositorio.
> Modelo por defecto `openai/gpt-oss-20b` (`Groq__Modelo` para cambiarlo).

**Carpeta:** `src/Tajamar.Web/Asistente/` · **Responsable propuesto:** P3

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Responde preguntas sobre eventos y hackatones con datos de la base.

## Requisitos

- Previsto en el README: asistente de eventos y hackatones con la API de Claude.
- Solo usa información que el usuario puede ver.
- No envía datos personales innecesarios.
- ❓ Presupuesto, límite de uso y quién aporta la clave.

## Qué va en cada archivo

### `AsistenteEndpoints.cs`

- `POST /api/asistente`: recibe la pregunta.
- Consulta eventos y hackatones y los pasa como contexto.
- Modelo configurable, límite de longitud, de peticiones y de tiempo.
- Si falla la API, mensaje claro.

## Qué hace falta para que funcione

- Clave de API en secretos, nunca en `wwwroot`.
- Eventos y hackatones ya implementados.
- ❓ Pantalla o ventana donde se usa.

## Hecho cuando

- [ ] Responde con datos existentes.
- [ ] Dice que no lo sabe cuando no hay datos.
- [ ] La clave no llega al navegador.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `feat/008-asistente`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| Endpoint | `Añade el asistente de eventos con Claude` |
| Contexto | `Aporta eventos y hackatones al asistente` |
| Límites | `Limita el uso del asistente` |
