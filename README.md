# DEFICIT//OS

PWA mobile-first para pérdida de peso agresiva y running con GPS.
Stack: Vite + React 19 + TypeScript (strict) + Tailwind CSS v4. Estado persistido en `localStorage`.

## Comandos

```bash
npm install
npm run dev        # desarrollo local
npm run host       # expone en la red local (probar desde el celular)
npm run build      # typecheck + build de producción en dist/
npm run preview    # sirve dist/ en la red local
npm test           # tests unitarios (vitest)
```

> El GPS (`navigator.geolocation`) exige HTTPS en el celular (salvo `localhost`).

## Arquitectura

```
src/
  config/       constantes globales: nombre, versión, claves de storage
  core/         lógica pura sin UI (storage, device; luego cálculos, GPS)
  components/   UI reutilizable (hud/, layout/)
  screens/      pantallas
  styles/       tokens de diseño (@theme) + CSS base
```

- **Versión**: única fuente en `package.json` → inyectada como `__APP_VERSION__`.
- **Storage**: todas las claves con prefijo `dos:` (`src/config/app.ts`).
- **Colores**: `void #000`, `panel #111`, `line #222`, `alert #FF2A2A`, `ok #00FF66`, `active #FFB800`.

## Versiones

| Versión | Contenido |
|---|---|
| 0.0.1 | Shell móvil: viewport bloqueado, safe-areas, fondo negro, tipografía mono, etiqueta de versión, registro de arranque en localStorage |
