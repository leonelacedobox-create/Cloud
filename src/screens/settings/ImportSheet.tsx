import { useMemo, useState } from 'react';
import { versionTag } from '@/core/campaign/campaign';
import { HoldButton } from '@/components/ui/HoldButton';
import { Button } from '@/components/ui/Button';
import { KV } from '@/components/ui/KV';
import { Segmented } from '@/components/ui/Segmented';
import { Sheet } from '@/components/ui/Sheet';
import { Toggle } from '@/components/ui/Toggle';
import { fingerprint } from '@/core/backup/backup';
import type { Integrity } from '@/core/backup/contents';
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
/** Filas de C2 que solo aparecen si hay algo en el teléfono, en el respaldo o en el resultado. */
const EXTRA: { k: keyof ImportCounts; label: string }[] = [
  { k: 'measures', label: 'Medidas' },
  { k: 'cravings', label: 'Antojos' },
  { k: 'caffeine', label: 'Cafeína' },
  { k: 'pains', label: 'Dolores' },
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
  // archivo tocado desde que se exportó: hay que decir que sí a sabiendas
  const [accepted, setAccepted] = useState(false);
  // respaldo exportado en simulación: datos de prueba, hay que querer meterlos
  const [simOk, setSimOk] = useState(false);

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
  const rows = [...ROWS, ...EXTRA.filter((r) => now[r.k] + plan.counts[r.k] + result[r.k] > 0)];
  const lose = rows.filter((r) => result[r.k] < now[r.k]);
  const tampered = plan.integrity.sum === 'mismatch' || plan.integrity.short.length > 0;
  const simFile = backup.sim === true;
  const ready = plan.ok && (!tampered || accepted) && (!simFile || simOk);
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
        <Seal integrity={plan.integrity} sum={backup.sum} />
      </dl>

      {tampered && (
        <div className="mt-3 border border-alert p-2" data-tampered>
          <p className="text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-alert">
            ⚠ El archivo cambió desde que se exportó: se editó a mano o llegó cortado.
          </p>
          {plan.integrity.short.length > 0 && (
            <p className="mt-1 text-[0.625rem] uppercase leading-relaxed tracking-[0.12em] text-alert">Conteo distinto en: {plan.integrity.short.join(', ')}.</p>
          )}
          {plan.ok && <Toggle label="Lo revisé: importar igual" hint="Cada sección igual pasa por su validación" on={accepted} onChange={setAccepted} />}
        </div>
      )}

      {simFile && (
        <div className="mt-3 border border-active p-2" data-simfile>
          <p className="text-xs font-bold uppercase leading-relaxed tracking-[0.1em] text-active">
            ◆ Es un respaldo del modo simulación: datos de prueba, no tu campaña.
            {merged ? ' Combinarlo mezcla registros que no son tuyos.' : ''}
          </p>
          {plan.ok && <Toggle label="Importar datos de prueba igual" hint="Después se limpian desde Ajustes → Modo simulación" on={simOk} onChange={setSimOk} />}
        </div>
      )}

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
            {rows.map((r) => {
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
      {plan.warnings.filter((w) => !(simFile && w.includes('modo simulación'))).map((w) => (
        <p key={w} className="mt-2 text-[0.625rem] uppercase leading-relaxed tracking-[0.12em] text-active">
          ▲ {w}
        </p>
      ))}

      {ready ? (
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

/** Huella del archivo: la misma que se vio al exportarlo, y si el contenido todavía le corresponde. */
function Seal({ integrity, sum }: { integrity: Integrity; sum: string | undefined }) {
  const fp = fingerprint(sum);
  if (integrity.sum === 'absent' || !fp) return <KV k="Huella" v="Sin huella · anterior a C2 v0.0.81" tone="text-dim" />;
  const ok = integrity.sum === 'ok' && integrity.short.length === 0;
  return (
    <KV
      k="Huella"
      v={
        <span data-seal={ok ? 'ok' : 'bad'}>
          <span className="tabular-nums tracking-[0.1em]">{fp}</span> · {ok ? '✔ íntegro' : '✕ no coincide'}
        </span>
      }
      tone={ok ? 'text-ok' : 'text-alert'}
    />
  );
}
