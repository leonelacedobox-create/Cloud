import { useEffect } from 'react';

/** El botón "atrás" del celular cierra la vista abierta en vez de salir de la app. */
export function useBackClose(open: boolean, onClose: () => void) {
  useEffect(() => {
    if (!open) return;
    const marker = { dosOverlay: Date.now() };
    history.pushState(marker, '');
    const onPop = () => onClose();
    window.addEventListener('popstate', onPop);
    return () => {
      window.removeEventListener('popstate', onPop);
      if (history.state && (history.state as { dosOverlay?: number }).dosOverlay === marker.dosOverlay) history.back();
    };
  }, [open, onClose]);
}
