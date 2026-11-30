# Revisión humana de la reserva de plaza

El revisor del diseño marca las casillas de la primera sección al contrastarlas con la especificación e indica el ID si pide un cambio. La aprobación queda en GitHub. Quien revise la implementación comprobará después los resultados de la segunda sección y registrará la evidencia en ese PR.

## Primera PR · Acuerdo sobre el comportamiento

- [ ] **AC-01 y AC-02.** ¿Se distingue pedir una plaza de ocuparla? ¿Quedan claros el doble envío simultáneo, el usuario inactivo y el conductor que solicita en su propio trayecto?
- [ ] **AC-03.** ¿La aceptación reserva una sola plaza, actualiza el estado en la misma transacción e incorpora al viajero al único grupo del trayecto?
- [ ] **AC-04 y AC-05.** ¿Se distingue el rechazo del conductor de la retirada del viajero? ¿Las reglas de escritura solo se aplican a los casos acordados?
- [ ] **AC-06.** Con una plaza, tres solicitudes y dos aceptaciones simultáneas, ¿se puede identificar quién ocupa la plaza, cuáles se cierran y quién recibe aviso? ¿Pueden el conductor y cada viajero leer su propio hilo cerrado? ¿Se bloquean los envíos en ese hilo y la lectura por parte de terceros, incluidos los otros viajeros?
- [ ] **AC-07.** ¿Distingue la especificación el resultado de una búsqueda del acceso del conductor y los ocupantes a un viaje lleno y a su grupo activo?
- [ ] **AC-08 y AC-09.** ¿Se entiende cuándo vuelve el trayecto a búsquedas, cómo sale el ocupante del grupo y por qué una nueva petición abre un chat independiente?
- [ ] **Alcance de las dos PR.** ¿Están reflejados en el plan y las tareas los criterios anteriores y las cuestiones que el equipo ha dejado abiertas?

## Segunda PR · Comprobación del resultado

- Contrastar los estados y las plazas libres antes y después de solicitar, aceptar, rechazar, retirar y cancelar. Revisar la creación de un solo grupo y las plazas de dos aceptaciones consecutivas (**AC-01 a AC-05**, **AC-08**).
- Revisar evidencia de envíos simultáneos para una misma persona y de dos aceptaciones simultáneas sobre la última plaza en SQL Server. Comprobar el resultado desde un estado inicial conocido y verificar también la solicitud que nadie intentó aceptar (**AC-02**, **AC-06**).
- Comprobar los avisos y los permisos con las identidades del conductor, de cada solicitante, de un ocupante y de un tercero. Revisar escritura, lectura de historiales y acceso al grupo tras llenarse el viaje (**AC-04**, **AC-06**, **AC-07**).
- Seguir la baja de un ocupante y la nueva solicitud de una persona cuyo privado se cerró. Comprobar la visibilidad según publicación y fecha, los dos historiales y el destino del primer mensaje nuevo (**AC-08**, **AC-09**).
