import { Sheet } from '@/components/ui/Sheet';
import { Button } from '@/components/ui/Button';
import { unlockAudio } from '@/core/audio/beep';
import { fmtDuration } from '@/core/run/format';
import { useStore } from '@/core/storage/persisted';
import { bump, HIIT_MOVES, HIIT_PRESETS, hiitLabel, hiitMoveLabel, hiitSteps, hiitSummary, type HiitCfg, type HiitField } from '@/core/training/hiit';
import { startRoutine } from '@/state/routine';
import { setSetting, settingsStore } from '@/state/settings';
import { showRoutine } from '@/state/sheets';
import { int } from '@/core/format/number';

interface Props {
  open: boolean;
  onClose: () => void;
  kg: number;
}

const FIELDS: readonly { f: HiitField; label: string; unit: 's' | '' }[] = [
  { f: 'workS', label: 'Trabajo', unit: 's' },
  { f: 'restS', label: 'Pausa', unit: 's' },
  { f: 'rounds', label: 'Rondas', unit: '' },
  { f: 'sets', label: 'Series', unit: '' },
  { f: 'setRestS', label: 'Entre series', unit: 's' },
];

/** Temporizador HIIT: presets o a medida. Se recuerda la última configuración. */
export function HiitSheet({ open, onClose, kg }: Props) {
  return (
    <Sheet open={open} onClose={onClose} title="Temporizador HIIT" tone="active">
      {open && <Config kg={kg} onStart={onClose} />}
    </Sheet>
  );
}

function Config({ kg, onStart }: { kg: number; onStart: () => void }) {
  const { hiit } = useStore(settingsStore);
  const set = (c: HiitCfg) => setSetting('hiit', c);
  const sum = hiitSummary(hiit, kg);
  const activePreset = HIIT_PRESETS.find((p) => JSON.stringify(p.cfg) === JSON.stringify(hiit))?.id;

  const start = () => {
    unlockAudio();
    startRoutine({ kind: 'hiit', label: hiitLabel(hiit), steps: hiitSteps(hiit), kg });
    onStart();
    showRoutine();
  };

  return (
    <div className="flex flex-col gap-4" data-hiit>
      <div className="grid grid-cols-4 gap-1.5" role="radiogroup" aria-label="Presets">
        {HIIT_PRESETS.map((p) => (
          <button
            key={p.id}
            type="button"
            role="radio"
            aria-checked={p.id === activePreset}
            onClick={() => set(p.cfg)}
            className={`min-h-12 border px-1 text-[0.625rem] font-bold uppercase tracking-[0.08em] ${p.id === activePreset ? 'border-active bg-active text-void' : 'border-line text-dim'}`}
          >
            {p.label}
          </button>
        ))}
      </div>

      <ul className="flex flex-col">
        {FIELDS.filter((x) => hiit.sets > 1 || x.f !== 'setRestS').map(({ f, label, unit }) => (
          <li key={f} className="flex min-h-14 items-center gap-2 border-b border-line">
            <span className="flex-1 hud-caption">{label}</span>
            <button type="button" aria-label={`Menos ${label.toLowerCase()}`} onClick={() => set(bump(hiit, f, -1))} className="h-11 w-11 border border-line text-lg font-bold text-ink active:bg-void">
              −
            </button>
            <output className="w-16 text-center text-xl font-black tabular-nums text-ink" aria-label={label} data-field={f}>
              {hiit[f]}
              {unit && <span className="ml-1 text-sm font-bold text-dim">{unit}</span>}
            </output>
            <button type="button" aria-label={`Más ${label.toLowerCase()}`} onClick={() => set(bump(hiit, f, 1))} className="h-11 w-11 border border-line text-lg font-bold text-ink active:bg-void">
              +
            </button>
          </li>
        ))}
      </ul>

      <div>
        <h3 className="mb-1.5 hud-caption">Movimiento</h3>
        <div className="flex flex-wrap gap-1.5" role="radiogroup" aria-label="Movimiento">
          {HIIT_MOVES.map((m) => (
            <button
              key={m}
              type="button"
              role="radio"
              aria-checked={hiit.move === m}
              onClick={() => set({ ...hiit, move: m })}
              className={`min-h-11 border px-2.5 text-[0.625rem] font-bold uppercase tracking-[0.08em] ${hiit.move === m ? 'border-ink text-ink' : 'border-line text-dim'}`}
            >
              {hiitMoveLabel(m)}
            </button>
          ))}
        </div>
      </div>

      <dl className="grid grid-cols-3 gap-2 border-t border-line pt-3 text-center" data-hiit-sum>
        <div>
          <dt className="hud-label">Total</dt>
          <dd className="text-lg font-black tabular-nums">{fmtDuration(sum.totalS * 1000)}</dd>
        </div>
        <div>
          <dt className="hud-label">A fondo</dt>
          <dd className="text-lg font-black tabular-nums text-active">{fmtDuration(sum.workS * 1000)}</dd>
        </div>
        <div>
          <dt className="hud-label">Kcal aprox.</dt>
          <dd className="text-lg font-black tabular-nums">{int(sum.kcal)}</dd>
        </div>
      </dl>
      {sum.totalS < 600 && <p className="text-[0.6875rem] text-dim">Menos de 10 min: suma kcal pero no salva el día. Agregá una serie.</p>}
      <Button tone="active" size="lg" onClick={start}>
        Arrancar {hiitLabel(hiit)}
      </Button>
    </div>
  );
}
