# DEFICIT//OS · checklist de flujo completo en el celular

Lista para recorrer **en un teléfono real** antes de dar por buena una versión. Lo que se puede automatizar ya
lo cubre la prueba de punta a punta (alta → pesaje → comida → agua → carrera con GPS → historial → fuerza →
respaldo → restaurar en otro teléfono), que pasa en Android (Pixel 5), iPhone 13 e iPhone SE emulados. Esta lista
cubre lo que un emulador **no puede** comprobar: sensores, permisos reales, pantalla bloqueada, batería y el
sistema matando la app.

Marcá cada casilla. Si algo falla, anotá el modelo, el sistema y la hora: el Diagnóstico (Ajustes → Diagnóstico)
muestra versión, permisos, arranque y trabas.

## 0. Antes de empezar

- [ ] Batería arriba del 50 % y sin ahorro de energía (después se prueba con ahorro).
- [ ] Exportá un respaldo de lo que ya tengas (Ajustes → Respaldo → *Exportar respaldo .json*).
- [ ] Anotá la versión que muestra la esquina (por ejemplo «C2 · v0.0.94»).

## 1. Instalación

- [ ] **Android (APK):** se instala desde `descargas/DEFICIT-OS.apk` y abre sin pantalla en blanco.
- [ ] **Android (navegador):** Chrome ofrece instalar; abre a pantalla completa, sin barra de direcciones.
- [ ] **iPhone:** Safari → Compartir → *Agregar a pantalla de inicio*; abre a pantalla completa.
- [ ] Al actualizar sobre una versión anterior, los datos siguen (peso, carreras, racha).
- [ ] Los accesos directos (mantener apretado el ícono) muestran Correr, Registrar peso, +250 ml y Antojo.

## 2. Alta y primer día

- [ ] El alta acepta el peso con coma desde el teclado del teléfono (por ejemplo 95,4).
- [ ] La fecha límite abre el selector nativo de fecha.
- [ ] El HUD muestra números con coma decimal y punto de miles (1.755 kcal, 6,01 km).
- [ ] Ningún texto se corta ni sale de la pantalla en tu tamaño de letra del sistema.

## 3. GPS y permisos (lo más importante)

- [ ] La primera vez que tocás *Iniciar carrera*, el sistema pide permiso de ubicación.
- [ ] **Si lo negás:** aparece la causa («Permiso denegado») con los pasos de tu sistema, y *Reintentar GPS*.
- [ ] Al darlo desde los ajustes del teléfono y volver a la app, el GPS se reintenta solo.
- [ ] **Ubicación aproximada** (Android 12+ / iPhone «Ubicación exacta» apagado): la app lo avisa en ámbar.
- [ ] **GPS apagado** en el panel rápido: la app avisa; al prenderlo y volver, se recupera solo.
- [ ] Al aire libre, *Listo para largar* aparece en menos de 1 minuto.

## 4. Carrera real (salí a correr 15 minutos o más)

- [ ] La distancia avanza y coincide (±5 %) con otra app o un recorrido conocido.
- [ ] **Pantalla bloqueada:** la voz sigue cantando cada km (ritmo y tiempo).
- [ ] **Con música (APK):** con Spotify u otra app sonando, la música baja mientras habla la voz, no se pausa y
  vuelve a su volumen al terminar la frase.
- [ ] **Evacuación con voz de la base:** con la pantalla bloqueada se escuchan el parte cada 3 min, la historia y el
  apoyo, y ninguno tapa un aviso de la horda («Horda a 50 metros» sale enseguida).
- [ ] **Modo silencio / vibración:** decidí si querés el pitido; anotá si suena o no.
- [ ] **Vibración por km** (solo Android; iPhone en la web no vibra).
- [ ] Al entrar en un túnel o bajo techo: a los 20 s avisa «Señal GPS perdida» una vez, y «Señal recuperada» al salir.
- [ ] Pausa y Finalizar solo responden manteniendo apretado (no se disparan en el bolsillo).
- [ ] Bloqueo automático: la pantalla ignora toques hasta mantener 1,5 s.
- [ ] Al finalizar, el informe dice «✔ Guardada» y la carrera aparece en Historial.
- [ ] El mapa de la ruta se ve completo y sin teselas grises (con datos o wifi).
- [ ] Tocar «OSM» o «CARTO» en el mapa abre el navegador aparte; al volver, la carrera sigue en la app.

