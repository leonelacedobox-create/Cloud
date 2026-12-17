/** Interruptor táctico de ancho completo. */
export function Toggle({ label, hint, on, onChange }: { label: string; hint?: string; on: boolean; onChange: (v: boolean) => void }) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={on}
      onClick={() => onChange(!on)}
      className="flex min-h-14 w-full items-center justify-between gap-3 border-b border-line py-2 text-left last:border-b-0"
    >
      <span>
        <span className="block text-xs font-semibold uppercase tracking-[0.15em]">{label}</span>
        {hint && <span className="mt-0.5 block text-[0.625rem] uppercase tracking-[0.1em] text-dim">{hint}</span>}
      </span>
      <span className={`flex h-7 w-14 shrink-0 items-center border px-0.5 ${on ? 'justify-end border-ok' : 'justify-start border-line'}`}>
        <span className={`h-5 w-6 ${on ? 'bg-ok' : 'bg-mute'}`} />
      </span>
    </button>
  );
}
