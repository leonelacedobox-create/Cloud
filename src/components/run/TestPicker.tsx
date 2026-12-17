import { HudFrame } from '@/components/hud/HudFrame';
import {
  BAND_LABEL,
  BAND_TONE,
  TEST_EVERY_DAYS,
  TEST_HOW,
  TEST_KINDS,
  TEST_LABEL,
  TEST_SHORT,
  testDelta,
  testHistory,
  testMark,
  testResult,
  vo2Band,
  type TestResult,
} from '@/core/training/fitnessTest';
import type { RunRecord } from '@/core/run/record';
import { useStore } from '@/core/storage/persisted';
import { runsStore } from '@/state/runs';
import { setSetting, settingsStore } from '@/state/settings';
import { dec } from '@/core/format/number';

const TONE = { ok: 'text-ok', active: 'text-active', alert: 'text-alert' } as const;
const fmtDate = (d: string) => `${d.slice(8)}/${d.slice(5, 7)}`;

/** Elegir prueba antes de salir: cómo se hace, la última y la mejor. */
export function TestPicker() {
  const { testKind } = useStore(settingsStore);
  const runs = useStore(runsStore);
  const hist = testHistory(runs, testKind);
  const last = hist.at(-1);
  const best = hist.length ? hist.reduce((a, b) => (b.vo2 > a.vo2 ? b : a)) : undefined;
  const since = last ? Math.floor((Date.now() - last.ts) / 86_400_000) : null;
  return (
    <HudFrame label="Prueba de esfuerzo" accent="alert">
      <div className="grid grid-cols-2 gap-1" role="radiogroup" aria-label="Tipo de prueba">
        {TEST_KINDS.map((k) => (
          <button
            key={k}
            type="button"
            role="radio"
            aria-checked={testKind === k}
            onClick={() => setSetting('testKind', k)}
            className={`h-11 border text-xs font-bold uppercase tracking-[0.12em] ${testKind === k ? 'border-alert bg-alert text-void' : 'border-line text-dim'}`}
          >
            {TEST_SHORT[k]}
          </button>
        ))}
      </div>
      <p className="mt-3 text-xs font-bold uppercase tracking-[0.1em]">{TEST_LABEL[testKind]}</p>
      <p className="mt-1 text-xs text-dim">{TEST_HOW[testKind]} Calentá antes: en frío, el número miente.</p>
      <dl className="mt-3 grid grid-cols-2 gap-2 text-[0.625rem] uppercase tracking-[0.12em] text-dim" data-test-hist={hist.length}>
        <div>
          <dt>Última</dt>
          <dd className="text-base font-bold normal-case tracking-normal text-ink tabular-nums">{last ? testMark(last) : '—'}</dd>
          {last && <dd>{fmtDate(last.date)} · VO₂ {dec(last.vo2, 0)}</dd>}
        </div>
        <div>
          <dt>Mejor</dt>
          <dd className="text-base font-bold normal-case tracking-normal text-ok tabular-nums">{best ? testMark(best) : '—'}</dd>
          {best && <dd>{fmtDate(best.date)} · VO₂ {dec(best.vo2, 0)}</dd>}
        </div>
      </dl>
      <p className={`mt-2 text-[0.625rem] font-bold uppercase tracking-[0.12em] ${since === null || since >= TEST_EVERY_DAYS ? 'text-alert' : 'text-dim'}`}>
        {since === null ? 'Sin prueba todavía: hacé la primera y tenés tu base.' : since >= TEST_EVERY_DAYS ? `Hace ${since} días: toca repetirla.` : `Hace ${since} días. Repetila cada 4 semanas.`}
      </p>
    </HudFrame>
  );
}

/** Informe de la prueba recién hecha. */
export function TestResultCard({ run, runs }: { run: RunRecord; runs: readonly RunRecord[] }) {
  const t = testResult(run);
  if (!t) return null;
  if (!t.valid)
    return (
      <HudFrame label={`Prueba ${TEST_SHORT[t.kind]} · no cuenta`} accent="alert">
        <p className="text-sm font-bold uppercase tracking-[0.1em] text-alert" data-test-result="invalid">
          {t.why}
        </p>
        <p className="mt-1 text-xs text-dim">La carrera sí quedó guardada. La prueba se repite entera o no se repite.</p>
      </HudFrame>
    );
  const prev = testHistory(runs, t.kind)
    .filter((x) => x.ts < t.ts)
    .at(-1);
  const band = vo2Band(t.vo2);
  return (
    <HudFrame label={`Prueba ${TEST_SHORT[t.kind]}`} accent={BAND_TONE[band]}>
      <div className="flex items-end justify-between gap-3" data-test-result="ok">
        <div>
          <p className="hud-label">{t.kind === 'km1' ? 'Tiempo del km' : 'Distancia en 12 min'}</p>
          <p className="text-5xl font-bold tabular-nums text-ink">{testMark(t)}</p>
        </div>
        <div className="text-right">
          <p className="hud-label">VO₂máx estimado</p>
          <p className={`text-3xl font-bold tabular-nums ${TONE[BAND_TONE[band]]}`}>{dec(t.vo2, 0)}</p>
          <p className={`text-[0.625rem] font-bold uppercase tracking-[0.12em] ${TONE[BAND_TONE[band]]}`}>{BAND_LABEL[band]}</p>
        </div>
      </div>
      <Versus t={t} prev={prev} />
      <p className="mt-2 text-[0.625rem] text-dim">ml/kg/min. Estimación de referencia, sin edad ni sexo: sirve para compararte con vos.</p>
    </HudFrame>
  );
}

function Versus({ t, prev }: { t: TestResult; prev: TestResult | undefined }) {
  const d = testDelta(t, prev);
  if (!d) return <p className="mt-3 text-xs font-bold uppercase tracking-[0.1em] text-active">Primera prueba: esta es tu base. En 4 semanas, a superarla.</p>;
  const better = d.gain > 0;
  const txt = t.kind === 'km1' ? `${Math.abs(d.gain)} s ${better ? 'menos' : 'más'}` : `${Math.abs(d.gain)} m ${better ? 'más' : 'menos'}`;
  return (
    <p className={`mt-3 text-xs font-bold uppercase tracking-[0.1em] ${better ? 'text-ok' : d.gain === 0 ? 'text-active' : 'text-alert'}`} data-test-delta={d.gain}>
      {d.gain === 0 ? 'Igual que la anterior' : `${txt} que la anterior`} ({d.days === 0 ? 'hoy mismo' : d.days === 1 ? '1 día' : `${d.days} días`}) · VO₂ {d.vo2 >= 0 ? '+' : ''}
      {dec(d.vo2)}
      {better ? '. Progreso medido.' : d.gain === 0 ? '. Estancado.' : '. Retroceso: revisá sueño y carga.'}
    </p>
  );
}
