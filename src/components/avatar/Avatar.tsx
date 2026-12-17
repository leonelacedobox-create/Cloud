/** Avatar táctico: foto propia en escala de grises o silueta placeholder. */
/** `size`: px o un largo CSS (p. ej. clamp) para achicarlo en pantallas angostas. */
export function Avatar({ src, size = 96, tone = 'active' }: { src: string | null; size?: number | string; tone?: 'active' | 'ok' | 'alert' }) {
  const border = { active: 'border-active', ok: 'border-ok', alert: 'border-alert' }[tone];
  return (
    <div className={`relative shrink-0 overflow-hidden border bg-void ${border}`} style={{ width: size, height: size }}>
      {src ? (
        <img src={src} alt="Avatar" className="size-full object-cover contrast-125 grayscale" draggable={false} />
      ) : (
        <svg viewBox="0 0 96 96" className="size-full" aria-label="Avatar vacío">
          <defs>
            <pattern id="av-grid" width="8" height="8" patternUnits="userSpaceOnUse">
              <path d="M8 0H0V8" fill="none" stroke="#161616" strokeWidth="1" />
            </pattern>
          </defs>
          <rect width="96" height="96" fill="url(#av-grid)" />
          <circle cx="48" cy="36" r="15" fill="#1c1c1c" stroke="#333" />
          <path d="M18 96c2-22 14-32 30-32s28 10 30 32" fill="#1c1c1c" stroke="#333" />
          <path d="M48 14v8M48 50v8M26 36h8M62 36h8" stroke="#ff2a2a" strokeWidth="1.5" />
          <text x="48" y="90" textAnchor="middle" fontSize="9" fill="#8a8a8a" letterSpacing="1.5" fontFamily="monospace">
            SIN FOTO
          </text>
        </svg>
      )}
      <span className="pointer-events-none absolute inset-x-0 top-0 h-px bg-white/10" aria-hidden />
    </div>
  );
}
