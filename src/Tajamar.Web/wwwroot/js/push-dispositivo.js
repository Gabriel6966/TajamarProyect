// Limpia el dispositivo actual cuando se cierra la sesión de la app.
export async function dejarDeRecibirPush() {
  try {
    const registro = await navigator.serviceWorker?.getRegistration();
    if (!registro) return;

    await Promise.allSettled([
      registro.pushManager?.getSubscription().then(suscripcion => suscripcion?.unsubscribe()),
      registro.getNotifications?.({ tag: "avisos-trayecto" }).then(avisos => avisos.forEach(aviso => aviso.close()))
    ]);
  } catch {
    // Si el navegador no puede limpiar su registro, el cierre de sesión puede continuar.
  }
}