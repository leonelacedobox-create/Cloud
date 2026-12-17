import { APP_CAMPAIGN, APP_VERSION } from '@/config/app';
import { versionTag } from '@/core/campaign/campaign';
import { changesBetween, novelty, parseChangelog, type CampaignLog } from '@/core/changes/changelog';
import { updateAllowed } from '@/core/pwa/update';
import { notify } from './notify';
import { profileStore } from './profile';
import { runStore } from './run';
import { uiStore, type AppRef } from './ui';

let cache: Promise<CampaignLog[]> | null = null;
/** El registro (CHANGELOG.md) va en un pedazo aparte: se baja solo cuando se lo necesita (y queda en caché offline). */
export function loadChangelog(): Promise<CampaignLog[]> {
  cache ??= import('../../CHANGELOG.md?raw').then((m) => parseChangelog(m.default));
  return cache;
}

export const currentApp = (): AppRef => ({ version: APP_VERSION, campaign: APP_CAMPAIGN });
const same = (a: AppRef | null, b: AppRef) => !!a && a.version === b.version && a.campaign === b.campaign;

const clip = (s: string, n: number) => (s.length > n ? `${s.slice(0, n - 1).trimEnd()}…` : s);

/**
 * Al arrancar: si la app se actualizó desde la última vez, lo anuncia una sola vez (aviso + campana) con cuántos
 * cambios trae; en el alta o con la misma versión solo lo anota. Con una carrera en curso espera al próximo arranque.
 */
export async function checkWhatsNew(prevBoot: string | null, now = new Date()): Promise<AppRef | null> {
  if (!updateAllowed(runStore.get().status)) return null;
  const cur = currentApp();
  const ui = uiStore.get();
  const n = novelty(ui.appSeen, prevBoot, cur, profileStore.get() !== null);
  if (n.kind !== 'update') {
    if (!same(ui.appSeen, cur)) uiStore.set((s) => ({ ...s, appSeen: cur }));
    return null;
  }
  let list: ReturnType<typeof changesBetween> = [];
  try {
    list = changesBetween(await loadChangelog(), n.from, cur);
  } catch {
    // sin el registro (offline sin caché): se anuncia igual, sin el detalle
  }
  uiStore.set((s) => ({ ...s, appSeen: cur, lastUpdate: { from: n.from, to: cur, at: now.toISOString() } }));
  const lead = list[0] ? ` Último: ${clip(list[0].text, 90)}` : '';
  notify({
    tone: 'active',
    log: true,
    key: 'whats-new',
    title: `Actualizado · ${versionTag(cur.version, cur.campaign)}`,
    body: `${list.length ? `${list.length} cambio${list.length === 1 ? '' : 's'} desde v${n.from.version}.` : `Desde v${n.from.version}.`}${lead} Ajustes → Registro de cambios.`,
  });
  return n.from;
}
