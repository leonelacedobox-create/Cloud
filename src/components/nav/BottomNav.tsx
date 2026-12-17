import { TABS, type TabId } from './tabs';

interface Props {
  active: TabId;
  onChange: (id: TabId) => void;
}

/** Barra inferior fija. Objetivos táctiles ≥ 56px de alto, alcanzables con el pulgar. */
export function BottomNav({ active, onChange }: Props) {
  return (
    <nav className="shrink-0 border-t border-line bg-void" aria-label="Navegación principal">
      <ul className="grid grid-cols-5">
        {TABS.map(({ id, label, Icon }) => {
          const on = id === active;
          return (
            <li key={id}>
              <button
                type="button"
                onClick={() => onChange(id)}
                aria-current={on ? 'page' : undefined}
                className={`relative flex h-14 w-full flex-col items-center justify-center gap-1 text-[0.5625rem] font-semibold uppercase tracking-[0.15em] transition-colors active:bg-panel ${
                  on ? 'text-brand' : 'text-dim'
                }`}
              >
                <span
                  className={`absolute inset-x-3 top-0 h-0.5 ${on ? 'bg-brand' : 'bg-transparent'}`}
                  aria-hidden
                />
                <Icon />
                {label}
              </button>
            </li>
          );
        })}
      </ul>
    </nav>
  );
}
