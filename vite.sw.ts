import { createHash } from 'node:crypto';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative, sep } from 'node:path';
import { build, type Plugin, type ResolvedConfig } from 'vite';

function walk(dir: string): string[] {
  let out: string[] = [];
  for (const n of readdirSync(dir)) {
    const p = join(dir, n);
    out = statSync(p).isDirectory() ? out.concat(walk(p)) : out.concat(p);
  }
  return out;
}

/**
 * Service worker sin dependencias: al terminar el build empaqueta `entry` como IIFE en `sw.js`
 * con la lista de precache (todo el build + public/) y una versión = hash del contenido.
 */
export function serviceWorker(entry: string, appVersion: string): Plugin {
  let cfg: ResolvedConfig;
  let files: string[] = [];
  let version = '';
  return {
    name: 'dos-service-worker',
    apply: 'build',
    configResolved(c) {
      cfg = c;
    },
    writeBundle(_opts, bundle) {
      const h = createHash('sha256');
      const list = new Map<string, string | Uint8Array>();
      for (const [name, item] of Object.entries(bundle)) {
        if (name.endsWith('.map')) continue;
        list.set(name, item.type === 'chunk' ? item.code : item.source);
      }
      if (cfg.publicDir) for (const f of walk(cfg.publicDir)) list.set(relative(cfg.publicDir, f).split(sep).join('/'), readFileSync(f));
      files = [...list.keys()].sort();
      for (const f of files) h.update(f).update(list.get(f)!);
      version = `${appVersion}-${h.digest('hex').slice(0, 8)}`;
    },
    async closeBundle() {
      await build({
        configFile: false,
        logLevel: 'warn',
        publicDir: false,
        define: {
          __SW_PRECACHE__: JSON.stringify(files),
          __SW_VERSION__: JSON.stringify(version),
        },
        build: {
          outDir: cfg.build.outDir,
          emptyOutDir: false,
          copyPublicDir: false,
          minify: true,
          lib: { entry, formats: ['iife'], name: 'dosSw', fileName: () => 'sw.js' },
        },
      });
      cfg.logger.info(`  sw.js · ${files.length} archivos en precache · ${version}`);
    },
  };
}
