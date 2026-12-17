interface ReservedSlotProps {
  label: string;
  className?: string;
}

/** Contenedor reservado para imagen/avatar/gráfico de versiones futuras. */
export function ReservedSlot({ label, className = '' }: ReservedSlotProps) {
  return (
    <div
      className={`flex items-center justify-center border border-dashed border-line bg-void text-[10px] uppercase tracking-[0.25em] text-mute ${className}`}
    >
      [ {label} ]
    </div>
  );
}
