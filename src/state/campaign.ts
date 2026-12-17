import { APP_CAMPAIGN, APP_VERSION, STORAGE_KEYS } from '@/config/app';
import { campaignOf, ensureCampaign, parseCampaigns, type CampaignEntry, type CampaignLog } from '@/core/campaign/campaign';
import { createPersistedStore } from '@/core/storage/persisted';
import { dayKey, fmtDay } from '@/core/time/dates';
import { logInbox } from './events';
import { notify } from './notify';

export const campaignStore = createPersistedStore<CampaignLog>({
  key: STORAGE_KEYS.campaign,
  version: 1,
  initial: [],
  parse: parseCampaigns,
});

/** La campaña en curso en este teléfono (null si no se pudo registrar: sin almacenamiento). */
export const currentCampaign = (list: CampaignLog = campaignStore.get()): CampaignEntry | null => campaignOf(list, APP_CAMPAIGN);

/**
 * Primer arranque de una campaña nueva: guarda la fecha de inicio y lo deja en la bitácora. Una sola vez por
 * teléfono (las siguientes aperturas no hacen nada). Durante el alta (sin misión) queda sólo en la bitácora.
 */
export function registerCampaign(o: { hasMission: boolean; storageOk: boolean; now?: Date }): CampaignEntry | null {
  if (!o.storageOk) return null;
  const { list, added } = ensureCampaign(campaignStore.get(), APP_CAMPAIGN, o.now ?? new Date());
  if (!added) return null;
  campaignStore.set(list);
  const title = `Nueva campaña · C${added.n}`;
  const body = `Arranca hoy, ${fmtDay(dayKey(new Date(added.startedAt)))}. Contador de versiones reiniciado: ahora vas por C${added.n} · v${APP_VERSION}. Tus datos siguen intactos. Sin excusas.`;
  // sin sonido ni vibración: al abrir todavía no hubo un toque y el navegador los bloquea
  if (o.hasMission) notify({ log: true, quiet: true, tone: 'active', ms: 9000, title, body });
  else logInbox({ ts: Date.parse(added.startedAt), tone: 'active', title, body });
  return added;
}
