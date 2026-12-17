import { useLayoutEffect, type RefObject } from 'react';

const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]';

/**
 * Modal de verdad para capas montadas en un portal de <body>: vuelve `inert` todo lo demás
 * (el foco y el lector de pantalla no se escapan al fondo), enfoca la capa al abrir y devuelve
 * el foco a donde estaba al cerrar. Apilable: cada capa nueva inertiza a las anteriores y solo
 * libera lo que ella misma marcó.
 */
export function useModal(ref: RefObject<HTMLElement | null>) {
  useLayoutEffect(() => {
    const el = ref.current;
    if (!el) return;
    const prev = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    const host = el.closest<HTMLElement>('body > *');
    const marked: Element[] = [];
    for (const c of Array.from(document.body.children)) {
      if (c === host || c.hasAttribute('inert') || c instanceof HTMLScriptElement) continue;
      c.setAttribute('inert', '');
      marked.push(c);
    }
    el.focus({ preventScroll: true });
    // Tab cicla dentro de la capa en vez de salir a la barra del navegador
    const onTab = (e: KeyboardEvent) => {
      if (e.key !== 'Tab' || !host) return;
      const f = Array.from(host.querySelectorAll<HTMLElement>(FOCUSABLE)).filter((n) => n.tabIndex >= 0 && n.getClientRects().length > 0);
      const first = f[0];
      const last = f[f.length - 1];
      if (!first || !last) return;
      const a = document.activeElement;
      if (e.shiftKey && (a === first || a === el)) (e.preventDefault(), last.focus());
      else if (!e.shiftKey && a === last) (e.preventDefault(), first.focus());
    };
    host?.addEventListener('keydown', onTab);
    return () => {
      host?.removeEventListener('keydown', onTab);
      for (const c of marked) c.removeAttribute('inert');
      if (prev?.isConnected) prev.focus({ preventScroll: true });
    };
  }, [ref]);
}
