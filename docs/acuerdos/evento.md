# Acuerdo: Evento

## Lo que ya dice el README
- Datos: nombre, dirección, fecha, hora y estado de finalización.
- La web es obligatoria en eventos y opcional en hackatones.
- Misma web y fecha: se muestra un aviso (no se bloquea).
- Cada hackatón se vincula a un único evento.
- Un cambio de hora o cancelación avisa a asistentes y conductores.

## Modelo propuesto

| Campo | Tipo | Obligatorio | Nota |
|---|---|---|---|
| `Id` | int IDENTITY | Sí | |
| `CreadorId` | int | Sí | Usuario que publica |
| `Nombre` | texto (200) | Sí | |
| `Direccion` | texto (300) | Sí | |
| `FechaHora` | DateTimeOffset | Sí | |
| `Web` | texto (500) | Según tipo | Opcional si es hackatón |
| `EsHackaton` | bool | Sí | Decide si la web es obligatoria |
| `Latitud`, `Longitud` | decimal | No | Mapa de trayectos |
| `Finalizado` | bool | Sí | |
| `Cancelado` | bool | Sí | |

## Relaciones
- `Asistencia`: única por `(EventoId, UsuarioId)`.
- `Hackaton.EventoId`: único.
- `Trayecto.EventoId`: opcional; vacío significa destino Tajamar.

## Por decidir
| Pregunta | Recomendación |
|---|---|
| ¿Quién edita o cancela? | Quien lo creó y el administrador |
| ¿Qué es "misma fecha"? | Mismo día en hora de Madrid |
| ¿Se borran eventos? | No, se marcan como cancelados |
| ¿Plazo del conductor ante un cambio? | 24 horas |

**Dueño:** P2. Los demás usan `EventoId` y no modifican la entidad.
