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

Los datos se guardan solo en el dispositivo (IndexedDB). El servidor debe devolver `index.html`
para cualquier ruta desconocida (`/routines`, `/workout`…).

## Publicar

`vercel.json` ya incluye la configuración: en Vercel basta con importar el repositorio y pulsar
Deploy. Cada cambio en `main` se publica solo, si pasan las pruebas.

Usa siempre la misma dirección: los datos guardados pertenecen a ella y no pasan a otra (para
moverlos, exporta e importa la copia desde Ajustes).

## Estructura

```
src/
├── App.tsx              Rutas y navegación
├── types/               Modelos de datos
├── data/                Catálogo inicial (23 máquinas) y rutinas de partida
├── db/index.ts          IndexedDB
├── store/gym.ts         Estado (Zustand); guarda cada cambio y lanza la voz
├── hooks/               Cuentas atrás, pantalla encendida, inicio de rutina
├── utils/
│   ├── workout.ts       Reglas del entrenamiento (funciones puras)
│   ├── progress.ts      Última vez, récords y evolución
│   ├── voice.ts         Frases y motor de voz
│   ├── image.ts         Compresión de fotos y descarga desde URL
│   ├── machineCard.tsx  Ficha de máquina en PNG
│   ├── backup.ts        Copia de seguridad JSON
│   └── units.ts         kg / lb
├── components/          Ilustraciones SVG, formularios, cronómetro…
└── pages/               Catálogo, Rutinas, Entrenar, Historial, Ajustes
```

## Convenciones de datos

- Los pesos se guardan en kg; `lb` es solo presentación.
- Peso 0 = sin carga.
- En cardio, las repeticiones son minutos.
