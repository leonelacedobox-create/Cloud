import { useEffect, useRef, useState, type RefObject } from 'react';
import { HoldButton } from '@/components/ui/HoldButton';
import { fmtClock, focusProgress, focusStats, type FocusSession } from '@/core/focus/focus';
import { useStore } from '@/core/storage/persisted';
import { useReadable } from '@/core/store/store';
import { dayKey } from '@/core/time/dates';
import { startCraving } from '@/state/cravings';
import { addWater } from '@/state/days';
import { checkFocus, closeFocusSummary, endFocus, focusSummaryStore, startFocus } from '@/state/focus';
import { useDiscipline } from '@/state/ledger';
import { useMission } from '@/state/mission';
import { reportFor } from '@/state/report';
import { uiStore } from '@/state/ui';

const n1 = (v: number) => v.toLocaleString('es-AR', { minimumFractionDigits: 1, maximumFractionDigits: 1 });

/**
 * Mientras el enfoque está abierto, el resto de la app queda inerte (ni teclado ni lector de pantalla llegan).
 * Quedan vivos los avisos (región aria-live) y los otros diálogos (protocolo de antojo).
 */
function useInertBackground(ref: RefObject<HTMLElement | null>) {
  useEffect(() => {
    const el = ref.current;
    if (!el) return;
    const shell = el.closest('main')?.parentElement ?? document.body;
    const marked: Element[] = [];
    let node: Element = el;
    while (node.parentElement) {
      const parent: Element = node.parentElement;
      for (const sib of Array.from(parent.children)) {
        if (sib === node || sib.hasAttribute('inert') || sib.matches('[aria-live], [role="dialog"], [aria-hidden="true"]')) continue;
        sib.setAttribute('inert', '');
        marked.push(sib);
      }
      if (parent === shell) break;
      node = parent;
    }
    return () => marked.forEach((m) => m.removeAttribute('inert'));
  }, [ref]);
}

function Metric({ k, v, tone = 'text-ink' }: { k: string; v: string; tone?: string }) {
  return (
    <div className="min-w-0 border border-line p-2 text-center">
      <dt className="text-[0.5625rem] uppercase tracking-[0.12em] text-dim">{k}</dt>
      <dd className={`mt-0.5 text-lg font-bold tabular-nums ${tone}`}>{v}</dd>
    </div>
  );
}

/** Pantalla de enfoque: reloj, la orden que importa y nada más. Salir cuesta mantener apretado. */
function FocusScreen({ s }: { s: FocusSession }) {
  const [now, setNow] = useState(() => Date.now());
  const [water, setWater] = useState(0);
  const m = useMission();
  const d = useDiscipline();
  const first = useRef<HTMLButtonElement>(null);
  const root = useRef<HTMLDivElement>(null);
  useInertBackground(root);

  useEffect(() => {
    const t = setInterval(() => {
      setNow(Date.now());
      checkFocus();
    }, 1000);
    first.current?.focus();
    return () => clearInterval(t);
  }, []);

  const p = focusProgress(s, now);
  const today = dayKey();
  const rep = d ? reportFor(d, today, today)?.report : null;
  const pending = rep?.pending ?? [];
  const t = d?.todayVerdict;
  const kcal = t && t.status !== 'void' ? Math.round(t.limit + t.burned - t.eaten) : null;
  const left = m ? Math.max(0, m.currentKg - m.profile.targetWeight) : null;

  return (
    <div ref={root} role="dialog" aria-modal="true" aria-label="Modo enfoque total" data-focus-screen className="fixed inset-0 z-[54] flex flex-col overflow-y-auto bg-void px-4 pb-[max(1rem,env(safe-area-inset-bottom))] pt-[max(1rem,env(safe-area-inset-top))]">
      <div className="mx-auto flex w-full max-w-md flex-1 flex-col">
        <div className="flex items-baseline justify-between gap-3">
          <p className="text-[0.625rem] font-black uppercase tracking-[0.3em] text-active">// Enfoque total</p>
          <p className="text-[0.625rem] font-bold uppercase tracking-[0.15em] text-dim">Bloque {s.minutes} min</p>
        </div>

        <div className="mt-6 text-center">
          <p role="timer" aria-label={`Quedan ${fmtClock(p.remainingMs)}`} className="text-6xl font-black leading-none tabular-nums text-ink min-[360px]:text-7xl" data-focus-clock>
            {fmtClock(p.remainingMs)}
          </p>
          <div className="mt-3 h-1 w-full bg-line" aria-hidden>
            <div className="h-full bg-active transition-[width] duration-1000" style={{ width: `${p.pct * 100}%` }} />
          </div>
        </div>

        <section data-keep-color className="mt-6 border-l-2 border-active bg-panel px-3 py-2.5" aria-label="Orden actual">
          <p className="text-[0.5625rem] font-bold uppercase tracking-[0.2em] text-active">Orden actual</p>
          <p className="mt-1 text-base font-bold leading-snug text-ink" data-focus-order>
            {pending[0] ?? 'Sin órdenes pendientes. Sostené lo ganado: nada de picar.'}
          </p>
          {pending.length > 1 && <p className="mt-1.5 text-[0.6875rem] uppercase leading-relaxed tracking-[0.08em] text-dim">Después: {pending.slice(1, 3).join(' · ')}</p>}
        </section>

        <dl className="mt-4 grid grid-cols-3 gap-2">
          <Metric k="Kcal libres" v={kcal === null ? '—' : String(kcal)} tone={kcal !== null && kcal < 0 ? 'text-alert' : 'text-ink'} />
          <Metric k="Falta kg" v={left === null ? '—' : n1(left)} tone="text-active" />
          <Metric k="Racha" v={d ? `${d.streak.current} d` : '—'} tone={d && d.streak.current > 0 ? 'text-ok' : 'text-dim'} />
        </dl>

        <p className="mt-3 text-center text-[0.625rem] font-bold uppercase tracking-[0.12em]" data-focus-leaves={s.leaves}>
          <span className={s.leaves ? 'text-alert' : 'text-ok'}>{s.leaves ? `Saliste de la app ${s.leaves} ${s.leaves === 1 ? 'vez' : 'veces'}` : 'Sin salir de la app'}</span>
          {s.muted > 0 && <span className="text-dim"> · {s.muted} {s.muted === 1 ? 'aviso' : 'avisos'} en la campana</span>}
        </p>

        <div className="mt-4 grid grid-cols-2 gap-2">
          <button
            ref={first}
            type="button"
            onClick={() => {
              addWater(250);
              setWater((w) => w + 250);
            }}
            className="min-h-12 border border-water text-xs font-bold uppercase tracking-[0.12em] text-water active:bg-water active:text-void"
          >
            {water ? `Agua +${water} ✔` : '+250 ml agua'}
          </button>
          <button type="button" onClick={startCraving} className="min-h-12 border border-alert text-xs font-bold uppercase tracking-[0.12em] text-alert active:bg-alert active:text-void">
            ⚠ Antojo
          </button>
        </div>

        <div className="mt-auto pt-6">
          <HoldButton onConfirm={() => endFocus()} holdMs={2000}>
            Abandonar bloque
          </HoldButton>
          <p className="mt-2 text-center text-[0.5625rem] uppercase tracking-[0.15em] text-dim">Abandonar queda registrado.</p>
        </div>
      </div>
    </div>
  );
}

