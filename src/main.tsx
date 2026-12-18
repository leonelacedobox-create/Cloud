import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { watchLongTasks } from '@/core/device/perf';
import '@/styles/index.css';
import { App } from '@/App';
import { APP_VERSION } from '@/config/app';
import { isStandalone } from '@/core/device/displayMode';
import { registerServiceWorker } from '@/core/pwa/register';
import { requestPersist } from '@/core/storage/persist';
import { readBoot, registerBoot } from '@/core/storage/bootRecord';
import { getLocalStorage } from '@/core/storage/localStore';
import { setWriteErrorHandler, setWriteRecoveredHandler } from '@/core/storage/persisted';
import { notify } from '@/state/notify';
import { autoSnapshotIfNewDay, consumeImported, scheduleEmergencyCopy } from '@/state/backup';
import { registerCampaign } from '@/state/campaign';
import { checkWhatsNew } from '@/state/changes';
import { tidySim } from '@/state/sim';
import { shrinkOversizedPhotos } from '@/state/media';
import { profileStore } from '@/state/profile';
import { listenInstall, trackServiceWorker } from '@/state/pwa';
import { consumeShortcut } from '@/state/shortcuts';
import { recoverActiveRun, recoverFromVault, rescueUnsavedRuns } from '@/state/run';
import { recoverEvac } from '@/modules/evacuation/session';
import { startTheme } from '@/state/theme';
import { startVoice } from '@/state/voice';
import { startFocusWatch } from '@/state/focus';
import { startZoomLock } from '@/state/zoomLock';
import { setTab } from '@/state/ui';

startTheme();
startVoice();
setWriteErrorHandler((_key, _e, fresh) => {
  // a la bitácora y con sonido sólo la primera vez por store: si la bitácora tampoco entra, anotarlo de nuevo fallaría
  // y volvería a avisar en bucle. Las siguientes fallas sólo lo vuelven a mostrar arriba.
  notify({ log: fresh, quiet: !fresh, key: 'storage', tone: 'alert', title: 'Almacenamiento lleno', body: 'Los últimos cambios no se guardaron en disco. Exportá un respaldo (los incluye); después liberá lugar en Ajustes → Almacenamiento (compactar rutas viejas, borrar fotos).', ms: 0 });
  // la copia de emergencia sí se renueva con cada falla: tiene que llevar lo último
  scheduleEmergencyCopy((first) => {
    if (first) notify({ log: true, key: 'storage-copy', tone: 'active', title: 'Copia de emergencia guardada', body: 'Lo que no entró quedó en una copia de emergencia en el teléfono (Ajustes → Respaldo). Si cerrás la app antes de liberar lugar, recuperalo de ahí.' });
  });
});
setWriteRecoveredHandler(() =>
  notify({ log: true, key: 'storage', tone: 'ok', title: 'Cambios guardados', body: 'Se liberó lugar: lo que no había entrado ya está en disco.' }),
);

// Fuera de React: un solo registro por carga (StrictMode duplica efectos en dev).
const store = getLocalStorage();
const prevBootVersion = store ? (readBoot(store)?.version ?? null) : null;
const boot = registerBoot(store, APP_VERSION);

// Si el sistema mató la app en plena carrera, se recupera en pausa (manda sobre cualquier atajo).
// La evacuación en curso vuelve con su carrera (o se descarta si la carrera no volvió).
if (recoverActiveRun()) {
  setTab('run');
  recoverEvac();
} else {
  consumeShortcut();
  // localStorage lleno durante la carrera: la copia quedó en IndexedDB
  void recoverFromVault().then((ok) => {
    if (ok) setTab('run');
    recoverEvac();
  });
}
// Carreras que no entraron al historial por falta de espacio: pasan solas cuando se puede.
void rescueUnsavedRuns();
startZoomLock();
startFocusWatch();

// Recarga posterior a importar un respaldo (o a deshacerlo): confirmar qué quedó.
const done = consumeImported();
if (done?.kind === 'sim-on' || done?.kind === 'sim-off') {
  setTab('hud');
  const { weights, runs, days } = done.counts;
  notify(
    done.kind === 'sim-on'
      ? { tone: 'active', title: 'Modo simulación', body: `Campaña de prueba cargada: ${weights} pesajes · ${runs} carreras · ${days} días. Tus datos reales esperan en el teléfono: salí desde la franja de arriba.` }
      : { log: true, tone: 'ok', title: 'Simulación terminada', body: `Volvieron tus datos reales: ${weights} pesajes · ${runs} carreras · ${days} días.` },
  );
} else if (done) {
  setTab('hud');
  const { weights, runs, days } = done.counts;
  const n = (v: number, one: string, many: string) => `${v} ${v === 1 ? one : many}`;
  notify({
    log: true,
    tone: done.kind === 'undo' ? 'active' : 'ok',
    title: done.kind === 'undo' ? 'Importación deshecha' : done.kind === 'merge' ? 'Respaldo combinado' : 'Respaldo importado',
    body: `${n(weights, 'pesaje', 'pesajes')} · ${n(runs, 'carrera', 'carreras')} · ${n(days, 'día', 'días')}`,
  });
}

// Primera apertura de una campaña nueva (contador de versiones reiniciado): fecha de inicio + aviso, una vez.
registerCampaign({ storageOk: boot !== null, hasMission: profileStore.get() !== null });

listenInstall(() => {
  void requestPersist();
  notify({ log: true, tone: 'ok', title: 'App instalada', body: 'Abrila desde la pantalla de inicio: pantalla completa y sin red.' });
});

watchLongTasks();
createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App boot={boot} />
  </StrictMode>,
);

registerServiceWorker(trackServiceWorker);

// Fotos que entraron pasadas de tamaño (respaldo viejo o editado): se achican solas, fuera del arranque.
setTimeout(() => void shrinkOversizedPhotos(), 9000);

// Fuera de simulación, la copia de los datos reales que la sostenía ya no hace falta.
setTimeout(() => void tidySim(), 6000);

// Novedades de la versión: una vez por actualización, después de los avisos del arranque.
setTimeout(() => void checkWhatsNew(prevBootVersion), 2500);

// Copia automática del día en la bóveda local, fuera del arranque; y si el día cambia con la app abierta.
setTimeout(() => void autoSnapshotIfNewDay(), 4000);
document.addEventListener('visibilitychange', () => document.visibilityState === 'visible' && void autoSnapshotIfNewDay());
setInterval(() => document.visibilityState === 'visible' && void autoSnapshotIfNewDay(), 30 * 60e3);

// Instalada: pedir que el navegador nunca borre los datos (Chrome lo concede sin preguntar).
if (isStandalone()) void requestPersist();
