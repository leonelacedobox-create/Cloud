import { useMemo, useState } from 'react';
import { versionTag } from '@/core/campaign/campaign';
import { HoldButton } from '@/components/ui/HoldButton';
import { Button } from '@/components/ui/Button';
import { KV } from '@/components/ui/KV';
import { Segmented } from '@/components/ui/Segmented';
import { Sheet } from '@/components/ui/Sheet';
import type { ImportCounts, KeyStatus } from '@/core/backup/restore';
import { dayKey, daysBetween, fmtDay } from '@/core/time/dates';
import { applyBackup, canMerge, currentCounts, mergedBackup, type Inspection } from '@/state/backup';

const ROWS: { k: keyof ImportCounts; label: string }[] = [
  { k: 'weights', label: 'Pesajes' },
  { k: 'runs', label: 'Carreras' },
  { k: 'days', label: 'Días' },
  { k: 'strength', label: 'Fuerza' },
  { k: 'workouts', label: 'Sesiones' },
  { k: 'photos', label: 'Fotos' },
];

type Mode = 'merge' | 'replace';
const MODES = [
  { value: 'merge', label: 'Combinar' },
  { value: 'replace', label: 'Reemplazar' },
] as const;

const MARK: Record<KeyStatus, { icon: string; cls: string; note?: string }> = {
  ok: { icon: '✔', cls: 'text-ok' },
  invalid: { icon: '✕', cls: 'text-alert', note: 'dañado' },
  future: { icon: '✕', cls: 'text-alert', note: 'versión nueva' },
  missing: { icon: '—', cls: 'text-dim', note: 'vacío' },
};

function exported(iso: string): string {
  const d = new Date(iso);
  if (!iso || Number.isNaN(d.getTime())) return '—';
  const day = dayKey(d);
  const age = daysBetween(day, dayKey());
  return `${fmtDay(day)} · ${age <= 0 ? 'hoy' : age === 1 ? 'ayer' : `hace ${age} días`}`;
}

