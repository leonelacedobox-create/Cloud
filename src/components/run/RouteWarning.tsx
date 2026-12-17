import { ISSUE_TEXT, BLOCKING } from '@/core/run/routeCheck';
import { useReadable } from '@/core/store/store';
import { Button } from '@/components/ui/Button';
import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { forceSaveSession, routeIssuesStore, savedRunStore } from '@/state/run';
import { deleteRun } from '@/state/runs';

/** Ruta sospechosa al terminar: qué falló y qué hacer (descartar lo guardado o guardar igual lo frenado). */
export function RouteWarning() {
  const issues = useReadable(routeIssuesStore);
  const saved = useReadable(savedRunStore);
  if (!issues.length) return null;
  const blocked = issues.some((i) => BLOCKING.includes(i));
  return (
    <section className="border-l-4 border-alert bg-panel p-3" role="alert" aria-label="Ruta sospechosa" data-routeissues={issues.join(',')}>
      <p className="text-xs font-black uppercase tracking-[0.15em] text-alert">⚠ Ruta sospechosa{blocked && !saved ? ' · no se guardó' : ''}</p>
      <ul className="mt-2 space-y-1 text-xs uppercase leading-relaxed tracking-[0.06em] text-ink">
        {issues.map((i) => (
          <li key={i}>■ {ISSUE_TEXT[i]}</li>
        ))}
      </ul>
      <div className="mt-3">
        {saved ? (
          <ConfirmButton
            onConfirm={() => {
              deleteRun(saved);
              savedRunStore.set(null);
            }}
            armedLabel="Se borra del historial y del presupuesto. Confirmá"
          >
            Descartar esta ruta
          </ConfirmButton>
        ) : (
          blocked && (
            <Button tone="ghost" className="w-full" onClick={() => forceSaveSession()}>
              Fue corriendo: guardar igual
            </Button>
          )
        )}
      </div>
    </section>
  );
}
