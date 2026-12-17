import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { Field } from '@/components/ui/Field';
import { Sheet } from '@/components/ui/Sheet';
import { parseDecimal } from '@/core/format/number';
import { latestMeasure, MEASURE_HINT, MEASURE_KEYS, MEASURE_LABEL, measureLines, validateCm, type MeasureKey, type MeasureValues } from '@/core/body/measures';
import { useStore } from '@/core/storage/persisted';
import { fmtDay } from '@/core/time/dates';
import { logMeasures, measuresStore } from '@/state/measures';
import { notify } from '@/state/notify';

const cm = (v: number) => v.toFixed(1).replace('.', ',');
const signed = (v: number) => `${v > 0 ? '+' : v < 0 ? '−' : '±'}${cm(Math.abs(v))}`;
// en el cuerpo, bajar es bueno en todas las medidas de esta misión
const tone = (v: number | null) => (v === null ? 'text-dim' : v < 0 ? 'text-ok' : v > 0 ? 'text-alert' : 'text-dim');

/** Medidas clave (cintura, pecho, pierna, cadera): última, contra la anterior y contra la primera. */
export function MeasuresCard() {
  const list = useStore(measuresStore);
  const [open, setOpen] = useState(false);
  const lines = measureLines(list);
  const any = lines.some((l) => l.current !== null);
  const waist = lines.find((l) => l.key === 'waist')!;
  const accent = waist.delta === null ? 'line' : waist.delta < 0 ? 'ok' : waist.delta > 0 ? 'alert' : 'active';
  const lastDate = list[list.length - 1]?.date;
  return (
    <HudFrame label={`Medidas · ${list.length}`} accent={accent}>
      {!any ? (
        <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">La balanza miente con el agua; la cinta no. Medite una vez por semana, mismo día, en ayunas.</p>
      ) : (
        <table className="w-full text-left text-xs">
          <caption className="sr-only">Medidas en centímetros: actual, cambio contra la anterior y contra la primera</caption>
          <thead>
            <tr className="hud-label">
              <th scope="col" className="pb-2 font-normal">Medida</th>
              <th scope="col" className="pb-2 text-right font-normal">cm</th>
              <th scope="col" className="pb-2 text-right font-normal">Últ.</th>
              <th scope="col" className="pb-2 text-right font-normal">Total</th>
            </tr>
          </thead>
          <tbody>
            {lines.map((l) => (
              <tr key={l.key} className="border-t border-line">
                <th scope="row" className="py-2 font-semibold uppercase tracking-[0.12em]">{MEASURE_LABEL[l.key]}</th>
                <td className="py-2 text-right text-base font-bold tabular-nums">{l.current === null ? '—' : cm(l.current)}</td>
                <td className={`py-2 text-right tabular-nums ${tone(l.delta)}`}>{l.delta === null ? '—' : signed(l.delta)}</td>
                <td className={`py-2 text-right font-bold tabular-nums ${tone(l.total)}`}>{l.total === null ? '—' : signed(l.total)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {lastDate && <p className="mt-2 text-[0.625rem] uppercase tracking-[0.15em] text-dim">Última medición: {fmtDay(lastDate)}</p>}
      <Button className="mt-3" tone="ghost" onClick={() => setOpen(true)}>
        + Registrar medidas
      </Button>
      <Sheet open={open} onClose={() => setOpen(false)} title="Medidas de hoy">
        {open && <MeasuresForm onDone={() => setOpen(false)} />}
      </Sheet>
    </HudFrame>
  );
}

function MeasuresForm({ onDone }: { onDone: () => void }) {
  const list = useStore(measuresStore);
  const [vals, setVals] = useState<Record<MeasureKey, string>>({ waist: '', chest: '', thigh: '', hip: '' });
  const [errs, setErrs] = useState<Partial<Record<MeasureKey, string>>>({});
  const save = () => {
    const out: MeasureValues = {};
    const e: Partial<Record<MeasureKey, string>> = {};
    for (const k of MEASURE_KEYS) {
      const t = vals[k].trim();
      if (!t) continue;
      const n = parseDecimal(t);
      const err = n === null ? 'Número inválido' : validateCm(n);
      if (err) e[k] = err;
      else out[k] = n!;
    }
    setErrs(e);
    if (Object.keys(e).length) return;
    if (!Object.keys(out).length) return setErrs({ waist: 'Cargá al menos una medida' });
    logMeasures(out);
    const w = out.waist !== undefined ? latestMeasure(list, 'waist') : null;
    const d = w !== null && out.waist !== undefined ? Math.round((out.waist - w) * 10) / 10 : null;
    notify({
      key: 'measures',
      tone: d !== null && d > 0 ? 'alert' : 'ok',
      title: 'Medidas registradas',
      body: d === null ? 'Guardado. La cinta no miente.' : d > 0 ? `Cintura ${signed(d)} cm. Retroceso: ajustá ya.` : d < 0 ? `Cintura ${signed(d)} cm. Eso es grasa que se fue.` : 'Cintura igual. Apretá.',
    });
    onDone();
  };
  return (
    <div className="flex flex-col gap-3">
      {MEASURE_KEYS.map((k) => {
        const last = latestMeasure(list, k);
        return (
          <div key={k}>
            <Field
              label={MEASURE_LABEL[k]}
              inputMode="decimal"
              value={vals[k]}
              placeholder={last === null ? '—' : `última ${cm(last)}`}
              onChange={(ev) => {
                const v = ev.target.value;
                setVals((s) => ({ ...s, [k]: v }));
                setErrs((s) => ({ ...s, [k]: undefined }));
              }}
              suffix="CM"
              error={errs[k] ?? null}
            />
            <p className="mt-1 text-[0.625rem] uppercase tracking-[0.1em] text-dim">{MEASURE_HINT[k]}</p>
          </div>
        );
      })}
      <Button size="lg" onClick={save}>
        Registrar
      </Button>
    </div>
  );
}
