import { lazy, Suspense, type ComponentProps } from 'react';

const ShareSheet = lazy(() => import('./ShareSheet').then((m) => ({ default: m.ShareSheet })));

/** La hoja de compartir (y el dibujo de tarjetas en canvas) se baja recién al abrirla. */
export function LazyShareSheet(props: ComponentProps<typeof ShareSheet>) {
  if (!props.open) return null;
  return (
    <Suspense fallback={null}>
      <ShareSheet {...props} />
    </Suspense>
  );
}
