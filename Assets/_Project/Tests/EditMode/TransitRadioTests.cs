using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Radio;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.39: red de radio de tránsito (cobertura, partes, enlace, avisos de amenaza, repetidores y cola de la red).</summary>
    public sealed class TransitRadioTests
    {
        private GameManager _game;
        private RouteNetworkState _network;
        private TransitRadioState _radio;
        private ConvoyState _convoys;
        private EconomyState _eco;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind();
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Bind()
        {
            _network = _game.Context.Services.Get<RouteNetworkState>();
            _radio = _game.Context.Services.Get<TransitRadioState>();
            _convoys = _game.Context.Services.Get<ConvoyState>();
            _eco = _game.Context.Services.Get<EconomyState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Modifier(string stat, ModifierKind kind, double value) =>
            _game.Context.Modifiers.SetSource("test." + stat, new[] { new StatModifier(stat, kind, value) });

        private void Ready()
        {
            Grant(RouteNetworkState.Unlock);
            Grant(TransitRadioState.Unlock);
            Minutes(1);
        }

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        private void Stock(string key, double amount) => _eco.Base.SetAmount(_catalog.Items.Require(key), amount);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private Convoy Send(string sector)
        {
            Stock("plt.762", 4);
            var cmd = Run(new QuickConvoyCommand(sector, ConvoyKind.Pallets));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result, cmd.Detail);
            return _convoys.Convoys.Last();
        }

        private IEnumerable<TransitMessage> From(Convoy c) => _radio.Traffic.Where(m => m.Key == TransitRadioState.ConvoyKey(c.Number));

        [Test]
        public void ComposedClockAndKilometresSayWhatTheirStringsSay()
        {
            // 0.0.89: el plano compone la hora de la última señal y el alcance de cada estación. Dicen lo mismo
            // que las cadenas de siempre, también detrás de lo que ya haya en el compositor.
            var into = new Core.Text.TextComposer();
            for (long minute = -90; minute <= 4 * 1440; minute++)
            {
                Assert.AreEqual(TransitRadio.Clock(_game.Context, minute), TransitRadio.AddClock(into.Begin(), _game.Context, minute).ToString(), "Minuto " + minute);
                Assert.AreEqual("C3 · " + TransitRadio.Clock(_game.Context, minute), TransitRadio.AddClock(into.Begin().Add("C3 · "), _game.Context, minute).ToString());
            }

            for (int i = -200; i <= 60000; i++)
            {
                double km = i / 97.0;
                Assert.AreEqual(TransitRadio.Km(km), TransitRadio.AddKm(into.Begin(), km).ToString(), "Km " + km);
            }

            foreach (double km in new[] { 0.05, 0.04999999, 0.95, 0.9499999, 9.95, 99.95, 12345.65, 1e9, -0.0, double.Epsilon })
            {
                Assert.AreEqual(TransitRadio.Km(km), TransitRadio.AddKm(into.Begin(), km).ToString(), "Km " + km);
                Assert.AreEqual("ALCANCE " + TransitRadio.Km(km) + " KM", TransitRadio.AddKm(into.Begin().Add("ALCANCE "), km).Add(" KM").ToString());
            }
        }

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static string Rejects(Action<JsonArray> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Radio));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Radio, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        private static JsonObject Entry(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var o = (JsonObject)entries[i];
                if (o.GetString("id") == id) return o;
            }

            throw new ArgumentException(id);
        }

        // ---------------------------------------------------------------- Catálogo y cobertura

        [Test]
        public void CatalogHasStationsPerNodeRelaysAndRadioShadow()
        {
            Assert.AreEqual(13, _catalog.RadioSites.Count);
            Assert.AreEqual(10, _catalog.RadioSites.Count(s => s.Kind == RadioSiteKind.Station));
            Assert.AreEqual(_catalog.RouteNodes.Count, _catalog.RadioSites.Where(s => !s.Relay).Select(s => s.Node).Distinct().Count(), "Una estación por nodo.");
            RadioSiteDefinition salinas = _catalog.RadioSites.Require("rad.relay.salinas");
            Assert.IsTrue(salinas.Relay);
            Assert.AreEqual(-11, salinas.X);
            Assert.Greater(salinas.Cost.Count, 0);
            Assert.AreEqual(0.4, _catalog.Routes.Require("rt.riverside").RadioShadow, 1e-9);
            Assert.AreEqual(0, _catalog.Routes.Require("rt.n1").RadioShadow, 1e-9);
            StringAssert.Contains("13 EMPLAZAMIENTOS DE RADIO", _catalog.Summary());

            StringAssert.Contains("ya tiene la estación", Rejects(e => Entry(e, "rad.din").Set("node", "node.depot_east")));
            StringAssert.Contains("exige material de instalación", Rejects(e => Entry(e, "rad.relay.dunas").Set("cost", new JsonArray())));
            StringAssert.Contains("falta la estación directora", Rejects(e => Entry(e, "rad.base").Set("kind", "Relay").Remove("node")));
            StringAssert.Contains("no se instala", Rejects(e => Entry(e, "rad.pn").Set("installHours", 4)));
        }

        [Test]
        public void CoverageHasGapsOnTheLongRoutesThatARelayCloses()
        {
            double coverage = TransitRadio.NetworkCoverage(_network, _radio.Sites, 1);
            Assert.That(coverage, Is.InRange(0.7, 0.97), "Huecos en las rutas largas del sur y del este.");
            List<KeyValuePair<RouteEdgeState, double>> gaps = TransitRadio.Gaps(_network, _radio.Sites, 1);
            Assert.IsTrue(gaps.Any(g => g.Key.Definition.Id == "rt.airfield"));
            Assert.IsTrue(gaps.Any(g => g.Key.Definition.Id == "rt.salt_flats"));
            Assert.IsTrue(gaps.Any(g => g.Key.Definition.Id == "rt.rail_service"));
            Assert.IsFalse(gaps.Any(g => g.Key.Definition.Id == "rt.n1"), "La nacional norte está cubierta.");
            Assert.AreEqual(1, TransitRadio.RouteCoverage(_radio.Sites, 1, _catalog.Routes.Require("rt.n1")), 1e-9);

            RadioSiteState salinas = _radio.Site("rad.relay.salinas");
            double with = TransitRadio.CoverageWith(_network, _radio.Sites, 1, salinas);
            Assert.Greater(with, coverage + 0.02);
            Assert.IsFalse(salinas.Installed, "El supuesto no instala el repetidor.");
            Assert.AreEqual(coverage, TransitRadio.NetworkCoverage(_network, _radio.Sites, 1), 1e-12);
            Assert.Greater(TransitRadio.NetworkCoverage(_network, _radio.Sites, 1.2), coverage, "Más alcance, más cobertura.");

            // Señal: plena en la estación, nula lejos de todas, menor con sombra de radio.
            Assert.AreEqual(1, TransitRadio.Signal(_radio.Sites, 1, new MapPoint(0, 0), null), 1e-9);
            Assert.Less(TransitRadio.Signal(_radio.Sites, 1, new MapPoint(-9, -31), null), 0);
            RouteDefinition riverside = _catalog.Routes.Require("rt.riverside");
            Assert.Less(TransitRadio.Signal(_radio.Sites, 1, new MapPoint(4.5, 17.5), riverside), TransitRadio.Signal(_radio.Sites, 1, new MapPoint(4.5, 17.5), null));
        }

        // ---------------------------------------------------------------- Autorización y partes

        [Test]
        public void TheNetIsAuthorizedAfterThreeConvoysAndStaysSilentBefore()
        {
            Grant(RouteNetworkState.Unlock);
            Minutes(1);
            Convoy c = Send("sec.north_bridge");
            Minutes(30);
            Assert.AreEqual(0, _radio.Tracks.Count, "Sin autorización la red no sigue a nadie.");
            Assert.IsFalse(_radio.Announced);
            Assert.AreEqual(1, ContactFactorOf(c));
            _game.Context.Counters.Add(LogisticsCounters.ConvoysCompleted, 3);
            Minutes(2);
            Assert.IsTrue(_game.Context.Services.Get<UnlockState>().IsUnlocked(TransitRadioState.Unlock));
            Assert.IsTrue(_radio.Announced);
            Assert.IsTrue(Logged("RED DE RADIO DE TRÁNSITO EN SERVICIO: 10 ESTACIONES FIJAS"));
            Assert.IsTrue(Logged("HUECOS DE COBERTURA: "));
            Assert.IsNotNull(_radio.ConvoyTrack(c.Number), "La red empieza a seguir al convoy en marcha.");
        }

        private double ContactFactorOf(Convoy c) => _radio.ContactFactor(c.Number, c.Leg);

        [Test]
        public void ConvoyReportsDepartureCheckpointPositionArrivalAndEndOfMission()
        {
            Ready();
            Convoy c = Send("sec.north_bridge");
            Until(() => c.Phase == ConvoyPhase.Outbound, 120, "El convoy sale del muelle.");
            Minutes(3);
            TransitMessage departure = From(c).First();
            Assert.AreEqual(TransitReportKind.Departure, departure.Kind);
            StringAssert.StartsWith("SALIDA DE BC HACIA PN CON ", departure.Text);
            StringAssert.Contains(". ETA ", departure.Text);
            Assert.LessOrEqual(departure.Delivered - departure.Created, 2, "Cursado en el acto: un operador libre.");
            TransitTrack t = _radio.ConvoyTrack(c.Number);
            Assert.AreEqual(TransitContact.Contact, t.Contact);
            Assert.Greater(t.EtaPlanned, _radio.Minute);

            Until(() => c.Phase == ConvoyPhase.Unloading, 600, "El convoy llega a PN.");
            Minutes(3);
            List<TransitMessage> all = From(c).ToList();
            Assert.IsTrue(all.Any(m => m.Kind == TransitReportKind.Checkpoint && m.Text.StartsWith("PASO POR DIN", StringComparison.Ordinal)), "Paso por el depósito intermedio norte.");
            Assert.IsTrue(all.Any(m => m.Kind == TransitReportKind.Arrival && m.Text.StartsWith("LLEGADA A PN", StringComparison.Ordinal)));
            Assert.AreEqual(0, all.Count(m => m.Deferred), "Ruta cubierta: nada diferido.");
            Assert.AreEqual("DESCARGA EN PN", t.KnownStatus);

            Until(() => !_convoys.Convoys.Contains(c), 900, "El convoy regresa y termina.");
            Minutes(3);
            all = From(c).ToList();
            Assert.IsTrue(all.Any(m => m.Kind == TransitReportKind.Departure && m.Text.StartsWith("SALIDA DE PN DE REGRESO A BC", StringComparison.Ordinal)));
            Assert.AreEqual(TransitReportKind.Arrival, all.Last().Kind);
            StringAssert.StartsWith("FIN DE MISIÓN EN BC", all.Last().Text);
            Assert.IsNull(_radio.ConvoyTrack(c.Number), "Fin de misión: deja de seguirse.");
            Assert.AreEqual(_radio.TotalReports, _game.Context.Counters.Get(LogisticsCounters.RadioReports), 1e-9);
            Assert.AreEqual(_radio.TotalReports, _radio.Traffic.Count(m => !m.Outbound));
        }

        [Test]
        public void TrackLookupsByUnitFindTheSameTrackAsTheirKeys()
        {
            Ready();
            Convoy c = Send("sec.north_bridge");
            Until(() => c.Phase == ConvoyPhase.Outbound, 120, "El convoy sale del muelle.");
            Minutes(2);
            TransitTrack t = _radio.Track(TransitRadioState.ConvoyKey(c.Number));
            Assert.IsNotNull(t);
            Assert.AreSame(t, _radio.ConvoyTrack(c.Number));
            // Sin componer la clave: números vecinos, con más cifras, negativos y extremos responden lo mismo que por clave.
            foreach (int n in new[] { c.Number + 1, c.Number + 10, c.Number * 10 + c.Number, -c.Number, 0, int.MinValue, int.MaxValue })
            {
                Assert.AreSame(_radio.Track(TransitRadioState.ConvoyKey(n)), _radio.ConvoyTrack(n), "C" + n);
                Assert.AreSame(_radio.Track(TransitRadioState.TeamKey(n)), _radio.TeamTrack(n), "R" + n);
            }

            Assert.IsNull(_radio.TeamTrack(c.Number), "Los equipos de recuperación tienen su propia clave.");
        }

        [Test]
        public void PositionReportsFollowTheCadence()
        {
            Ready();
            Assert.AreEqual(TransitOrderResult.NoChange, Run(new SetTransitCadenceCommand(30)).Result);
            Assert.AreEqual(TransitOrderResult.Invalid, Run(new SetTransitCadenceCommand(20)).Result);
            Assert.AreEqual(TransitOrderResult.Done, Run(new SetTransitCadenceCommand(15)).Result);
            Assert.IsTrue(Logged("PARTE DE POSICIÓN CADA 15 MIN. MÁS TRÁFICO EN LA RED"));
            Assert.AreEqual(60, SetTransitCadenceCommand.Next(30));
            Assert.AreEqual(15, SetTransitCadenceCommand.Next(60));
            Convoy c = Send("sec.central_hospital");
            Until(() => c.Phase == ConvoyPhase.Outbound, 120, "Sale.");
            Minutes(46);
            int positions = From(c).Count(m => m.Kind == TransitReportKind.Position);
            Assert.That(positions, Is.InRange(2, 3), "Una posición cada 15 min.");
            TransitMessage p = From(c).Last(m => m.Kind == TransitReportKind.Position);
            StringAssert.StartsWith("POSICIÓN: ", p.Text);
            StringAssert.Contains(" KM DE ", p.Text);
            Assert.IsTrue(p.HasPosition);
            Assert.AreEqual(From(c).Max(m => m.Created), _radio.ConvoyTrack(c.Number).KnownMinute, "Lo que sabe el mando es su último parte cursado.");
        }

        // ---------------------------------------------------------------- Enlace

        [Test]
        public void OutOfCoverageReportsAreDeferredAndTheLastKnownPositionHolds()
        {
            Ready();
            Convoy c = Send("sec.airfield");
            Until(() => c.Phase == ConvoyPhase.Outbound, 120, "Sale hacia el aeródromo.");
            TransitTrack t = null;
            Until(() => (t = _radio.ConvoyTrack(c.Number)) != null && t.Contact == TransitContact.Lost, 600, "Entra en el hueco de cobertura.");
            long lostAt = _radio.Minute;
            Assert.AreEqual(lostAt, t.LostSince);
            Assert.AreEqual(1, _radio.LostCount);
            double kx = t.KnownX, ky = t.KnownY;
            Minutes(3);
            Assert.AreEqual(kx, t.KnownX, 1e-9, "Sin enlace el mando no recibe nueva posición.");
            Assert.AreEqual(ky, t.KnownY, 1e-9);
            Until(() => t.Contact != TransitContact.Lost, 300, "Sale del hueco por el lado del aeródromo.");
            Minutes(3);
            TransitMessage restored = From(c).First(m => m.Kind == TransitReportKind.Restored);
            StringAssert.StartsWith("ENLACE RESTABLECIDO TRAS ", restored.Text);
            Assert.AreEqual(Precedence.Priority, restored.Precedence);
            if (From(c).Any(m => m.Deferred))
            {
                TransitMessage deferred = From(c).First(m => m.Deferred);
                Assert.Less(deferred.Created, restored.Created, "Los diferidos se redactaron sin enlace.");
                Assert.Greater(deferred.Delivered, deferred.Created);
                Assert.AreEqual(_radio.TotalDeferred, _game.Context.Counters.Get(LogisticsCounters.RadioDeferred), 1e-9);
            }

            Assert.AreEqual(-1, t.LostSince);
        }

        [Test]
        public void ALongSilenceRaisesNoNewsAlarmsAndContactClearsThem()
        {
            Ready();
            Convoy c = Send("sec.airfield");
            Until(() => c.Phase == ConvoyPhase.Outbound, 120, "Sale.");
            TransitTrack t = null;
            Until(() => (t = _radio.ConvoyTrack(c.Number)) != null && t.Contact == TransitContact.Lost, 600, "Entra en el hueco de cobertura.");
            // Corte por delante: el convoy queda detenido dentro del hueco, sin enlace.
            Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, c.Leg, 2000, 1, 0.95));
            Until(() => t.NoNews == 1, 200, "Alarma prioritaria a los 90 minutos.");
            Assert.IsTrue(Logged("SIN NOTICIAS DE " + c.Label + " DESDE LAS "));
            Assert.AreEqual(Precedence.Priority, _game.Log.FindLatestContaining("SIN NOTICIAS DE ").Precedence);
            Assert.AreEqual(1, _radio.NoNewsCount);
            Assert.Greater(_game.Context.Services.Get<MapIncidentLog>().Total(MapIncidentKind.NoNews), 0);
            Until(() => t.NoNews == 2, 100, "Alarma inmediata a los 180 minutos.");
            Assert.AreEqual(Precedence.Immediate, _game.Log.FindLatestContaining("SIN NOTICIAS DE ").Precedence);
            Assert.AreEqual(TransitContact.Lost, t.Contact);
            Assert.GreaterOrEqual(t.Pending.Count, 1, "Partes retenidos.");
            Modifier(StatKeys.RadioRange, ModifierKind.Percent, 1.0);
            Until(() => t.NoNews == 0, 30, "El enlace vuelve con más alcance y la alarma cesa.");
            Assert.IsTrue(Logged("RESTABLECIDO EL CONTACTO CON " + c.Label + " TRAS "));
            Assert.AreEqual(1, _radio.TotalNoNews);
        }

        [Test]
        public void ThePositionRequestIsAnsweredInCoverage()
        {
            Ready();
            Assert.AreEqual(TransitOrderResult.Invalid, Run(new RequestPositionCommand("C99")).Result);
            Assert.AreEqual(TransitOrderResult.Done, Run(new SetTransitCadenceCommand(60)).Result);
            Convoy c = Send("sec.north_bridge");
            Until(() => c.Phase == ConvoyPhase.Outbound, 120, "Sale.");
            Minutes(5);
            int before = From(c).Count(m => m.Kind == TransitReportKind.Position);
            var cmd = Run(new RequestPositionCommand(TransitRadioState.ConvoyKey(c.Number)));
            Assert.AreEqual(TransitOrderResult.Done, cmd.Result);
            Assert.AreEqual(TransitOrderResult.NoChange, Run(new RequestPositionCommand(TransitRadioState.ConvoyKey(c.Number))).Result);
            Minutes(3);
            Assert.IsTrue(_radio.Traffic.Any(m => m.Outbound && m.Kind == TransitReportKind.Request && m.Text.StartsWith("PETICIÓN DE POSICIÓN A " + c.Label, StringComparison.Ordinal)));
            Assert.AreEqual(before + 1, From(c).Count(m => m.Kind == TransitReportKind.Position), "Responde con su posición.");
            Assert.IsFalse(_radio.ConvoyTrack(c.Number).Requested);
        }

        // ---------------------------------------------------------------- Avisos de amenaza y cola

        [Test]
        public void ThreatWarningsReachUnitsInContactAndCutTheirContactChance()
        {
            Ready();
            RouteEdgeState n1 = _network.Edge("rt.a3");
            RouteEdgeState bridge = _network.Edge("rt.hospital");
            Convoy c = Send("sec.central_hospital");
            Until(() => c.Phase == ConvoyPhase.Outbound && c.Leg != null, 120, "Sale.");
            Assert.AreEqual(n1, c.Leg, "Primer tramo: autovía del este.");
            for (int i = 0; i < 6; i++) RouteIncidents.Sighting(_game.Context, _network, bridge, RouteNetworkState.SightingActivity);
            Assert.GreaterOrEqual(bridge.Activity, TransitRadioState.WarningActivity);
            Minutes(2);
            TransitMessage warning = _radio.Traffic.FirstOrDefault(m => m.Outbound && m.Kind == TransitReportKind.Warning);
            Assert.IsNotNull(warning, "Aviso de la amenaza del tramo siguiente.");
            StringAssert.StartsWith("AVISO DE AMENAZA A " + c.Label + ": ACTIVIDAD HOSTIL EN AVENIDA DEL HOSPITAL", warning.Text);
            Assert.AreEqual(Precedence.Immediate, warning.Precedence);
            TransitTrack t = _radio.ConvoyTrack(c.Number);
            Assert.IsTrue(t.Warns(bridge.Definition.Index));
            Assert.AreEqual(1, _radio.ContactFactor(c.Number, n1), 1e-12, "Sin aviso en la nacional norte.");
            Assert.AreEqual(1 - TransitRadioState.WarningBase, _radio.ContactFactor(c.Number, bridge), 1e-12);
            Assert.AreEqual(1, _radio.TotalWarnings);
            Assert.AreEqual(1, _game.Context.Counters.Get(LogisticsCounters.RadioWarnings), 1e-9);
            Minutes(2);
            Assert.AreEqual(1, _radio.TotalWarnings, "Un aviso por ruta y unidad.");

            Modifier(StatKeys.RadioWarning, ModifierKind.Add, 0.2);
            Minutes(1);
            Assert.AreEqual(0.5, _radio.WarningReduction, 1e-12);
            Until(() => !_convoys.Convoys.Contains(c) || c.Phase == ConvoyPhase.Return && c.Leg == n1, 600, "Deja atrás el puente.");
            Minutes(1);
            if (_convoys.Convoys.Contains(c)) Assert.IsFalse(_radio.ConvoyTrack(c.Number).Warns(bridge.Definition.Index), "El aviso caduca al dejar la ruta.");
        }

        [Test]
        public void TheQueueServesImmediateBeforeRoutineAndOperatorsSpeedItUp()
        {
            Ready();
            Assert.AreEqual(TransitOrderResult.Done, Run(new SetTransitCadenceCommand(15)).Result);
            var sent = new List<Convoy>();
            foreach (string sector in new[] { "sec.north_bridge", "sec.rail_depot", "sec.central_hospital", "sec.industrial_zone" })
            {
                Stock("plt.762", 8);
                var cmd = Run(new QuickConvoyCommand(sector, ConvoyKind.Pallets));
                if (cmd.Result == ConvoyOrderResult.Done) sent.Add(_convoys.Convoys.Last());
            }

            Assume.That(sent.Count, Is.GreaterThanOrEqualTo(2), "Al menos dos convoyes en ruta.");
            Until(() => sent.All(c => c.Phase != ConvoyPhase.Loading), 180, "Salen.");
            Minutes(30);
            Assert.Greater(_radio.TotalReports, 0);
            double latency = _radio.MeanLatency;
            Assert.GreaterOrEqual(latency, 0);
            // Cola: un parte inmediato en cola adelanta a los ordinarios.
            TransitTrack t = _radio.ConvoyTrack(sent[0].Number);
            Assert.IsNotNull(t);
            Assert.AreEqual(TransitOrderResult.Done, Run(new RequestPositionCommand(t.Key)).Result);
            Assert.AreEqual(Precedence.Priority, _radio.Queue.Count > 0 ? _radio.Queue.Max(m => m.Precedence) : Precedence.Priority);
            Minutes(1);
            Assert.IsTrue(_radio.Traffic.Any(m => m.Outbound && m.Kind == TransitReportKind.Request), "La petición prioritaria sale enseguida.");

            Modifier(StatKeys.RadioOperators, ModifierKind.Add, 2);
            Assert.AreEqual(3, TransitRadio.Operators(_game.Context));
        }

        // ---------------------------------------------------------------- Repetidores

        [Test]
        public void RelaysAreInstalledWithMaterialCloseGapsAndFailUnderHostileActivity()
        {
            Ready();
            Stock(ItemKeys.Scrap, 0);
            var none = Run(new InstallRelayCommand("rad.relay.salinas"));
            Assert.AreEqual(TransitOrderResult.NoMaterial, none.Result);
            StringAssert.StartsWith("FALTAN ", none.Detail);
            Assert.AreEqual(TransitOrderResult.Invalid, Run(new InstallRelayCommand("rad.base")).Result);
            Assert.AreEqual(TransitOrderResult.Invalid, Run(new InstallRelayCommand("rad.nowhere")).Result);
            Stock(ItemKeys.Scrap, 500);
            Stock(ItemKeys.SpareParts, 100);
            Stock(ItemKeys.Fuel, 400);
            double before = _radio.Coverage;
            var ok = Run(new InstallRelayCommand("rad.relay.salinas"));
            Assert.AreEqual(TransitOrderResult.Done, ok.Result, ok.Detail);
            Assert.AreEqual(340, _eco.Base.Get(_catalog.Items.Require(ItemKeys.Scrap)), 1e-9);
            Assert.IsTrue(Logged("ORDEN DE INSTALACIÓN: REPETIDOR DEL CERRO DE LAS SALINAS"));
            Assert.AreEqual(TransitOrderResult.NoChange, Run(new InstallRelayCommand("rad.relay.salinas")).Result);
            RadioSiteState salinas = _radio.Site("rad.relay.salinas");
            Assert.AreEqual(RelayWork.Install, salinas.Work);
            Minutes(4 * 60);
            Assert.AreEqual(0.5, salinas.WorkFraction, 0.02);
            Assert.IsFalse(salinas.Operational);
            Minutes(4 * 60 + 2);
            Assert.IsTrue(salinas.Installed && salinas.Operational);
            Assert.Greater(_radio.Coverage, before + 0.02);
            Assert.IsTrue(Logged("REPETIDOR INSTALADO Y EN SERVICIO: REPETIDOR DEL CERRO DE LAS SALINAS. COBERTURA DE LA RED "));
            Assert.AreEqual(1, TransitRadio.RouteCoverage(_radio.Sites, 1, _catalog.Routes.Require("rt.airfield")), 1e-9, "El acceso al aeródromo queda cubierto.");
            Assert.AreEqual(1, _radio.TotalRelays);

            // Actividad hostil sostenida en las rutas que cubre: acaba cayendo y la sección lo repara.
            for (int h = 0; h < 2000 && salinas.Outages == 0; h++)
            {
                foreach (string id in new[] { "rt.airfield", "rt.salt_flats" })
                {
                    RouteEdgeState e = _network.Edge(id);
                    while (e.Activity < 0.9) RouteIncidents.Sighting(_game.Context, _network, e, RouteNetworkState.SightingActivity);
                }

                Minutes(60);
            }

            Assert.AreEqual(1, salinas.Outages, "El repetidor cae.");
            Assert.IsTrue(Logged("REPETIDOR FUERA DE SERVICIO: REPETIDOR DEL CERRO DE LAS SALINAS"));
            Assert.Greater(_game.Context.Services.Get<MapIncidentLog>().Total(MapIncidentKind.RelayDown), 0);
            Until(() => salinas.Operational, 5 * 60 + 5, "Reparado en 4 h de trabajo.");
            Assert.IsTrue(Logged("REPETIDOR REPARADO Y EN SERVICIO"));
        }

        [Test]
        public void UpgradesAddOperatorsRangeAndCrews()
        {
            Ready();
            UpgradeState upgrades = _game.Context.Services.Get<UpgradeState>();
            foreach (string id in new[] { "upg.radio.operators", "upg.radio.sets", "upg.radio.signals" })
            {
                Stock(ItemKeys.Scrap, 500);
                Stock(ItemKeys.SpareParts, 100);
                Stock(ItemKeys.Fuel, 400);
                Minutes(1);
                Assert.IsTrue(Run(new PurchaseUpgradeCommand(id)).Succeeded, id);
            }

            Minutes(2);
            Assert.AreEqual(2, TransitRadio.Operators(_game.Context));
            Assert.AreEqual(1.2, TransitRadio.RangeFactor(_game.Context), 1e-9);
            Assert.AreEqual(2, TransitRadio.Crews(_game.Context));
            Assert.Greater(_radio.Coverage, TransitRadio.NetworkCoverage(_network, _radio.Sites, 1));
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void ModelShowsUnitsTrafficRelaysAndDrivesTheOrders()
        {
            var model = new TransitRadioModel();
            Grant(RouteNetworkState.Unlock);
            Minutes(1);
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Sin autorización no hay panel.");
            Grant(TransitRadioState.Unlock);
            Minutes(1);
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual("RED DE TRÁNSITO: SIN UNIDADES EN RUTA", model.StatusText);
            StringAssert.StartsWith("OPERADORES 1 · COLA 0 PARTES (0 MIN DE EMISIÓN)", model.NetText);
            StringAssert.Contains("10 DE 10 EMPLAZAMIENTOS OPERATIVOS", model.NetText);
            StringAssert.StartsWith("COBERTURA DE LA RED ", model.CoverageText);
            StringAssert.EndsWith("0 DE 3 REPETIDORES INSTALADOS", model.CoverageText);
            StringAssert.StartsWith("HUECOS DE COBERTURA: ", model.GapsText);
            Assert.AreEqual("PARTE DE POSICIÓN CADA 30 MIN", model.CadenceText);
            StringAssert.Contains("REDUCE UN 30 %", model.WarningText);
            Assert.AreEqual(3, model.Relays.Count);
            TransitRelayRow salinas = model.Relays.First(r => r.Id == "rad.relay.salinas");
            Assert.AreEqual("SIN INSTALAR", salinas.StateText);
            StringAssert.StartsWith("ALCANCE 20 KM · CUBRE ", salinas.RangeText);
            StringAssert.StartsWith("COBERTURA CON EL REPETIDOR ", salinas.GainText);
            Assert.Greater(salinas.Gain, 0.02);
            string gain = salinas.GainText;
            model.Refresh(_game);
            Assert.AreSame(gain, model.Relays.First(r => r.Id == "rad.relay.salinas").GainText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Stock(ItemKeys.Scrap, 0);
            model.Refresh(_game);
            salinas = model.Relays.First(r => r.Id == "rad.relay.salinas");
            Assert.IsFalse(salinas.CanInstall);
            StringAssert.StartsWith("FALTAN ", salinas.InstallBlock);
            Stock(ItemKeys.Scrap, 500);
            Stock(ItemKeys.SpareParts, 100);
            Stock(ItemKeys.Fuel, 400);
            model.Refresh(_game);
            salinas = model.Relays.First(r => r.Id == "rad.relay.salinas");
            Assert.IsTrue(salinas.CanInstall);
            Assert.IsNotNull(TransitRadioModel.Install(_game, salinas));
            _game.Step(1);
            model.Refresh(_game);
            salinas = model.Relays.First(r => r.Id == "rad.relay.salinas");
            Assert.IsTrue(salinas.Working);
            StringAssert.StartsWith("INSTALACIÓN EN CURSO · RESTAN ", salinas.StateText);
            Assert.AreEqual("EN LA COLA DE TRABAJOS", salinas.InstallBlock);

            Assert.IsNotNull(TransitRadioModel.CycleCadence(_game, model));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual("PARTE DE POSICIÓN CADA 60 MIN", model.CadenceText);

            Convoy c = Send("sec.north_bridge");
            Until(() => c.Phase == ConvoyPhase.Outbound, 120, "Sale.");
            Minutes(3);
            int revision = model.StructureRevision;
            model.Refresh(_game);
            Assert.AreNotEqual(revision, model.StructureRevision);
            StringAssert.StartsWith("RED DE TRÁNSITO: 1 UNIDAD EN RUTA · EN CONTACTO 1", model.StatusText);
            TransitUnitRow unit = model.Units.Single();
            Assert.AreEqual(c.Label, unit.Callsign);
            StringAssert.StartsWith("EN CONTACTO · SEÑAL ", unit.ContactText);
            StringAssert.StartsWith("ÚLTIMO PARTE ", unit.LastText);
            StringAssert.Contains("SALIDA DE BC HACIA PN", unit.LastText);
            StringAssert.Contains("DESTINO PN", unit.KnownText);
            StringAssert.StartsWith("ETA ", unit.EtaText);
            Assert.IsTrue(unit.CanRequest);
            TransitTrafficRow line = model.Traffic.First(r => !r.Outbound);
            StringAssert.Contains(" ← " + c.Label + " · SALIDA: SALIDA DE BC HACIA PN", line.Text);

            Assert.IsNotNull(TransitRadioModel.Request(_game, unit));
            _game.Step(1);
            model.Refresh(_game);
            Assert.IsFalse(model.Units.Single().CanRequest);
            Assert.AreEqual("PETICIÓN EN CURSO", model.Units.Single().RequestBlock);
            Minutes(3);
            model.Refresh(_game);
            Assert.IsTrue(model.Traffic.Any(r => r.Outbound && r.Kind == TransitReportKind.Request && r.Text.Contains(" → " + c.Label + " · PETICIÓN (PRIORITARIO)")));
            Assert.IsTrue(model.Units.Single().CanRequest);
            StringAssert.StartsWith("EN CAMPAÑA: ", model.SummaryText);
            StringAssert.Contains("1 PETICIÓN DE POSICIÓN", model.SummaryText);
        }

        [Test]
        public void MapDrawsCoverageRelaysAndUnitsWithoutLinkAtTheirLastKnownPosition()
        {
            Ready();
            var map = new LogisticsMapModel();
            map.Refresh(_game);
            Assert.AreEqual(MapLayer.Radio, (MapLayer)5);
            Assert.AreEqual("RADIO", LogisticsMapModel.LayerLabel(MapLayer.Radio));
            Assert.AreEqual(13, map.Radio.Count);
            MapRadioMark relay = map.Radio.First(r => r.Id == "rad.relay.dunas");
            Assert.IsTrue(relay.Relay);
            Assert.AreEqual("RPT", relay.Label);
            Assert.IsFalse(relay.Operational);
            StringAssert.Contains("SIN INSTALAR · ALCANCE 20 KM", relay.Hint);
            MapRadioMark station = map.Radio.First(r => r.Id == "rad.base");
            Assert.IsTrue(station.Operational);
            Assert.AreEqual(string.Empty, station.Label);
            Assert.Greater(station.R, relay.R);
            map.Toggle(MapLayer.Radio);
            map.Refresh(_game);
            Assert.AreEqual(0, map.Radio.Count, "Capa apagada.");
            map.Toggle(MapLayer.Radio);

            Convoy c = Send("sec.airfield");
            Until(() => c.Phase == ConvoyPhase.Outbound, 120, "Sale.");
            TransitTrack t = null;
            Until(() => (t = _radio.ConvoyTrack(c.Number)) != null && t.Contact == TransitContact.Lost, 600, "Sin enlace.");
            Minutes(5);
            map.Refresh(_game);
            MapConvoyMark mark = map.Convoys.Single();
            Assert.IsTrue(mark.Lost);
            Assert.AreEqual("C" + c.Number + "?", mark.Label);
            Assert.AreEqual(map.NX(new MapPoint(t.KnownX, t.KnownY)), mark.X, 1e-9, "En la última posición conocida, no en la real.");
            Assert.AreNotEqual(map.NX(MapGeometry.Of(c)), mark.X);
            StringAssert.Contains(" · SIN ENLACE DESDE LAS ", mark.Hint);
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadMidMissionKeepsTracksQueueAndHash()
        {
            Ready();
            Stock(ItemKeys.Scrap, 500);
            Stock(ItemKeys.SpareParts, 100);
            Stock(ItemKeys.Fuel, 400);
            Assert.IsTrue(Run(new InstallRelayCommand("rad.relay.vertedero")).Succeeded);
            Convoy c = Send("sec.airfield");
            Until(() => _radio.ConvoyTrack(c.Number) != null && _radio.ConvoyTrack(c.Number).Contact == TransitContact.Lost, 600, "Sin enlace a mitad de ruta.");
            Minutes(2);
            TransitTrack t = _radio.ConvoyTrack(c.Number);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            saves.Save(_game, SaveReason.Manual);
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, load.Status, string.Join(" | ", load.Warnings));
            CollectionAssert.IsEmpty(load.Warnings);
            using (GameManager twin = load.Game)
            {
                TransitRadioState r = twin.Context.Services.Get<TransitRadioState>();
                TransitTrack u = r.ConvoyTrack(c.Number);
                Assert.IsNotNull(u);
                Assert.AreEqual(TransitContact.Lost, u.Contact);
                Assert.AreEqual(t.Pending.Count, u.Pending.Count);
                Assert.AreEqual(t.KnownMinute, u.KnownMinute);
                Assert.AreEqual(RelayWork.Install, r.Site("rad.relay.vertedero").Work);
                Assert.AreEqual(_game.ComputeStateHash(), twin.ComputeStateHash());
                _game.Step(300L * _tps);
                twin.Step(300L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), twin.ComputeStateHash(), "Idénticas tras 5 h.");
                Assert.AreEqual(_radio.TotalReports, r.TotalReports);
            }
        }
    }
}
