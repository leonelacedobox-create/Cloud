import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { unlockAudio } from '@/core/audio/beep';
import { MOBILITY_STEPS } from '@/core/training/activeRest';
import type { Step } from '@/core/training/timeline';
import { RECOVERY_STEPS } from '@/core/training/recovery';
import { addWater } from '@/state/days';
import { notify } from '@/state/notify';
import { activateRecovery, cancelRecovery, type RecoveryView } from '@/state/recovery';
import { startRoutine } from '@/state/routine';
import { showRoutine } from '@/state/sheets';
import { int } from '@/core/format/number';

/** Movilidad de 10 min: preparación y 5 bloques de 2 min de «Movilidad 20». */
const PICK = new Set(['arms', 'hips', 'legSwings', 'hamstring', 'child']);
const MOBILITY_10: Step[] = [
  MOBILITY_STEPS[0]!,
  ...MOBILITY_STEPS.filter((st) => st.move && PICK.has(st.move)).map((st, i) => ({ ...st, tag: `${i + 1}/5` })),
];

function Item({ ok, label, detail, children }: { ok: boolean; label: string; detail: string; children?: React.ReactNode }) {
  return (
    <li className="flex min-h-11 items-center gap-2 border-b border-line py-1 last:border-b-0" data-rec-item={ok ? 'ok' : 'no'}>
      <span className={`flex size-7 shrink-0 items-center justify-center border text-xs font-bold ${ok ? 'border-ok bg-ok text-void' : 'border-alert text-alert'}`} aria-hidden>
        {ok ? '✔' : '✘'}
      </span>
      <span className="min-w-0 flex-1">
        <span className="block text-xs font-bold uppercase tracking-[0.1em]">
          {label}
          <span className="sr-only">{ok ? ': cumplido' : ': pendiente'}</span>
        </span>
        <span className="block text-[0.625rem] uppercase tracking-[0.08em] text-dim">{detail}</span>
      </span>
      {children}
    </li>
  );
}

/** Día de recuperación en curso: el protocolo que lo hace valer. */
export function RecoveryPanel({ v, kg }: { v: RecoveryView; kg: number }) {
  return (
    <div data-recovery={v.credited ? 'credited' : v.quota ? 'open' : 'noquota'}>
      <p className="text-2xl font-black uppercase leading-none tracking-[0.08em] text-active">Recuperación</p>
      <p className="mt-1 text-[0.625rem] uppercase tracking-[0.1em] text-dim">Motivo: {v.why}. Hoy no se entrena: se recupera con método.</p>
      <ul className="mt-2 flex flex-col">
        <Item ok={v.protocol.water} label="Agua" detail={`${int(v.water)} / ${int(v.waterGoal)} ml`}>
          {!v.protocol.water && (
            <button type="button" onClick={() => addWater(250)} className="h-11 shrink-0 border border-line px-2 text-[0.625rem] font-bold uppercase tracking-[0.08em] text-ink">
              +250 ml
            </button>
          )}
        </Item>
        <Item ok={v.protocol.move} label="Movimiento suave" detail={`${v.lightMin}′ de movilidad o ${int(v.steps)} pasos · meta ${v.moveMin}′ o ${RECOVERY_STEPS.toLocaleString('es-AR')}`}>
          {!v.protocol.move && (
            <button
              type="button"
              onClick={() => {
                unlockAudio();
                startRoutine({ kind: 'activeRest', label: 'Movilidad 10', steps: MOBILITY_10, kg });
                showRoutine();
              }}
              className="h-11 shrink-0 border border-active px-2 text-[0.625rem] font-bold uppercase tracking-[0.08em] text-active"
            >
              Movilidad 10′
            </button>
          )}
        </Item>
        <Item ok={v.protocol.easy} label="Sin sesiones duras" detail={v.protocol.easy ? 'Nada de HIIT ni más de 5 km' : 'Entrenaste fuerte: eso no es recuperar'} />
      </ul>
      <p className={`mt-2 text-xs font-bold uppercase tracking-[0.08em] ${v.credited ? 'text-ok' : 'text-alert'}`}>
        {!v.quota
          ? 'Sin cupo: ya usaste la recuperación de esta semana. Hoy cuenta como día sin entrenar.'
          : v.credited
            ? '✔ Día salvado: la racha sigue. Esta noche, a dormir temprano.'
            : 'Protocolo incompleto: si no lo cerrás, hoy cuenta como día sin entrenar.'}
      </p>
      <ConfirmButton onConfirm={() => cancelRecovery()} armedLabel="Vuelve la intensidad normal. Confirmá" className="mt-2 min-h-11">
        Cancelar recuperación
      </ConfirmButton>
    </div>
  );
}

/** Botón para declarar el día de recuperación (o por qué no se puede). */
export function RecoveryStart({ v }: { v: RecoveryView }) {
  const can = v.justified.ok && v.quota;
  return (
    <div className="mt-3 border-t border-line pt-2">
      <button
        type="button"
        disabled={!can}
        onClick={() => {
          if (activateRecovery(v)) notify({ tone: 'active', title: 'Día de recuperación', body: `${v.justified.why}. Agua y movimiento suave: así no se pierde la racha.` });
        }}
        className="h-11 w-full border border-active text-[0.6875rem] font-bold uppercase tracking-[0.12em] text-active disabled:border-line disabled:text-dim"
      >
        Día de recuperación
      </button>
      <p className={`mt-1 text-[0.625rem] uppercase tracking-[0.08em] ${can ? 'text-active' : 'text-dim'}`} data-recovery-why>
        {!v.quota ? 'Ya usaste la de esta semana.' : v.justified.ok ? `Habilitado: ${v.justified.why.toLowerCase()}.` : v.justified.why}
      </p>
    </div>
  );
}
