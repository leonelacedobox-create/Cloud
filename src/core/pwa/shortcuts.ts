/** Accesos directos del ícono (mantener presionado en Android / menú en escritorio). */
export type Shortcut = 'run' | 'weight' | 'water' | 'craving';

const ALL: readonly Shortcut[] = ['run', 'weight', 'water', 'craving'];

/** `?go=run` → 'run'. Cualquier otra cosa → null. */
export function parseShortcut(search: string): Shortcut | null {
  const v = new URLSearchParams(search).get('go');
  return v && (ALL as readonly string[]).includes(v) ? (v as Shortcut) : null;
}

/** Quita `go` de la URL para que una recarga no repita la acción. */
export function stripShortcut(href: string): string {
  const u = new URL(href);
  u.searchParams.delete('go');
  return u.pathname + (u.search === '?' ? '' : u.search) + u.hash;
}
