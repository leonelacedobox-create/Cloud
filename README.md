# GymVoz

PWA de entrenamiento en gimnasio, mobile-first, sin conexión y guiada por voz en español.

```bash
npm install
npm run dev      # desarrollo
npm test         # pruebas
npm run build    # comprobación de tipos + build de producción
npm run preview  # sirve el build (el modo sin conexión solo funciona aquí, no en dev)
```

Instalar la app en el teléfono requiere servirla por HTTPS.

## Estructura

`[ ]` = pendiente (fase 2).

```
├── index.html
├── vite.config.ts                  Vite, Tailwind y PWA
├── public/icons/                   Iconos de la app
└── src/
    ├── main.tsx
    ├── App.tsx                     Vista provisional → [ ] rutas y navegación
    ├── index.css
    ├── types/gym.ts                Modelos de datos
    ├── data/machines.ts            Catálogo inicial (23 máquinas)
    ├── utils/
    │   ├── voice.ts                Frases, avisos de descanso y motor de voz
    │   ├── [ ] image.ts            Compresión de fotos
    │   ├── [ ] units.ts            Conversión kg / lb
    │   └── [ ] backup.ts           Exportar / importar JSON
    ├── components/
    │   ├── MachineIllustrations.tsx    Ilustración SVG por id de máquina
    │   ├── MachineImage.tsx            Foto del usuario o, si no hay, ilustración
    │   ├── illustrations/primitives.tsx
    │   └── [ ] BottomNav, RestTimer, MachineFormModal, ChangeImageModal…
    ├── [ ] db/index.ts             IndexedDB (idb)
    ├── [ ] store/                  Zustand: máquinas, rutinas, entrenamiento, ajustes
    ├── [ ] hooks/                  useRestTimer, useWakeLock
    └── [ ] pages/                  Catalog, Routines, Workout, Settings
```

## Convenciones de datos

- Los pesos se guardan en kg; `lb` es solo presentación.
- Peso 0 = sin carga.
- En cardio, las repeticiones son minutos.
