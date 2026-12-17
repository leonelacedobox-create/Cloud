/**
 * Bloquea el zoom por gestos. iOS Safari ignora user-scalable=no desde iOS 10,
 * así que se cancela el gesto por JS. El doble-tap se corta con
 * `touch-action: manipulation` en CSS.
 * Nota: los componentes que manejan su propio pinch (mapa en 0.0.22) siguen
 * recibiendo los eventos; solo se cancela el zoom nativo del navegador.
 */
export function lockViewport(doc: Document = document): () => void {
  const prevent = (e: Event) => e.preventDefault();
  const onTouchMove = (e: TouchEvent) => {
    if (e.touches.length > 1) e.preventDefault();
  };
  const opts: AddEventListenerOptions = { passive: false };

  doc.addEventListener('gesturestart', prevent, opts);
  doc.addEventListener('gesturechange', prevent, opts);
  doc.addEventListener('touchmove', onTouchMove, opts);

  return () => {
    doc.removeEventListener('gesturestart', prevent);
    doc.removeEventListener('gesturechange', prevent);
    doc.removeEventListener('touchmove', onTouchMove);
  };
}
