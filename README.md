# Mis Horas

App para el celular que lleva la cuenta de las horas de trabajo y calcula cuánto se cobra el lunes.

- Tocás el micrófono y decís **"entré"** o **"salí"** (o usás los botones) y guarda la hora.
- Suma las horas de lunes a domingo y las multiplica por lo que cobrás por hora.
- Un turno cuenta para el día en que empezó, aunque termine después de la medianoche.
- Más de un turno por día, corrección a mano y copia de seguridad.

Versión actual: **1.0.0**. Ver [CHANGELOG.md](CHANGELOG.md).

## Descargar

- **Android**: https://github.com/leonelacedobox-create/Cloud/raw/refs/heads/claude/work-hours-tracker-app-6i9j3w/descargas/MisHoras.apk
  Al abrir el archivo, Android pide permiso para instalar apps de origen desconocido: hay que aceptarlo una vez.
- **iPhone**: abrir https://leonelacedobox-create.github.io/Cloud/ en **Safari** → Compartir → **Agregar a inicio**.
  Guía paso a paso con dibujos: https://leonelacedobox-create.github.io/Cloud/instalar-iphone.html
  (también en imágenes para WhatsApp: `descargas/guia-iphone-1.png`, `-2.png` y `-3.png`).

## Activación

La app abre bloqueada y muestra el **código del celular**. El comprador se lo manda al vendedor, que genera con su
generador privado un **código de activación** que solo funciona en ese celular.

- `src/licencia-core.js`: firma Ed25519. La app tiene solo la clave pública; la privada nunca se sube.
- `privado/` (ignorado por git): clave del vendedor, generador de códigos y firma del APK.

## Compilar

Requiere Node 24, JDK 21 y el SDK de Android (plataforma 37).

```
npm install
npm run sync                       # arma licencia.js y www/ y los copia al proyecto Android
cd android && ./gradlew assembleRelease
```

Para publicar una actualización que se instale encima de la anterior, hay que firmarla con la misma firma
(`privado/firma-android.properties` y `privado/mis-horas-firma.jks`) y subir `versionCode` en
`android/app/build.gradle`.

![Captura de la app](captura.png)
