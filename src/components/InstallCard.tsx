import { Smartphone, X } from 'lucide-react';
import { useInstall } from '../utils/install';

/** Solo aparece si el navegador permite instalar y la app aún no está instalada. */
export function InstallCard({ className = '' }: { className?: string }) {
  const { event, install, dismiss } = useInstall();
  if (!event) return null;
  return (
    <section className={`flex items-center gap-2 rounded-2xl bg-cyan-400/15 p-3 ${className}`}>
      <Smartphone className="shrink-0 text-cyan-300" />
      <p className="flex-1 text-sm">Instala GymVoz en tu teléfono y úsala sin conexión.</p>
      <button type="button" className="btn-primary" onClick={() => void install()}>
        Instalar
      </button>
      <button type="button" className="btn-icon -mr-2" onClick={dismiss} aria-label="Ahora no">
        <X size={20} />
      </button>
    </section>
  );
}