/** Vista previa del respaldo elegido y reemplazo total (mantener presionado). */
export function ImportSheet({ ins, onClose, onPickAnother, title = 'Importar respaldo' }: { ins: Inspection; onClose: () => void; onPickAnother?: () => void; title?: string }) {
  const [err, setErr] = useState<string | null>(null);
  // Combinar solo sobre una misión existente y con un respaldo sano.
  const merged = useMemo(() => (ins.ok && ins.plan.ok && canMerge() ? mergedBackup(ins.backup, ins.plan) : null), [ins]);
  const [mode, setMode] = useState<Mode>(merged ? 'merge' : 'replace');

  if (!ins.ok) {
    return (
      <Sheet open title={title} tone="alert" onClose={onClose}>
        <p className="text-2xl font-black uppercase tracking-[0.05em] text-alert">✕ Archivo rechazado</p>
        <p className="mt-2 text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">{ins.error}</p>
        <p className="mt-1 truncate text-[0.625rem] uppercase tracking-[0.15em] text-dim">{ins.fileName}</p>
        <p className="mt-3 text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">No se tocó nada de lo que hay en este teléfono.</p>
        <Button className="mt-4" tone="ghost" onClick={onPickAnother ?? onClose}>
          {onPickAnother ? 'Elegir otro archivo' : 'Cerrar'}
        </Button>
      </Sheet>
    );
  }

  const { backup, plan } = ins;
  const now = currentCounts();
  const merging = mode === 'merge' && merged !== null;
  const target = merging ? merged : { backup, plan };
  const result = target.plan.counts;
  const lose = ROWS.filter((r) => result[r.k] < now[r.k]);
  const apply = async () => {
    setErr(null);
    const r = await applyBackup(target.backup, target.plan, { kind: merging ? 'merge' : 'import' });
    if (!r.ok) setErr(r.error);
  };

  return (
    <Sheet open title={title} tone={plan.ok ? 'active' : 'alert'} onClose={onClose}>
      <p className="truncate text-[0.625rem] uppercase tracking-[0.15em] text-dim">{ins.fileName}</p>
      <dl className="mt-2">
        <KV k="Exportado" v={exported(backup.exportedAt)} />
        <KV k="Versión de la app" v={backup.version ? versionTag(backup.version, backup.campaign ?? 1) : '—'} tone="text-dim" />
      </dl>

      {merged && (
        <div className="mt-3">
          <Segmented full label="Modo de importación" value={mode} options={MODES} onChange={setMode} />
        </div>
      )}

      {plan.ok && (
        <table className="mt-3 w-full text-xs tabular-nums">
          <caption className="sr-only">Datos en el teléfono, en el respaldo y lo que queda al {merging ? 'combinar' : 'reemplazar'}</caption>
          <thead>
            <tr className="text-[0.625rem] uppercase tracking-[0.2em] text-dim">
              <th scope="col" className="py-1 text-left font-normal">Dato</th>
              <th scope="col" className="py-1 text-right font-normal">Ahora</th>
              <th scope="col" className="py-1 text-right font-normal">Respaldo</th>
              <th scope="col" className="py-1 text-right font-normal">Queda</th>
            </tr>
          </thead>
          <tbody>
            {ROWS.map((r) => {
              const down = result[r.k] < now[r.k];
              return (
                <tr key={r.k} className="border-t border-line">
                  <th scope="row" className="py-1.5 text-left text-[0.625rem] font-normal uppercase tracking-[0.2em] text-dim">
                    {r.label}
                  </th>
                  <td className="py-1.5 text-right text-dim">{now[r.k]}</td>
                  <td className="py-1.5 text-right text-dim">{plan.counts[r.k]}</td>
                  <td className={`py-1.5 text-right font-bold ${down ? 'text-alert' : 'text-ink'}`}>
                    {down && <span aria-hidden>▼ </span>}
                    {result[r.k]}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      )}

      <ul className="mt-3 grid grid-cols-2 gap-x-3 gap-y-1 text-[0.625rem] uppercase tracking-[0.12em]" aria-label="Estado por sección">
        {plan.entries.map((e) => {
          const m = MARK[e.status];
          return (
            <li key={e.name} className={`truncate ${m.cls}`}>
              <span aria-hidden>{m.icon}</span> {e.label}
              {m.note && <span className="text-dim"> · {m.note}</span>}
            </li>
          );
        })}
      </ul>

      {plan.blockers.map((b) => (
        <p key={b} className="mt-3 text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">
          ✕ {b}
        </p>
      ))}
      {plan.warnings.map((w) => (
        <p key={w} className="mt-2 text-[0.625rem] uppercase leading-relaxed tracking-[0.12em] text-active">
          ▲ {w}
        </p>
      ))}

      {plan.ok ? (
        <>
          {merging ? (
            <p className="mt-4 text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-active">
              Suma el historial del respaldo al de este teléfono. Perfil, ajustes y avisos quedan como están. Queda una copia para deshacer.
            </p>
          ) : (
            <p className="mt-4 text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">
              Reemplaza todo lo que hay en este teléfono (queda una copia para deshacer).
              {lose.length > 0 && ` Perdés ${lose.map((r) => `${now[r.k] - result[r.k]} ${r.label.toLowerCase()}`).join(', ')}.`}
            </p>
          )}
          <HoldButton className="mt-3" tone={merging ? 'active' : 'alert'} onConfirm={apply}>
            {merging ? 'Mantener para combinar' : 'Mantener para reemplazar'}
          </HoldButton>
          {err && <p className="mt-2 text-xs font-bold uppercase tracking-[0.1em] text-alert">✕ {err}</p>}
        </>
      ) : (
        <Button className="mt-4" tone="ghost" onClick={onPickAnother ?? onClose}>
          {onPickAnother ? 'Elegir otro archivo' : 'Cerrar'}
        </Button>
      )}
    </Sheet>
  );
}
