import L from 'leaflet';
import 'leaflet/dist/leaflet.css';
import { useEffect, useRef, useState } from 'react';
import type { LatLon } from '@/core/gps/geo';
import { colorByPace, segmentsOf, type MapPoint, type PacedPoint } from './segments';


interface Props {
  points: readonly MapPoint[];
  /** posición en vivo (puede no estar en la ruta: pausa / señal débil) */
  position?: LatLon | null;
  /** seguir la posición en vivo */
  live?: boolean;
  className?: string;
  color?: string;
  /** si se da, la ruta se pinta verde (en ritmo) o roja (lento) */
  targetPaceS?: number | null;
}

const TILES = 'https://{s}.basemaps.cartocdn.com/dark_all/{z}/{x}/{y}{r}.png';
// fuera de la app: un toque por error en plena carrera no puede navegar la app entera a otro sitio (ni darle `opener`)
const EXT = 'target="_blank" rel="noopener noreferrer"';
const ATTRIBUTION = `© <a href="https://www.openstreetmap.org/copyright" ${EXT}>OSM</a> © <a href="https://carto.com/attributions" ${EXT}>CARTO</a>`;

const liveRedrawMs = (n: number) => Math.max(3000, n * 2);

/** Mapa negro con la ruta trazada en verde neón. Leaflet directo, sin wrappers. */
export default function RunMap({ points, position = null, live = false, className = 'h-72', color = '#00ff66', targetPaceS = null }: Props) {
  const el = useRef<HTMLDivElement>(null);
  const map = useRef<L.Map | null>(null);
  const routes = useRef<L.LayerGroup | null>(null);
  const marker = useRef<L.CircleMarker | null>(null);
  const [follow, setFollow] = useState(live);
  const centered = useRef(false);

  useEffect(() => {
    if (!el.current) return;
    const m = L.map(el.current, { zoomControl: false, attributionControl: true, preferCanvas: true });
    L.tileLayer(TILES, { attribution: ATTRIBUTION, subdomains: 'abcd', maxZoom: 20, detectRetina: true, crossOrigin: true }).addTo(m);
    m.attributionControl.setPrefix(false);
    routes.current = L.layerGroup().addTo(m);
    m.setView([0, 0], 2);
    m.on('dragstart', () => setFollow(false));
    map.current = m;
    return () => {
      m.remove();
      map.current = null;
    };
  }, []);

  // Ahorro de batería: en vivo la ruta se redibuja cada 3 s (o 2 ms por punto en carreras largas: ~11 s en la hora 2,
  // donde redibujarla entera es lo que más crece) y nunca con la app oculta. El marcador sí sigue cada lectura.
  const lastDraw = useRef(0);
  useEffect(() => {
    const m = map.current;
    const g = routes.current;
    if (!m || !g) return;
    if (live) {
      const now = performance.now();
      if (document.visibilityState === 'hidden' || (now - lastDraw.current < liveRedrawMs(points.length) && points.length > 2)) return;
      lastDraw.current = now;
    }
    g.clearLayers();
    const segs = segmentsOf(points);
    for (const s of segs) L.polyline(s, { color: '#000', weight: 9, opacity: 0.9 }).addTo(g);
    const paced = targetPaceS && points.length > 1 && 'e' in points[0]! ? colorByPace(points as PacedPoint[], targetPaceS) : null;
    if (paced) for (const l of paced) L.polyline(l.coords, { color: l.fast ? '#00ff66' : '#ff2a2a', weight: 5, opacity: 1 }).addTo(g);
    else for (const s of segs) L.polyline(s, { color, weight: 5, opacity: 1 }).addTo(g);
    if (!live && points.length) {
      const first = points[0]!;
      const last = points[points.length - 1]!;
      L.circleMarker([first.lat, first.lon], { radius: 6, color: '#000', weight: 2, fillColor: '#ffb800', fillOpacity: 1 }).addTo(g);
      L.circleMarker([last.lat, last.lon], { radius: 6, color: '#000', weight: 2, fillColor: '#ff2a2a', fillOpacity: 1 }).addTo(g);
      m.fitBounds(L.latLngBounds(points.map((p) => [p.lat, p.lon] as [number, number])), { padding: [24, 24], maxZoom: 17 });
    }
  }, [points, live, color, targetPaceS]);

  useEffect(() => {
    const m = map.current;
    if (!m || !live) return;
    const target = position ?? (points.length ? points[points.length - 1]! : null);
    if (!target) return;
    const ll: [number, number] = [target.lat, target.lon];
    if (!marker.current) {
      // Renderer propio (SVG): moverlo cada segundo no obliga a repintar la ruta del canvas.
      marker.current = L.circleMarker(ll, { radius: 8, color: '#000', weight: 3, fillColor: '#ff2a2a', fillOpacity: 1, renderer: L.svg({ padding: 0.1 }) }).addTo(m);
      m.setView(ll, 17);
      centered.current = true;
    } else marker.current.setLatLng(ll);
    if (!follow) {
      centered.current = false;
      return;
    }
    // «Centrar» recién tocado: al medio. Después, seguir sin perseguir: el mapa sólo se mueve cuando el corredor sale del
    // 40 % central. Centrar en cada lectura animaba y redibujaba toda la ruta una vez por segundo (la mitad del gasto).
    if (!centered.current) {
      m.panTo(ll, { animate: true });
      centered.current = true;
      return;
    }
    const sz = m.getSize();
    m.panInside(ll, { padding: [sz.x * 0.3, sz.y * 0.3], animate: true });
  }, [position, points, live, follow]);

  return (
    <div className={`relative overflow-hidden border border-line ${className}`}>
      <div ref={el} className="size-full bg-void" />
      {live && !follow && (
        <button
          type="button"
          onClick={() => setFollow(true)}
          className="absolute right-2 top-2 z-[500] border border-active bg-void px-3 py-2 text-[0.625rem] font-bold uppercase tracking-[0.2em] text-active"
        >
          Centrar
        </button>
      )}
    </div>
  );
}
