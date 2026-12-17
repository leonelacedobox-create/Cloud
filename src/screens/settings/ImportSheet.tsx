import { useState } from 'react';
import { HoldButton } from '@/components/ui/HoldButton';
import { Button } from '@/components/ui/Button';
import { KV } from '@/components/ui/KV';
import { Sheet } from '@/components/ui/Sheet';
import type { ImportCounts, KeyStatus } from '@/core/backup/restore';
import { dayKey, daysBetween, fmtDay } from '@/core/time/dates';
import { applyBackup, currentCounts, type Inspection } from '@/state/backup';

const ROWS: { k: keyof ImportCounts; label: string }[] = [
  { k: 'weights', label: 'Pesajes' },
  { k: 'runs', label: 'Carreras' },
  { k: 'days', label: 'Días' },
  { k: 'strength', label: 'Fuerza' },
  { k: 'photos', label: 'Fotos' },
];

const MARK: Record<KeyStatus, { icon: string; cls: string; note?: string }> = {
  ok: { icon: '✔', cls: 'text-ok' },
  invalid: { icon: '✕', cls: 'text-alert', note: 'dañado' },
  future: { icon: '✕', cls: 'text-alert', note: 'versión nueva' },
  missing: { icon: '—', cls: 'text-mute', note: 'vacío' },
};

function exported(iso: string): string {
  const d = new Date(iso);
  if (!iso || Number.isNaN(d.getTime())) return '—';
  const day = dayKey(d);
  const age = daysBetween(day, dayKey());
  return `${fmtDay(day)} · ${age <= 0 ? 'hoy' : age === 1 ? 'ayer' : `hace ${age} días`}`;
}

/** Vista previa del respaldo elegido y reemplazo total (mantener presionado). */
export function ImportSheet({ ins, onClose, onPickAnother }: { ins: Inspection; onClose: () => void; onPickAnother: () => void }) {
  const [err, setErr] = useState<string | null>(null);

  if (!ins.ok) {
    return (
      <Sheet open title="Importar respaldo" tone="alert" onClose={onClose}>
        <p className="text-2xl font-black uppercase tracking-[0.05em] text-alert">✕ Archivo rechazado</p>
        <p className="mt-2 text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">{ins.error}</p>
        <p className="mt-1 truncate text-[10px] uppercase tracking-[0.15em] text-dim">{ins.fileName}</p>
        <p className="mt-3 text-[10px] uppercase leading-relaxed tracking-[0.12em] text-dim">No se tocó nada de lo que hay en este teléfono.</p>
        <Button className="mt-4" tone="ghost" onClick={onPickAnother}>
          Elegir otro archivo
        </Button>
      </Sheet>
    );
  }

  const { backup, plan } = ins;
  const now = currentCounts();
  const lose = ROWS.filter((r) => plan.counts[r.k] < now[r.k]);

  return (
    <Sheet open title="Importar respaldo" tone={plan.ok ? 'active' : 'alert'} onClose={onClose}>
      <p className="truncate text-[10px] uppercase tracking-[0.15em] text-dim">{ins.fileName}</p>
      <dl className="mt-2">
        <KV k="Exportado" v={exported(backup.exportedAt)} />
        <KV k="Versión de la app" v={backup.version ? `v${backup.version}` : '—'} tone="text-dim" />
      </dl>

      {plan.ok && (
        <table className="mt-3 w-full text-xs tabular-nums">
          <caption className="sr-only">Datos en el teléfono comparados con el respaldo</caption>
          <thead>
            <tr className="text-[10px] uppercase tracking-[0.2em] text-dim">
              <th scope="col" className="py-1 text-left font-normal">Dato</th>
              <th scope="col" className="py-1 text-right font-normal">Ahora</th>
              <th scope="col" className="py-1 text-right font-normal">Respaldo</th>
            </tr>
          </thead>
          <tbody>
            {ROWS.map((r) => {
              const down = plan.counts[r.k] < now[r.k];
              return (
                <tr key={r.k} className="border-t border-line">
                  <th scope="row" className="py-1.5 text-left text-[10px] font-normal uppercase tracking-[0.2em] text-dim">
                    {r.label}
                  </th>
                  <td className="py-1.5 text-right text-dim">{now[r.k]}</td>
                  <td className={`py-1.5 text-right font-bold ${down ? 'text-alert' : 'text-ink'}`}>
                    {down && <span aria-hidden>▼ </span>}
                    {plan.counts[r.k]}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      )}

      <ul className="mt-3 grid grid-cols-2 gap-x-3 gap-y-1 text-[10px] uppercase tracking-[0.12em]" aria-label="Estado por sección">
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
        <p key={w} className="mt-2 text-[10px] uppercase leading-relaxed tracking-[0.12em] text-active">
          ▲ {w}
        </p>
      ))}

      {plan.ok ? (
        <>
          <p className="mt-4 text-[11px] font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">
            Reemplaza todo lo que hay en este teléfono (queda una copia para deshacer).
            {lose.length > 0 && ` Perdés ${lose.map((r) => `${now[r.k] - plan.counts[r.k]} ${r.label.toLowerCase()}`).join(', ')}.`}
          </p>
          <HoldButton
            className="mt-3"
            onConfirm={async () => {
              setErr(null);
              const r = await applyBackup(backup, plan);
              if (!r.ok) setErr(r.error);
            }}
          >
            Mantener para reemplazar
          </HoldButton>
          {err && <p className="mt-2 text-xs font-bold uppercase tracking-[0.1em] text-alert">✕ {err}</p>}
        </>
      ) : (
        <Button className="mt-4" tone="ghost" onClick={onPickAnother}>
          Elegir otro archivo
        </Button>
      )}
    </Sheet>
  );
}