/** Resultado del bloque: cumplido o abandonado, con lo que pasó en el medio. */
function FocusSummary() {
  const sum = useReadable(focusSummaryStore);
  const { focusLog } = useStore(uiStore);
  const btn = useRef<HTMLButtonElement>(null);
  useEffect(() => btn.current?.focus(), [sum]);
  if (!sum) return null;
  return <SummaryDialog sum={sum} focusLog={focusLog} btn={btn} />;
}

function SummaryDialog({ sum, focusLog, btn }: { sum: NonNullable<ReturnType<typeof focusSummaryStore.get>>; focusLog: ReturnType<typeof uiStore.get>['focusLog']; btn: RefObject<HTMLButtonElement | null> }) {
  const root = useRef<HTMLDivElement>(null);
  useInertBackground(root);
  const st = focusStats(focusLog, dayKey());
  return (
    <div ref={root} role="dialog" aria-modal="true" aria-label="Resultado del bloque de enfoque" data-focus-summary={sum.done ? 'done' : 'quit'} className="fixed inset-0 z-[54] flex items-center justify-center bg-void/95 px-4">
      <div className={`w-full max-w-md border-2 bg-panel p-4 ${sum.done ? 'border-ok' : 'border-alert'}`}>
        <p className={`text-2xl font-black uppercase tracking-[0.12em] ${sum.done ? 'text-ok' : 'text-alert'}`}>{sum.done ? 'Bloque cumplido' : 'Bloque abandonado'}</p>
        <p className="mt-2 text-xs uppercase leading-relaxed tracking-[0.1em] text-ink">
          {sum.min} de {sum.minutes} min · {sum.leaves ? `saliste ${sum.leaves} ${sum.leaves === 1 ? 'vez' : 'veces'}` : 'sin salir de la app'}
          {sum.muted > 0 && ` · ${sum.muted} ${sum.muted === 1 ? 'aviso' : 'avisos'} en la campana`}
        </p>
        <p className="mt-2 text-[0.625rem] font-bold uppercase tracking-[0.15em] text-dim">
          Hoy: {st.todayBlocks} {st.todayBlocks === 1 ? 'bloque' : 'bloques'} · {st.todayMin} min de enfoque
        </p>
        <div className="mt-4 grid grid-cols-2 gap-2">
          <button ref={btn} type="button" onClick={() => startFocus(sum.minutes)} className="min-h-12 border border-active text-xs font-bold uppercase tracking-[0.12em] text-active active:bg-active active:text-void">
            Otro bloque
          </button>
          <button type="button" onClick={closeFocusSummary} className="min-h-12 border border-line text-xs font-bold uppercase tracking-[0.12em] text-ink active:bg-void">
            Volver
          </button>
        </div>
      </div>
    </div>
  );
}

/** Enfoque total: la pantalla del bloque en curso o el resultado del último. */
export function FocusHost() {
  const { focus } = useStore(uiStore);
  return focus ? <FocusScreen key={focus.startedAt} s={focus} /> : <FocusSummary />;
}
