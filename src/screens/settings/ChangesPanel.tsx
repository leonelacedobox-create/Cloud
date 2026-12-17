import { useEffect, useMemo, useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Field } from '@/components/ui/Field';
import { KV } from '@/components/ui/KV';
import { Segmented } from '@/components/ui/Segmented';
import { compareApp } from '@/core/backup/restore';
import { versionTag } from '@/core/campaign/campaign';
import { searchChanges, type CampaignLog, type Change } from '@/core/changes/changelog';
import { useStore } from '@/core/storage/persisted';
import { dayKey, fmtDay } from '@/core/time/dates';
import { currentApp, loadChangelog } from '@/state/changes';
import { uiStore } from '@/state/ui';

const PAGE = 8;

/** Qué cambió en cada versión, dentro de la app: lo de la última actualización marcado, con búsqueda y por campaña. */
export function ChangesPanel() {
  const { lastUpdate } = useStore(uiStore);
  const [logs, setLogs] = useState<CampaignLog[] | null>(null);
  const [failed, setFailed] = useState(false);
  const cur = currentApp();
  const [campaign, setCampaign] = useState(String(cur.campaign));
  const [q, setQ] = useState('');
  const [shown, setShown] = useState(PAGE);

  useEffect(() => {
    let alive = true;
    loadChangelog().then(
      (l) => alive && setLogs(l),
      () => alive && setFailed(true),
    );
    return () => {
      alive = false;
    };
  }, []);

  const log = logs?.find((l) => String(l.campaign) === campaign) ?? logs?.[0] ?? null;
  const list = useMemo(() => (log ? searchChanges(log.changes, q) : []), [log, q]);
  // «nuevo» = llegó en la última actualización anunciada
  const fresh = (c: Change) => !!lastUpdate && compareApp(c, lastUpdate.from) > 0 && compareApp(c, lastUpdate.to) <= 0;
  const options = (logs ?? []).map((l) => ({ value: String(l.campaign), label: `Campaña ${l.campaign}` }));

  return (
    <HudFrame label="Registro de cambios">
      <dl>
        <KV k="Versión instalada" v={versionTag(cur.version, cur.campaign)} tone="text-active" />
        {lastUpdate && <KV k="Última actualización" v={`desde v${lastUpdate.from.version} · ${fmtDay(dayKey(new Date(lastUpdate.at)))}`} tone="text-dim" />}
      </dl>
      {failed && <p className="mt-3 text-xs font-bold uppercase tracking-[0.1em] text-alert">No se pudo cargar el registro (sin conexión y sin caché).</p>}
      {!logs && !failed && <p className="mt-3 text-[0.625rem] uppercase tracking-[0.15em] text-dim">Cargando registro…</p>}
      {logs && log && (
        <>
          {options.length > 1 && (
            <div className="mt-3">
              <Segmented
                full
                label="Campaña"
                value={String(log.campaign)}
                options={options}
                onChange={(v) => {
                  setCampaign(v);
                  setShown(PAGE);
                }}
              />
            </div>
          )}
          <Field
            className="mt-3"
            label="Buscar en los cambios"
            type="search"
            value={q}
            placeholder="gps, respaldo…"
            onChange={(e) => {
              setQ(e.target.value);
              setShown(PAGE);
            }}
          />
          <p className="mt-3 text-[0.625rem] uppercase tracking-[0.15em] text-dim" aria-live="polite">
            {q.trim() ? `${list.length} de ${log.changes.length} versiones` : `${log.changes.length} versiones · ${log.span}`}
          </p>
          <ol className="mt-1" aria-label={`Cambios de la campaña ${log.campaign}`}>
            {list.slice(0, shown).map((c) => {
              const isNew = fresh(c);
              return (
                <li key={`${c.version}-${c.tag ?? ''}`} className="border-b border-line py-2 last:border-b-0" data-new={isNew || undefined}>
                  <p className="flex flex-wrap items-baseline gap-x-2 text-[0.625rem] font-bold uppercase tracking-[0.15em]">
                    <span className={isNew ? 'text-active' : 'text-ink'}>{versionTag(c.version, c.campaign)}</span>
                    {c.tag && <span className="text-dim">· {c.tag}</span>}
                    {isNew && <span className="border border-active px-1 text-active">Nuevo</span>}
                  </p>
                  <p className="mt-1 text-xs leading-relaxed text-ink/85">{c.text}</p>
                </li>
              );
            })}
          </ol>
          {list.length === 0 && <p className="mt-2 text-xs uppercase tracking-[0.12em] text-dim">Nada con «{q.trim()}».</p>}
          {list.length > shown && (
            <button
              type="button"
              onClick={() => setShown((n) => n + PAGE * 2)}
              className="mt-2 min-h-11 w-full border border-line px-3 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-ink"
            >
              Ver {Math.min(PAGE * 2, list.length - shown)} más · quedan {list.length - shown}
            </button>
          )}
        </>
      )}
    </HudFrame>
  );
}