## 5. El sistema mata la app en plena carrera

- [ ] Arrancá una carrera, caminá 2 minutos y cerrá la app desde el selector de apps.
- [ ] Al volver: la carrera vuelve en pausa con los km y «Último guardado hace X».
- [ ] *Reanudar* sigue sumando; *Finalizar* la guarda.
- [ ] Una carrera olvidada más de 3 horas se cierra y guarda sola al abrir (aviso «Carrera sin cerrar»).

## 6. Batería y segundo plano

- [ ] Una carrera de 30 minutos gasta una batería razonable (el informe muestra el consumo por hora).
- [ ] Con **ahorro de energía** activado, el GPS sigue tomando lecturas (el informe dice lecturas/min).
- [ ] *Ahorro extremo* (sin mapa, números cada 2 s) funciona con la pantalla bloqueada.

## 7. Comida, agua, fuerza, sueño

- [ ] Un atajo de comida se registra con un toque y descuenta del presupuesto.
- [ ] +250 ml de agua desde el acceso directo del ícono.
- [ ] El contador de fuerza suma con toques rápidos sin hacer zoom.
- [ ] Temporizador HIIT: los pitidos y la voz marcan trabajo y pausa con la pantalla bloqueada.
- [ ] Cargar horas de sueño con *Por horario* (selector de hora nativo).

## 8. Fotos

- [ ] *Foto de hoy* abre la cámara o la galería.
- [ ] **iPhone:** una foto HEIC se guarda (o, si el sistema no la convierte, el aviso lo explica).
- [ ] Una foto de 10 MB o más se achica sola (Ajustes → Almacenamiento muestra el total de fotos).

## 9. Respaldo y restaurar

- [ ] *Exportar respaldo* abre el menú de compartir del teléfono (o descarga el .json).
- [ ] Guardalo en Drive, iCloud o mandalo por mail.
- [ ] Las copias automáticas diarias aparecen en Ajustes → Respaldo (una por día).
- [ ] *Borrar todos los datos* (dos toques) deja la app en el alta y **sin copias** en Ajustes → Respaldo: el
  historial sólo vuelve con el .json exportado. Hacelo después de exportar.
- [ ] En otro teléfono, o tras borrar: *Importar respaldo .json* → mantener para reemplazar → vuelve todo.
- [ ] Ajustes → Almacenamiento: anotá el porcentaje usado (con muchas fotos, avisa en ámbar desde el 60 %).

## 10. Sin conexión

- [ ] En modo avión, la app abre y se puede registrar comida, agua y peso.
- [ ] Una carrera en modo avión con GPS se guarda (el mapa se ve sin fondo).
- [ ] Al volver la red, nada se pierde.

## 11. Avisos y diagnóstico

- [ ] La alerta diaria de pesaje salta una vez por día si no te pesaste a la hora fijada.
- [ ] Ajustes → Diagnóstico muestra *Arranque* (segundos) y *Trabas > 50 ms*: anotá los valores de tu teléfono.

## Lo que todavía no se pudo verificar en dispositivos reales

Voz con pantalla bloqueada, pitidos en modo silencio, vibración, podómetro, GPS real (permisos, cambio de
permiso en caliente, ubicación aproximada), el puente nativo del APK, iOS en general, el filtro nocturno en
Safari, portapapeles, selector nativo de fecha (`showPicker`), cortes de palabras con las fuentes del sistema,
fotos HEIC, borrado de IndexedDB por el sistema, consultas de contenedor en navegadores viejos y los tiempos
reales de arranque.

## Recordatorio

La carpeta `privado/` de tu computadora guarda la **firma del APK** (`deficit-os-firma.jks` y
`firma-android.properties`). No se sube al repositorio. Si la perdés, las próximas versiones del APK no se
podrán instalar encima de la actual (habría que desinstalar y perder los datos que no estén respaldados).
Guardá una copia en un lugar seguro y fuera de la computadora.
