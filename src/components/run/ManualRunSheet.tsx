import { useState } from 'react';
import { Button } from '@/components/ui/Button';
import { Field } from '@/components/ui/Field';
import { Sheet } from '@/components/ui/Sheet';
import { parseDecimal } from '@/core/format/number';
import { uid } from '@/core/id';
import { fmtPace, parseDuration } from '@/core/run/format';
import { buildManualRecord, validateManual } from '@/core/run/manual';
import { dayKey } from '@/core/time/dates';
import { bodyKg } from '@/state/run';
import { notify } from '@/state/notify';
import { saveRun } from '@/state/runs';

/** Carga manual: cinta, sin batería o sin GPS. */
export function ManualRunSheet({ open, onClose }: { open: boolean; onClose: () => void }) {
  return (
    <Sheet open={open} onClose={onClose} title="Registro manual">
      {open && <Form onDone={onClose} />}
    </Sheet>
  );
}

function Form({ onDone }: { onDone: () => void }) {
  const today = dayKey();
  const [km, setKm] = useState('');
  const [dur, setDur] = useState('');
  const [date, setDate] = useState(today);
  const [kind, setKind] = useState<'cinta' | 'exterior'>('cinta');
  const [err, setErr] = useState<string | null>(null);
  const kmN = parseDecimal(km);
  const ms = parseDuration(dur);
  const preview = kmN && ms ? fmtPace(ms / 1000 / kmN) : null;

  const save = () => {
    const input = { date, distanceKm: kmN ?? 0, durationMs: ms ?? 0, kind };
    const e = validateManual(input);
    if (e) return setErr(e);
    if (date > today) return setErr('No se registran carreras del futuro.');
    const rec = buildManualRecord(input, bodyKg(), uid());
    saveRun(rec);
    notify({ log: true, tone: 'ok', title: `Carrera registrada · ${(rec.distanceM / 1000).toFixed(2)} km`, body: `+${Math.round(rec.kcal)} kcal al presupuesto del ${rec.date.slice(8)}/${rec.date.slice(5, 7)}` });
    onDone();
  };

  return (
    <div className="flex flex-col gap-4">
      <div className="grid grid-cols-2 gap-1">
        {(['cinta', 'exterior'] as const).map((k) => (
          <button key={k} type="button" onClick={() => setKind(k)} className={`h-11 border text-[0.6875rem] font-bold uppercase tracking-[0.15em] ${kind === k ? 'border-active bg-active text-void' : 'border-line text-dim'}`}>
            {k === 'cinta' ? 'Cinta' : 'Exterior sin GPS'}
          </button>
        ))}
      </div>
      <div className="grid grid-cols-2 gap-3">
        <Field label="Distancia" inputMode="decimal" placeholder="5.0" suffix="KM" value={km} onChange={(e) => (setKm(e.target.value), setErr(null))} />
        <Field label="Tiempo" inputMode="numeric" placeholder="30:00" value={dur} onChange={(e) => (setDur(e.target.value), setErr(null))} />
      </div>
      <Field label="Fecha" type="date" max={today} value={date} onChange={(e) => setDate(e.target.value)} />
      <p className="text-[0.625rem] uppercase tracking-[0.15em] text-dim">
        Tiempo: minutos (45), min:seg (45:30) o h:min:seg (1:05:00).{preview && <span className="ml-1 text-active">Ritmo {preview}/km</span>}
      </p>
      {err && <p className="text-[0.6875rem] uppercase tracking-[0.1em] text-alert">{err}</p>}
      <Button size="lg" onClick={save}>
        Guardar
      </Button>
    </div>
  );
}
