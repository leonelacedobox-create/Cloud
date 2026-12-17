import { parseShortcut, stripShortcut, type Shortcut } from '@/core/pwa/shortcuts';
import { startCraving } from './cravings';
import { addWater } from './days';
import { notify } from './notify';
import { profileStore } from './profile';
import { setTab } from './ui';

/** Ejecuta un acceso directo. Sin perfil (onboarding pendiente) no hace nada. */
export function runShortcut(sc: Shortcut): void {
  if (!profileStore.get()) return;
  switch (sc) {
    case 'run':
      setTab('run');
      break;
    case 'weight':
      setTab('weight');
      break;
    case 'water':
      addWater(250);
      setTab('hud');
      notify({ tone: 'water', title: '+250 ml', body: 'Agua registrada desde el acceso directo.' });
      break;
    case 'craving':
      setTab('hud');
      startCraving();
      break;
  }
}

/** Lee `?go=` al arrancar, lo ejecuta y lo borra de la URL. Devuelve el atajo usado. */
export function consumeShortcut(loc: Location = window.location, hist: History = window.history): Shortcut | null {
  const sc = parseShortcut(loc.search);
  if (!sc) return null;
  hist.replaceState(hist.state, '', stripShortcut(loc.href));
  runShortcut(sc);
  return sc;
}
