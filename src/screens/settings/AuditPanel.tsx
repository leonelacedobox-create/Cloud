import { useState } from 'react';
import { HudFrame } from '@/components/hud/HudFrame';
import { Button } from '@/components/ui/Button';
import { fixable, type AuditIssue } from '@/core/audit/audit';
import { repairData, runAudit } from '@/state/audit';
import { notify } from '@/state/notify';

const STORE_LABEL: Record<AuditIssue['store'], string> = {
  profile: 'Perfil',
  weights: 'Pesajes',
  runs: 'Carreras',
  days: 'Días',
  measures: 'Medidas',
  workouts: 'Sesiones',
  caffeine: 'Cafeína',
  pains: 'Dolores',
  gallery: 'Galería',
  strength: 'Fuerza',
  ledger: 'Disciplina',
};

/** Auditoría de datos: fechas futuras y valores imposibles, con reparación que se puede deshacer. */
export function AuditPanel() {
  const [issues, setIssues] = useState<AuditIssue[] | null>(null);
  const [busy, setBusy] = useState(false);
  const fix = issues ? fixable(issues) : [];
  const run = () => setIssues(runAudit());
  const doRepair = async () => {
    if (!issues) return;
    setBusy(true);
    const r = await repairData(issues);
    setBusy(false);
    if (!r.ok) return notify({ tone: 'alert', title: 'No se reparó nada', body: r.error });
    notify({ tone: 'ok', title: `Reparados ${r.fixed} datos`, body: 'Hay una copia de antes en Respaldo → Deshacer.', log: true });
    setIssues(runAudit());
  };
  const tone = issues === null ? 'line' : issues.length ? 'alert' : 'ok';
  return (
    <HudFrame label="Auditoría de datos" accent={tone}>
      <p className="text-[0.6875rem] uppercase leading-relaxed tracking-[0.1em] text-dim">Busca fechas futuras y valores imposibles (pesos, comidas, ritmos, agua, sueño) en todo lo guardado.</p>
      <Button className="mt-3" tone="ghost" onClick={run}>
        {issues === null ? 'Auditar ahora' : 'Auditar de nuevo'}
      </Button>
      {issues !== null && (
        <div className="mt-3" role="status">
          {issues.length === 0 ? (
            <p className="text-sm font-bold uppercase tracking-[0.1em] text-ok">✔ Integridad total. Cero problemas.</p>
          ) : (
            <>
              <p className="text-sm font-bold uppercase tracking-[0.1em] text-alert">
                ✘ {issues.length} problema{issues.length === 1 ? '' : 's'} · {fix.length} reparable{fix.length === 1 ? '' : 's'}
              </p>
              <ul className="mt-2 max-h-64 overflow-y-auto">
                {issues.map((x, i) => (
                  <li key={`${x.store}-${x.ref}-${x.sub ?? i}`} className="border-t border-line py-1.5 text-[0.6875rem]">
                    <span className="mr-2 font-bold uppercase tracking-[0.1em] text-alert">{STORE_LABEL[x.store]}</span>
                    <span className="text-ink">{x.problem}</span>
                    <span className="ml-1 text-dim">· {x.fix === 'remove' ? 'se quita' : x.fix === 'clamp' ? 'se recorta' : 'corregir a mano'}</span>
                  </li>
                ))}
              </ul>
              {fix.length > 0 && (
                <Button className="mt-3" onClick={doRepair} disabled={busy}>
                  {busy ? 'Reparando…' : `Reparar ${fix.length}`}
                </Button>
              )}
            </>
          )}
        </div>
      )}
    </HudFrame>
  );
}
