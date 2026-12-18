package ar.deficitos.app;

/**
 * Cuándo bajar y cuándo devolver la música de las otras apps mientras habla la voz (C2 0.0.106).
 * Sin clases de Android, para probarla en la JVM: DosNative le pasa el hilo principal y el foco de audio.
 */
final class DuckGate {

    /** Margen después de la última frase: dos avisos seguidos no suben y bajan la música de golpe. */
    static final long RELEASE_MS = 400;

    /** El hilo principal (un Handler en la app). */
    interface Main {
        void post(Runnable r);

        void postDelayed(Runnable r, long ms);

        void remove(Runnable r);
    }

    private final Main main;
    private final Runnable duck;
    private final Runnable release;
    private String lastId = "";

    /** `duck` pide bajar la música y `release` la devuelve; los dos corren en `main` y se pueden repetir. */
    DuckGate(Main main, Runnable duck, Runnable release) {
        this.main = main;
        this.duck = duck;
        this.release = release;
    }

    /** Red por si el motor no avisa el final: 4 s más unos 150 ms por letra, más si la voz es lenta. */
    static long safetyMs(int letters, float rate) {
        return 4000 + (long) (Math.max(0, letters) * 150 / Math.max(0.5f, rate > 0 ? rate : 1f));
    }

    /** Empieza la frase `id`: la música baja (la anterior, si seguía, quedó cortada por QUEUE_FLUSH). */
    synchronized void hold(String id, long safetyMs) {
        lastId = id;
        main.remove(release);
        main.post(duck);
        main.postDelayed(release, safetyMs);
    }

    /** Terminó, falló o se cortó la frase `id`: si era la última pedida, la música vuelve en RELEASE_MS. */
    synchronized void finished(String id) {
        if (id == null || !id.equals(lastId)) return;
        main.remove(release);
        main.postDelayed(release, RELEASE_MS);
    }

    /** Callar a mano: si después no viene otra frase, la música vuelve. */
    synchronized void stopped() {
        finished(lastId);
    }

    /** La app se cierra: la música vuelve ya. */
    synchronized void close() {
        main.remove(release);
        release.run();
    }
}
