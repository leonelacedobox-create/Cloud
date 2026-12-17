import { HudFrame } from './HudFrame';

/** Marcador de módulo todavía no desplegado. */
export function Offline({ name }: { name: string }) {
  return (
    <HudFrame label={name} accent="line" className="py-10 text-center">
      <p className="text-xs uppercase tracking-[0.25em] text-dim">Módulo no desplegado</p>
    </HudFrame>
  );
}
