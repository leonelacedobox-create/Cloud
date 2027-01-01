import { ChevronDown, Trash2 } from 'lucide-react';
import { Page } from '../components/Page';
import { ProgressSection } from '../components/ProgressSection';
import { SessionDetail } from '../components/SessionDetail';
import { useGymStore } from '../store/gym';
import { sessionStats } from '../utils/workout';

const formatDate = (iso: string) =>
  new Date(iso).toLocaleString('es', {
    weekday: 'short',
    day: 'numeric',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  });

export function HistoryPage() {
  const sessions = useGymStore((state) => state.sessions);
  const deleteSession = useGymStore((state) => state.deleteSession);
  return (
    <Page title="Historial">
      {sessions.length === 0 ? (
        <p className="rounded-2xl bg-slate-900 p-6 text-center text-slate-300">
          Aquí aparecerán tus entrenamientos terminados.
        </p>
      ) : (
        <>
          <ProgressSection />
          <h2 className="mt-6 mb-3 text-lg font-bold">Entrenamientos</h2>
          <ul className="space-y-3">
            {sessions.map((session) => {
              const { completed, total } = sessionStats(session);
              return (
                <li key={session.id}>
                  <details className="group rounded-2xl bg-slate-900">
                    <summary className="flex cursor-pointer list-none items-center gap-3 p-4 [&::-webkit-details-marker]:hidden">
                      <span className="min-w-0 flex-1">
                        <span className="block truncate font-semibold">{session.name}</span>
                        <span className="text-sm text-slate-400">
                          {formatDate(session.date)} · {completed}/{total} series
                        </span>
                      </span>
                      <ChevronDown className="shrink-0 text-slate-500 group-open:rotate-180" />
                    </summary>
                    <div className="px-4 pb-4">
                      <SessionDetail session={session} />
                      <button
                        type="button"
                        className="btn-danger mt-4"
                        onClick={() => {
                          if (window.confirm('¿Eliminar este entrenamiento del historial?')) {
                            deleteSession(session.id);
                          }
                        }}
                      >
                        <Trash2 size={18} /> Eliminar
                      </button>
                    </div>
                  </details>
                </li>
              );
            })}
          </ul>
        </>
      )}
    </Page>
  );
}
