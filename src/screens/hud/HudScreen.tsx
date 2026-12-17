import { HudFrame } from '@/components/hud/HudFrame';
import { ReservedSlot } from '@/components/hud/ReservedSlot';
import { Screen } from '@/components/layout/Screen';

/** HUD principal: todavía sin perfil cargado. */
export function HudScreen() {
  return (
    <Screen title="HUD">
      <HudFrame label="Estado de misión" accent="active" className="py-10">
        <div className="flex flex-col items-center text-center">
          <div className="mb-6 flex items-center gap-3 text-mute" aria-hidden>
            <span className="h-px w-10 bg-line" />
            <span className="text-xs">+</span>
            <span className="h-px w-10 bg-line" />
          </div>
          <p className="text-4xl font-bold uppercase tracking-[0.2em] text-active">Standby</p>
          <p className="mt-4 text-xs uppercase tracking-[0.25em] text-ink">Sin datos de operador</p>
          <p className="mt-1 text-[11px] uppercase tracking-[0.15em] text-dim">
            Misión no configurada. Nada que medir.
          </p>
        </div>
      </HudFrame>

      <div className="grid grid-cols-[96px_1fr] gap-4">
        <ReservedSlot label="Avatar" className="aspect-square" />
        <ReservedSlot label="Progreso" />
      </div>
    </Screen>
  );
}
