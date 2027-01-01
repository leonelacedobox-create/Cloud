interface SwitchProps {
  label: string;
  checked: boolean;
  onChange: (checked: boolean) => void;
}

export const Switch = ({ label, checked, onChange }: SwitchProps) => (
  <label className="flex min-h-12 cursor-pointer items-center justify-between gap-3">
    {label}
    <input
      type="checkbox"
      role="switch"
      className="peer sr-only"
      checked={checked}
      onChange={(event) => onChange(event.target.checked)}
    />
    <span
      aria-hidden="true"
      className="h-8 w-14 shrink-0 rounded-full bg-slate-700 p-1 transition-colors peer-checked:bg-cyan-400 peer-focus-visible:outline-2 peer-focus-visible:outline-offset-2 peer-focus-visible:outline-cyan-400 *:transition-transform peer-checked:*:translate-x-6"
    >
      <span className="block size-6 rounded-full bg-white" />
    </span>
  </label>
);
