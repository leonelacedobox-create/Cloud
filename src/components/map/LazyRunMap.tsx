import { lazy, Suspense, type ComponentProps } from 'react';

const RunMap = lazy(() => import('./RunMap'));

/** Leaflet se carga solo cuando hace falta un mapa (no infla el arranque). */
export function LazyRunMap(props: ComponentProps<typeof RunMap>) {
  return (
    <Suspense fallback={<div className={`border border-line bg-void ${props.className ?? 'h-72'}`} />}>
      <RunMap {...props} />
    </Suspense>
  );
}
