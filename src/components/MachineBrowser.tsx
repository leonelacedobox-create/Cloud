import { Search } from 'lucide-react';
import { useState } from 'react';
import type { ReactNode } from 'react';
import { useGymStore } from '../store/gym';
import { MUSCLE_GROUPS } from '../types/gym';
import type { Machine, MuscleGroup } from '../types/gym';
import { MachineImage } from './MachineImage';

const normalize = (text: string) =>
  text.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLowerCase();

interface MachineBrowserProps {
  onSelect: (machine: Machine) => void;
  renderBadge?: (machine: Machine) => ReactNode;
}

/** Catálogo con búsqueda y filtro por grupo muscular. */
export function MachineBrowser({ onSelect, renderBadge }: MachineBrowserProps) {
  const machines = useGymStore((state) => state.machines);
  const [group, setGroup] = useState<MuscleGroup | null>(null);
  const [query, setQuery] = useState('');

  const words = normalize(query).split(/\s+/).filter(Boolean);
  const visible = machines.filter((machine) => {
    const text = normalize(`${machine.name} ${machine.muscleGroup}`);
    return (!group || machine.muscleGroup === group) && words.every((word) => text.includes(word));
  });

  return (
    <>
      <label className="relative block">
        <span className="sr-only">Buscar máquina</span>
        <Search className="absolute top-3.5 left-3 text-slate-500" size={20} />
        <input
          type="search"
          className="field pl-10"
          placeholder="Buscar máquina"
          value={query}
          onChange={(event) => setQuery(event.target.value)}
        />
      </label>
      <div className="-mx-4 flex gap-2 overflow-x-auto px-4 py-3 [scrollbar-width:none]">
        {[null, ...MUSCLE_GROUPS].map((option) => (
          <button
            key={option ?? 'todos'}
            type="button"
            aria-pressed={group === option}
            onClick={() => setGroup(option)}
            className="min-h-11 shrink-0 rounded-full bg-slate-800 px-4 text-sm font-semibold text-slate-300 aria-pressed:bg-cyan-400 aria-pressed:text-slate-950"
          >
            {option ?? 'Todos'}
          </button>
        ))}
      </div>
      {visible.length === 0 ? (
        <p className="py-10 text-center text-slate-400">Ninguna máquina coincide con la búsqueda.</p>
      ) : (
        <ul className="grid grid-cols-2 gap-3 sm:grid-cols-3">
          {visible.map((machine) => (
            <li key={machine.id}>
              <button
                type="button"
                onClick={() => onSelect(machine)}
                className="relative flex h-full w-full flex-col overflow-hidden rounded-2xl bg-slate-800 text-left active:bg-slate-700"
              >
                <MachineImage machine={machine} className="aspect-4/3 w-full" />
                <span className="p-3">
                  <span className="block leading-tight font-semibold">{machine.name}</span>
                  <span className="mt-1 block text-sm text-cyan-300">{machine.muscleGroup}</span>
                </span>
                {renderBadge?.(machine)}
              </button>
            </li>
          ))}
        </ul>
      )}
    </>
  );
}
