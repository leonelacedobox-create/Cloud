package ar.deficitos.app;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertTrue;

import java.util.ArrayList;
import java.util.List;
import org.junit.Before;
import org.junit.Test;

/** C2 0.0.106: la música de otra app baja mientras habla la voz y vuelve al terminar, sin rebotes. */
public class DuckGateTest {

    /** Hilo principal con reloj virtual: corre las tareas en orden de tiempo (y de llegada, a igual tiempo). */
    static final class FakeMain implements DuckGate.Main {
        private static final class Task {
            final long at;
            final long n;
            final Runnable r;

            Task(long at, long n, Runnable r) {
                this.at = at;
                this.n = n;
                this.r = r;
            }
        }

        long now = 0;
        private long n = 0;
        private final List<Task> tasks = new ArrayList<>();

        @Override
        public void post(Runnable r) {
            postDelayed(r, 0);
        }

        @Override
        public void postDelayed(Runnable r, long ms) {
            tasks.add(new Task(now + ms, n++, r));
        }

        @Override
        public void remove(Runnable r) {
            tasks.removeIf(t -> t.r == r);
        }

        void advance(long ms) {
            long end = now + ms;
            while (true) {
                Task next = null;
                for (Task t : tasks) if (t.at <= end && (next == null || t.at < next.at || (t.at == next.at && t.n < next.n))) next = t;
                if (next == null) break;
                tasks.remove(next);
                now = next.at;
                next.r.run();
            }
            now = end;
        }
    }

    private FakeMain main;
    private DuckGate gate;
    /** true = la música está baja (tenemos el foco). */
    private boolean ducked;
    private int ducks;
    private int releases;

    @Before
    public void setUp() {
        main = new FakeMain();
        gate = new DuckGate(main, () -> {
            ducked = true;
            ducks++;
        }, () -> {
            ducked = false;
            releases++;
        });
    }

    private void say(String id) {
        gate.hold(id, DuckGate.safetyMs(10, 1f));
    }

    @Test
    public void bajaAlHablarYVuelve400msDespuesDelFinal() {
        say("dos1");
        main.advance(0);
        assertTrue("baja apenas empieza", ducked);
        main.advance(1500);
        gate.finished("dos1");
        main.advance(DuckGate.RELEASE_MS - 1);
        assertTrue("sigue baja durante el margen", ducked);
        main.advance(1);
        assertEquals(false, ducked);
        assertEquals(1, releases);
    }

    @Test
    public void dosAvisosSeguidosNoSubenYBajanLaMusica() {
        say("dos1");
        main.advance(1200);
        gate.finished("dos1");
        main.advance(200);
        say("dos2");
        main.advance(300);
        assertTrue(ducked);
        assertEquals("el margen del primero no corta el segundo", 0, releases);
        gate.finished("dos2");
        main.advance(DuckGate.RELEASE_MS);
        assertEquals(false, ducked);
        assertEquals(1, releases);
    }

    @Test
    public void elFinDeUnaFraseCortadaNoDevuelveLaMusicaDeLaSiguiente() {
        say("dos1");
        main.advance(500);
        say("dos2");
        gate.finished("dos1"); // QUEUE_FLUSH cortó la primera: su aviso llega tarde
        main.advance(2000);
        assertTrue(ducked);
        assertEquals(0, releases);
    }

    @Test
    public void callarYHablarEnseguidaMantieneLaMusicaBaja() {
        say("dos1");
        main.advance(500);
        gate.stopped(); // say() de la app: cancel() y enseguida speak()
        say("dos2");
        main.advance(2000);
        assertTrue(ducked);
        assertEquals(0, releases);
        gate.stopped();
        main.advance(DuckGate.RELEASE_MS);
        assertEquals("callar a mano devuelve la música", false, ducked);
    }

    @Test
    public void siElMotorNoAvisaElFinalLaMusicaVuelveIgual() {
        long safety = DuckGate.safetyMs(10, 1f);
        say("dos1");
        main.advance(safety - 1);
        assertTrue(ducked);
        main.advance(1);
        assertEquals(false, ducked);
    }

    @Test
    public void laRedAlcanzaParaFrasesLargasYVocesLentas() {
        assertEquals(4000 + 1500, DuckGate.safetyMs(10, 1f));
        assertTrue("voz lenta: más tiempo", DuckGate.safetyMs(60, 0.7f) > DuckGate.safetyMs(60, 1f));
        assertEquals("velocidad inválida = normal", DuckGate.safetyMs(60, 1f), DuckGate.safetyMs(60, 0f));
        assertEquals("nunca menos que a media velocidad", DuckGate.safetyMs(60, 0.5f), DuckGate.safetyMs(60, 0.1f));
        // la frase más larga de la evacuación (~90 letras) a velocidad 0,8 tiene más de 20 s
        assertTrue(DuckGate.safetyMs(90, 0.8f) > 20000);
    }

    @Test
    public void unAvisoDesconocidoNoHaceNada() {
        say("dos1");
        main.advance(0);
        gate.finished("otro");
        gate.finished(null);
        main.advance(DuckGate.RELEASE_MS * 2);
        assertTrue(ducked);
    }

    @Test
    public void alCerrarLaAppLaMusicaVuelveYaYNoRebota() {
        say("dos1");
        main.advance(100);
        gate.close();
        assertEquals(false, ducked);
        main.advance(60000);
        assertEquals("la red ya no corre después de cerrar", 1, releases);
        assertEquals(1, ducks);
    }

    @Test
    public void cadaFraseVuelveAPedirElFoco() {
        // si una llamada nos sacó el foco, la frase siguiente lo vuelve a pedir
        say("dos1");
        main.advance(0);
        say("dos2");
        main.advance(0);
        assertEquals(2, ducks);
    }
}
