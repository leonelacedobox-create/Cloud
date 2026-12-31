import { ClipboardList, Dumbbell, History, Play, Settings } from 'lucide-react';
import { NavLink } from 'react-router-dom';
import { useGymStore } from '../store/gym';

const LINKS = [
  { to: '/catalog', label: 'Catálogo', Icon: Dumbbell },
  { to: '/routines', label: 'Rutinas', Icon: ClipboardList },
  { to: '/workout', label: 'Entrenar', Icon: Play },
  { to: '/history', label: 'Historial', Icon: History },
  { to: '/settings', label: 'Ajustes', Icon: Settings },
];

export function BottomNav() {
  const training = useGymStore((state) => state.active !== null);
  return (
    <nav
      aria-label="Principal"
      className="fixed inset-x-0 bottom-0 z-20 border-t border-slate-800 bg-slate-950/95 pb-[env(safe-area-inset-bottom)]"
    >
      <ul className="mx-auto flex max-w-2xl">
        {LINKS.map(({ to, label, Icon }) => (
          <li key={to} className="flex-1">
            <NavLink
              to={to}
              className="relative flex h-16 flex-col items-center justify-center gap-1 text-xs font-medium text-slate-400 aria-[current=page]:text-cyan-300"
            >
              <Icon size={24} />
              {label}
              {to === '/workout' && training && (
                <span className="absolute top-2 ml-8 size-2.5 rounded-full bg-green-400">
                  <span className="sr-only">En curso</span>
                </span>
              )}
            </NavLink>
          </li>
        ))}
      </ul>
    </nav>
  );
}
