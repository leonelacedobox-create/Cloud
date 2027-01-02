using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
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
            // 0.0.96: el plano compone la hora de la última señal y el alcance de cada estación. Dicen lo mismo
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
            StringAssert.Contains(". LLEGADA ", departure.Text);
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
            StringAssert.StartsWith("LLEGADA ", unit.EtaText);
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

        // ---------------------------------------------------------------- Textos compuestos (0.0.96)

        /// <summary>
        /// El panel de la red de tránsito (0.0.96) dice en cada paso lo mismo que un panel recién creado y que las
        /// concatenaciones de siempre, y lo que no cambia sigue siendo la misma cadena: oculto; sin unidades; repetidores sin
        /// instalar, sin material y con él, en instalación, en cola, en servicio, caídos, en reparación y con caídas; más y
        /// menos alcance; la cadencia; dos convoyes, en contacto, con señal débil, sin contacto con uno y con varios partes retenidos, con
        /// alarmas sin noticias, avisados de amenaza, con retraso y con una petición de posición; y el tráfico, entrante y
        /// saliente, prioritario, inmediato y diferido, que baja línea a línea; un alcance que cambia una diezmillonésima; los
        /// atajos que se abren; y otra partida cargada con los mismos números de parte y otro texto.
        /// </summary>
        [Test]
        public void ThePanelWritesAsBeforeAndKeepsWhatItSays()
        {
            var check = new RadioPanelCheck();
            check.Check(null, "sin partida");
            Grant(RouteNetworkState.Unlock);
            Minutes(1);
            check.Check(_game, "sin autorización");
            Grant(TransitRadioState.Unlock);
            Minutes(1);
            check.Check(_game, "sin unidades");
            Stock(ItemKeys.Scrap, 0);
            check.Check(_game, "sin material");
            Stock(ItemKeys.Scrap, 1000);
            Stock(ItemKeys.SpareParts, 200);
            Stock(ItemKeys.Fuel, 800);
            check.Check(_game, "con material");
            Modifier(StatKeys.RadioRange, ModifierKind.Percent, 0.2);
            Minutes(1);
            check.Check(_game, "más alcance");
            Modifier(StatKeys.RadioRange, ModifierKind.Percent, -0.1);
            Minutes(1);
            check.Check(_game, "menos alcance");
            _game.Context.Modifiers.ClearSource("test." + StatKeys.RadioRange);
            Minutes(1);
            check.Check(_game, "alcance nominal");
            Assert.AreEqual(TransitOrderResult.Done, Run(new InstallRelayCommand("rad.relay.salinas")).Result);
            Assert.AreEqual(TransitOrderResult.Done, Run(new InstallRelayCommand("rad.relay.vertedero")).Result);
            check.Check(_game, "instalación y cola");
            Assert.AreEqual(TransitOrderResult.Done, Run(new SetTransitCadenceCommand(15)).Result);
            check.Check(_game, "cadencia");

            Convoy air = Send("sec.airfield");
            Convoy hospital = Send("sec.central_hospital");
            RouteEdgeState bridge = _network.Edge("rt.hospital");
            bool blocked = false, warned = false, requested = false, one = false;
            for (int i = 0; i < 900; i++)
            {
                Minutes(1);
                TransitTrack a = _radio.ConvoyTrack(air.Number);
                if (!blocked && a != null && a.Contact == TransitContact.Lost && air.Leg != null)
                {
                    Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, air.Leg, 300, 1, 0.95));
                    blocked = true;
                }

                if (!one && a != null && a.Pending.Count >= 2)
                {
                    // La unidad sin contacto retiene varios partes a la vez; un guardado que conserva solo el primero da uno, y la
                    // partida vuelve luego a como estaba.
                    JsonObject saved = _radio.CaptureState();
                    JsonObject single = _radio.CaptureState();
                    JsonArray tracks = single.GetArray("tracks");
                    for (int k = 0; k < tracks.Count; k++)
                    {
                        JsonObject o = tracks[k].AsObject();
                        if (o.GetString("key", string.Empty) == a.Key) o.Set("pending", new JsonArray().Add(o.GetArray("pending")[0]));
                    }

                    _radio.RestoreState(single, null);
                    Assert.AreEqual(1, _radio.ConvoyTrack(air.Number).Pending.Count);
                    check.Check(_game, "un parte retenido");
                    _radio.RestoreState(saved, null);
                    Assert.AreEqual(a.Pending.Count, _radio.ConvoyTrack(air.Number).Pending.Count);
                    check.Check(_game, "partes retenidos otra vez");
                    one = true;
                }

                if (!warned && hospital.Leg == _network.Edge("rt.a3"))
                {
                    for (int k = 0; k < 6; k++) RouteIncidents.Sighting(_game.Context, _network, bridge, RouteNetworkState.SightingActivity);
                    warned = true;
                }

                TransitTrack n = _radio.ConvoyTrack(hospital.Number);
                if (!requested && warned && n != null && hospital.Phase == ConvoyPhase.Outbound)
                {
                    Assert.AreEqual(TransitOrderResult.Done, Run(new RequestPositionCommand(n.Key)).Result);
                    requested = true;
                    check.Check(_game, "petición en curso");
                }

                if (i % 3 == 0) check.Check(_game, "minuto " + i);
            }

            // Un repetidor cae con la actividad hostil sostenida en sus rutas y la sección lo repara.
            RadioSiteState salinas = _radio.Site("rad.relay.salinas");
            Assert.IsTrue(salinas.Operational, "Instalado.");
            for (int h = 0; h < 2000 && !salinas.Down; h++)
            {
                foreach (string id in new[] { "rt.airfield", "rt.salt_flats" })
                {
                    RouteEdgeState e = _network.Edge(id);
                    while (e.Activity < 0.9) RouteIncidents.Sighting(_game.Context, _network, e, RouteNetworkState.SightingActivity);
                }

                Minutes(60);
            }

            Assert.IsTrue(salinas.Down, "El repetidor cae.");
            check.Check(_game, "repetidor caído");
            Minutes(5);
            check.Check(_game, "en reparación");
            Until(() => salinas.Operational, 8 * 60, "Reparado.");
            check.Check(_game, "reparado");
            check.Check(null, "sin partida otra vez");
            check.Check(_game, "de vuelta");

            // Un alcance que cambia una diezmillonésima: se recalculan los huecos y el alcance de cada repetidor, que dicen lo
            // mismo y conservan su cadena.
            string gaps = check.Model.GapsText;
            Modifier(StatKeys.RadioRange, ModifierKind.Percent, 1e-7);
            Minutes(1);
            check.Check(_game, "alcance casi igual");
            Assert.AreSame(gaps, check.Model.GapsText);
            _game.Context.Modifiers.ClearSource("test." + StatKeys.RadioRange);
            Minutes(1);
            check.Check(_game, "alcance nominal otra vez");

            // Se abren los atajos (de un guardado de la red): cambian la cobertura que aporta cada repetidor y los huecos sin que
            // cambien el alcance ni los emplazamientos en servicio.
            List<RouteEdgeState> shortcuts = _network.Edges.Where(e => !e.Opened).ToList();
            Assert.Greater(shortcuts.Count, 0, "Hay atajos sin abrir.");
            JsonObject net = _network.CaptureState();
            JsonArray edges = net.GetArray("edges");
            for (int k = 0; k < edges.Count; k++) edges[k].AsObject().Set("opened", true);
            _network.RestoreState(net, null);
            Assert.IsTrue(shortcuts.All(e => e.Opened), "Atajos abiertos.");
            check.Check(_game, "atajos abiertos");
            Assert.AreNotEqual(gaps, check.Model.GapsText, "Los atajos tienen sus huecos.");

            // Otra partida cargada con los mismos números de parte y otro texto: una línea no se conserva solo por su número.
            JsonObject other = _radio.CaptureState();
            JsonArray traffic = other.GetArray("traffic");
            Assert.Greater(traffic.Count, 1, "Hay tráfico.");
            for (int k = 0; k < traffic.Count; k++)
            {
                JsonObject o = traffic[k].AsObject();
                o.Set("text", o.GetString("text", string.Empty) + " (OTRA PARTIDA)");
            }

            _radio.RestoreState(other, null);
            check.Check(_game, "otra partida con los mismos números");
            StringAssert.EndsWith(" (OTRA PARTIDA)", check.Model.Traffic[0].Text);

            var required = new[]
            {
                "oculto", "sin unidades", "una unidad", "varias unidades", "estado sin contacto", "estado sin noticias", "estado repetidor caído",
                "cola vacía", "cola de varios", "alcance +", "alcance −", "alcance nominal", "con huecos", "contacto", "contacto débil",
                "perdido desde", "retenido uno", "retenidos varios", "avisado", "último parte con texto", "en ruta", "con estado", "con destino", "eta", "eta con retraso",
                "petición en curso", "entrante", "saliente", "inmediato", "prioritario", "ordinario", "diferido", "sin instalar", "instalación en curso",
                "instalación en cola", "reparación en curso", "fuera de servicio", "en servicio", "con caídas", "aporta", "con el repetidor",
                "faltan", "instalable", "instalado", "en la cola de trabajos", "forma nueva", "misma forma",
            };
            CollectionAssert.IsSubsetOf(required, check.Seen, string.Join(", ", check.Seen.OrderBy(x => x)));
            Assert.Greater(check.Checks, 250);
            Assert.Greater(check.Kept, check.Changed, "Lo que dice lo mismo se conserva: " + check.Kept + " conservados, " + check.Changed + " cambiados.");
            Assert.Greater(check.Shifted, 20, "Las líneas de tráfico que bajan conservan su cadena.");
        }

        /// <summary>
        /// Las versiones compuestas de la red de tránsito (0.0.96) dicen lo mismo que las de cadena, también detrás de otro
        /// texto: el porcentaje en sus límites y fuera de [0, 1], y cada línea de tráfico, cursada o en cola, entrante y
        /// saliente, de cada precedencia y diferida; y rechazan un búfer nulo.
        /// </summary>
        [Test]
        public void TheComposedRadioTextsSayWhatTheStringsSay()
        {
            var t = new TextComposer(4);
            foreach (double v in new[] { -1, -0.0, 0, 1e-12, 0.004, 0.005, 0.0049999, 0.0050001, 0.015, 0.125, 0.2, 0.345, 0.355, 0.5, 0.994, 0.995, 0.9949999, 1, 1.0000001, 2, double.NaN })
            {
                string at = " (" + v.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ")";
                Assert.AreEqual(TransitRadio.Percent(v), TransitRadio.AddPercent(t.Begin(), v).ToString(), "porcentaje" + at);
                Assert.AreEqual("› " + TransitRadio.Percent(v), TransitRadio.AddPercent(t.Begin().Add("› "), v).ToString(), "porcentaje" + at);
            }

            Ready();
            Assert.AreEqual(TransitOrderResult.Done, Run(new SetTransitCadenceCommand(15)).Result);
            Convoy air = Send("sec.airfield");
            Convoy hospital = Send("sec.central_hospital");
            RouteEdgeState bridge = _network.Edge("rt.hospital");
            bool warned = false, blocked = false;
            int lines = 0;
            var kinds = new HashSet<string>();
            for (int i = 0; i < 600; i++)
            {
                Minutes(1);
                if (!warned && hospital.Leg == _network.Edge("rt.a3"))
                {
                    for (int k = 0; k < 6; k++) RouteIncidents.Sighting(_game.Context, _network, bridge, RouteNetworkState.SightingActivity);
                    warned = true;
                }

                TransitTrack a = _radio.ConvoyTrack(air.Number);
                if (!blocked && a != null && a.Contact == TransitContact.Lost && air.Leg != null)
                {
                    // Detenido dentro del hueco: sus partes se difieren hasta que recupera el enlace.
                    Assert.IsTrue(RouteIncidents.Block(_game.Context, _network, air.Leg, 120, 1, 0.95));
                    blocked = true;
                }

                if (i % 20 == 0 && a != null) Run(new RequestPositionCommand(a.Key));
                foreach (TransitMessage m in _radio.Traffic.Concat(_radio.Queue))
                {
                    Assert.AreEqual(TransitRadioModel.TrafficLine(_game.Context, m), TransitRadioModel.AddTrafficLine(t.Begin(), _game.Context, m).ToString(), "línea " + m.Number);
                    Assert.AreEqual("› " + TransitRadioModel.TrafficLine(_game.Context, m), TransitRadioModel.AddTrafficLine(t.Begin().Add("› "), _game.Context, m).ToString());
                    kinds.Add(m.Outbound ? "saliente" : "entrante");
                    kinds.Add("precedencia " + m.Precedence);
                    if (m.Deferred) kinds.Add("diferida");
                    if (m.Delivered < 0) kinds.Add("en cola");
                    lines++;
                }
            }

            CollectionAssert.IsSubsetOf(new[] { "saliente", "entrante", "precedencia Routine", "precedencia Priority", "precedencia Immediate", "diferida", "en cola" }, kinds,
                string.Join(", ", kinds));
            Assert.Greater(lines, 1000);
            Assert.Throws<ArgumentNullException>(() => TransitRadio.AddPercent(null, 1));
            Assert.Throws<ArgumentNullException>(() => TransitRadioModel.AddTrafficLine(null, _game.Context, _radio.Traffic[0]));
        }

        /// <summary>
        /// 0.0.96: con la puerta abierta y lo que dice sin cambiar (una actividad enemiga ínfima en cada refresco), el panel de
        /// la red de tránsito recompone sin asignar memoria, sin recalcular la cobertura ni los huecos, y cada texto sigue
        /// siendo la misma cadena: sin unidades, con repetidores en instalación, y con convoyes, tráfico, un repetidor en
        /// servicio, más alcance y material que falta.
        /// </summary>
        [Test]
        public void ThePanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            var model = new TransitRadioModel();
            void HoldsStill(string where)
            {
                model.Refresh(_game);
                model.Refresh(_game);
                Dictionary<string, string> before = PanelTexts.Of(model, 6);
                int compositions = model.Compositions, revision = model.StructureRevision;
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    _network.RaiseActivity(_network.Edges[0], 1e-12);
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    model.Refresh(_game);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Assert.AreEqual(compositions + 200, model.Compositions, where + ": recompone en cada refresco.");
                Assert.AreEqual(revision, model.StructureRevision, where);
                Dictionary<string, string> now = PanelTexts.Of(model, 6);
                foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], where + " · " + text.Key);
                Assert.Less(bytes, 64, where + ": sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            }

            Ready();
            Stock(ItemKeys.Scrap, 1000);
            Stock(ItemKeys.SpareParts, 200);
            Stock(ItemKeys.Fuel, 800);
            HoldsStill("sin unidades");
            Assert.AreEqual(TransitOrderResult.Done, Run(new InstallRelayCommand("rad.relay.salinas")).Result);
            Assert.AreEqual(TransitOrderResult.Done, Run(new InstallRelayCommand("rad.relay.vertedero")).Result);
            HoldsStill("repetidores en instalación");
            Convoy air = Send("sec.airfield");
            Send("sec.central_hospital");
            Until(() => air.Phase == ConvoyPhase.Outbound, 120, "Sale.");
            Minutes(20);
            HoldsStill("con convoyes y tráfico");
            Until(() => _radio.Site("rad.relay.salinas").Operational, 12 * 60, "Instalado.");
            Modifier(StatKeys.RadioRange, ModifierKind.Percent, 0.2);
            Stock(ItemKeys.SpareParts, 0);
            Minutes(1);
            HoldsStill("con un repetidor en servicio, más alcance y material que falta");
            Assert.Greater(model.Traffic.Count, 3);
            Assert.IsTrue(model.Relays.Any(r => r.InstallBlock.StartsWith("FALTAN ", StringComparison.Ordinal)));
        }
    }

    /// <summary>
    /// 0.0.96: refresca un panel de la red de tránsito y lo compara con uno recién creado y con lo que escribía antes de
    /// componer en el búfer; lo que dice lo mismo que en el refresco anterior tiene que ser la misma cadena.
    /// </summary>
    internal sealed class RadioPanelCheck
    {
        private Dictionary<string, string> _last;
        private string _lastShape;
        private int _lastRevision;
        private readonly Dictionary<int, string> _lines = new Dictionary<int, string>();
        public int Checks;
        public int Kept;
        public int Changed;
        public int Shifted;
        public readonly HashSet<string> Seen = new HashSet<string>();

        public TransitRadioModel Model { get; } = new TransitRadioModel();

        public void Check(GameManager game, string where)
        {
            Model.Refresh(game);
            var fresh = new TransitRadioModel();
            fresh.Refresh(game);
            Assert.AreEqual(fresh.Visible, Model.Visible, where);
            if (!Model.Visible)
            {
                Seen.Add("oculto");
                _last = null;
                return;
            }

            Dictionary<string, string> now = PanelTexts.Of(Model, 6);
            PanelTexts.AreEqual(PanelTexts.Of(fresh, 6), now, where + " (recién creado) ");
            AsBefore(game, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);

            // Una línea de tráfico que baja de fila sigue siendo la misma cadena.
            for (int i = 0; i < Model.Traffic.Count; i++)
            {
                TransitTrafficRow row = Model.Traffic[i];
                string was;
                if (_lines.TryGetValue(row.Number, out was) && was == row.Text)
                {
                    Assert.AreSame(was, row.Text, where + " · línea " + row.Number);
                    if (_last != null && _last.TryGetValue(".Traffic[" + i + "].Text", out string at) && !ReferenceEquals(at, row.Text)) Shifted++;
                }
            }

            _lines.Clear();
            for (int i = 0; i < Model.Traffic.Count; i++) _lines[Model.Traffic[i].Number] = Model.Traffic[i].Text;
            _last = now;
            Checks++;
        }

        private static void Eq(string old, string now, string where) => Assert.AreEqual(old, now, where);

        private static string Minutes(double minutes) => Math.Round(Math.Max(0, minutes)).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " MIN";

        /// <summary>Los textos de la red de tránsito como los concatenaba la 0.0.96 antes de componerlos en el búfer.</summary>
        private void AsBefore(GameManager game, string where)
        {
            SimulationContext context = game.Context;
            TransitRadioState state = context.Services.Get<TransitRadioState>();
            RouteNetworkState network = context.Services.Get<RouteNetworkState>();
            TransitRadioModel m = Model;
            long now = state.Minute;
            int contact = 0, weak = 0, lost = 0;
            for (int i = 0; i < state.Tracks.Count; i++)
            {
                switch (state.Tracks[i].Contact)
                {
                    case TransitContact.Contact: contact++; break;
                    case TransitContact.Weak: weak++; break;
                    default: lost++; break;
                }
            }

            int noNews = state.NoNewsCount;
            int down = state.RelaysDown;
            var sb = new StringBuilder("RED DE TRÁNSITO: ");
            if (state.Tracks.Count == 0) sb.Append("SIN UNIDADES EN RUTA");
            else
            {
                sb.Append(state.Tracks.Count).Append(state.Tracks.Count == 1 ? " UNIDAD EN RUTA" : " UNIDADES EN RUTA").Append(" · EN CONTACTO ").Append(contact);
                if (weak > 0) sb.Append(" · SEÑAL DÉBIL ").Append(weak);
                if (lost > 0) sb.Append(" · SIN CONTACTO ").Append(lost);
            }

            if (noNews > 0) sb.Append(" · ").Append(noNews).Append(noNews == 1 ? " SIN NOTICIAS" : " SIN NOTICIAS");
            if (down > 0) sb.Append(" · ").Append(down).Append(down == 1 ? " REPETIDOR CAÍDO" : " REPETIDORES CAÍDOS");
            Eq(sb.ToString(), m.StatusText, where + " · estado");
            Seen.Add(state.Tracks.Count == 0 ? "sin unidades" : state.Tracks.Count == 1 ? "una unidad" : "varias unidades");
            if (lost > 0) Seen.Add("estado sin contacto");
            if (weak > 0) Seen.Add("estado señal débil");
            if (noNews > 0) Seen.Add("estado sin noticias");
            if (down > 0) Seen.Add("estado repetidor caído");
            Assert.AreEqual(noNews > 0 || down > 0, m.Alert, where);

            int operators = TransitRadio.Operators(context);
            int sites = state.Sites.Count;
            int relays = 0;
            for (int i = 0; i < sites; i++) if (state.Sites[i].Definition.Relay) relays++;
            int installable = sites - relays + state.RelaysInstalled;
            Eq("OPERADORES " + operators + " · COLA " + state.Queue.Count + (state.Queue.Count == 1 ? " PARTE (" : " PARTES (") + Minutes(state.QueuedAirtime)
               + " DE EMISIÓN) · LATENCIA MEDIA " + state.MeanLatency.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MIN · " + state.OperationalSites + " DE "
               + installable + " EMPLAZAMIENTOS OPERATIVOS · SECCIONES DE TRANSMISIONES " + TransitRadio.Crews(context), m.NetText, where + " · red");
            Seen.Add(state.Queue.Count == 0 ? "cola vacía" : state.Queue.Count == 1 ? "cola de uno" : "cola de varios");

            double range = TransitRadio.RangeFactor(context);
            Eq("COBERTURA DE LA RED " + TransitRadio.Percent(state.Coverage)
               + (Math.Abs(range - 1) > 1e-9 ? " · ALCANCE " + (range > 1 ? "+" : "−") + TransitRadio.Percent(Math.Abs(range - 1)) : string.Empty)
               + " · " + state.RelaysInstalled + " DE " + relays + " REPETIDORES INSTALADOS", m.CoverageText, where + " · cobertura");
            Seen.Add(Math.Abs(range - 1) <= 1e-9 ? "alcance nominal" : range > 1 ? "alcance +" : "alcance −");
            string gaps = TransitRadio.GapsText(TransitRadio.Gaps(network, state.Sites, range), 4);
            Eq(gaps, m.GapsText, where + " · huecos");
            Seen.Add(gaps.Length > 0 ? "con huecos" : "sin huecos");
            Assert.AreEqual(state.Cadence, m.Cadence, where);
            Eq("PARTE DE POSICIÓN CADA " + state.Cadence + " MIN", m.CadenceText, where + " · cadencia");
            Eq("AVISO DE AMENAZA: LA UNIDAD AVISADA REDUCE UN " + TransitRadio.Percent(state.WarningReduction) + " LA PROBABILIDAD DE CONTACTO EN LA RUTA AVISADA", m.WarningText, where + " · aviso");
            Eq("EN CAMPAÑA: " + state.TotalReports + " PARTES · " + state.TotalDeferred + " DIFERIDOS · " + state.TotalWarnings
               + (state.TotalWarnings == 1 ? " AVISO DE AMENAZA · " : " AVISOS DE AMENAZA · ") + state.TotalNoNews + (state.TotalNoNews == 1 ? " ALARMA SIN NOTICIAS · " : " ALARMAS SIN NOTICIAS · ")
               + state.TotalRequests + (state.TotalRequests == 1 ? " PETICIÓN DE POSICIÓN · " : " PETICIONES DE POSICIÓN · ") + state.TotalDropped + " DESCARTADOS POR SATURACIÓN · "
               + state.TotalOutages + (state.TotalOutages == 1 ? " CAÍDA DE REPETIDOR" : " CAÍDAS DE REPETIDOR"), m.SummaryText, where + " · resumen");

            Assert.AreEqual(state.Tracks.Count, m.Units.Count, where);
            for (int i = 0; i < state.Tracks.Count; i++) Unit(context, state, network, now, state.Tracks[i], m.Units[i], where + " · " + state.Tracks[i].Key);

            int n = Math.Min(TransitRadioModel.TrafficLines, state.Traffic.Count);
            Assert.AreEqual(n, m.Traffic.Count, where);
            for (int i = 0; i < n; i++)
            {
                TransitMessage msg = state.Traffic[state.Traffic.Count - 1 - i];
                Eq(TrafficLineAsBefore(context, msg), m.Traffic[i].Text, where + " · tráfico " + i);
                Assert.AreEqual(msg.Number, m.Traffic[i].Number, where);
                Seen.Add(msg.Outbound ? "saliente" : "entrante");
                Seen.Add(msg.Precedence >= Precedence.Immediate ? "inmediato" : msg.Precedence == Precedence.Priority ? "prioritario" : "ordinario");
                if (msg.Deferred) Seen.Add("diferido");
            }

            Relays(context, state, network, range, where);

            var shape = new StringBuilder();
            for (int i = 0; i < state.Tracks.Count; i++) shape.Append(state.Tracks[i].Key).Append(',');
            shape.Append('|').Append(Math.Min(TransitRadioModel.TrafficLines, state.Traffic.Count)).Append('|').Append(state.Sites.Count);
            string s = shape.ToString();
            if (_lastShape != null)
            {
                Assert.AreEqual(s == _lastShape ? _lastRevision : _lastRevision + 1, m.StructureRevision, where + " · forma " + s);
                Seen.Add(s == _lastShape ? "misma forma" : "forma nueva");
            }

            _lastShape = s;
            _lastRevision = m.StructureRevision;
        }

        private static string TrafficLineAsBefore(SimulationContext context, TransitMessage m)
        {
            var sb = new StringBuilder(TransitRadio.Clock(context, m.Delivered >= 0 ? m.Delivered : m.Created)).Append(m.Outbound ? " → " : " ← ").Append(m.Unit)
                .Append(" · ").Append(TransitReportKinds.Label(m.Kind));
            if (m.Precedence >= Precedence.Immediate) sb.Append(" (INMEDIATO)");
            else if (m.Precedence == Precedence.Priority) sb.Append(" (PRIORITARIO)");
            sb.Append(": ").Append(m.Text);
            if (m.Deferred) sb.Append(" [REDACTADO A LAS ").Append(TransitRadio.Clock(context, m.Created)).Append(']');
            return sb.ToString();
        }

        private void Unit(SimulationContext context, TransitRadioState state, RouteNetworkState network, long now, TransitTrack t, TransitUnitRow row, string where)
        {
            long age = t.KnownMinute >= 0 ? Math.Max(0, now - t.KnownMinute) : 0;
            Assert.AreEqual(age, row.Age, where);
            string text;
            if (t.Contact == TransitContact.Lost)
            {
                long since = t.LostSince >= 0 ? now - t.LostSince : 0;
                text = "SIN CONTACTO" + (t.LostSince >= 0 ? " DESDE LAS " + TransitRadio.Clock(context, t.LostSince) + " (" + since + " MIN)" : string.Empty)
                    + (t.Pending.Count > 0 ? " · " + t.Pending.Count + (t.Pending.Count == 1 ? " PARTE RETENIDO" : " PARTES RETENIDOS") : string.Empty);
                if (t.LostSince >= 0) Seen.Add("perdido desde");
                if (t.Pending.Count > 0) Seen.Add(t.Pending.Count == 1 ? "retenido uno" : "retenidos varios");
            }
            else
            {
                text = TransitContacts.Label(t.Contact) + " · SEÑAL " + TransitRadio.Percent(t.Signal) + (t.Warned.Count > 0 ? " · AVISADO DE AMENAZA EN RUTA" : string.Empty);
                Seen.Add(t.Contact == TransitContact.Weak ? "contacto débil" : "contacto");
                if (t.Warned.Count > 0) Seen.Add("avisado");
            }

            Eq(text, row.ContactText, where + " · contacto");
            Eq(t.KnownMinute >= 0
                ? "ÚLTIMO PARTE " + TransitRadio.Clock(context, t.KnownMinute) + " (HACE " + age + " MIN)" + (t.KnownText.Length > 0 ? ": " + t.KnownText : string.Empty)
                : "SIN PARTES", row.LastText, where + " · último parte");
            Seen.Add(t.KnownMinute < 0 ? "sin partes" : t.KnownText.Length > 0 ? "último parte con texto" : "último parte sin texto");
            string at;
            if (!t.KnownPosition)
            {
                at = "DESCONOCIDA";
                Seen.Add("posición desconocida");
            }
            else
            {
                RouteEdgeState e = t.KnownRoute.Length > 0 ? network.Edge(t.KnownRoute) : null;
                at = e != null ? e.Definition.Name : "EN " + TransitRadio.NearestNode(state.Catalog, new Logistics.Map.MapPoint(t.KnownX, t.KnownY));
                Seen.Add(e != null ? "en ruta" : "en un nodo");
            }

            Eq("POSICIÓN CONOCIDA: " + at + (t.KnownStatus.Length > 0 ? " (" + t.KnownStatus + ")" : string.Empty) + (t.Destination.Length > 0 ? " · DESTINO " + t.Destination : string.Empty),
                row.KnownText, where + " · posición");
            if (t.KnownStatus.Length > 0) Seen.Add("con estado");
            if (t.Destination.Length > 0) Seen.Add("con destino");
            long late = t.EtaReported >= 0 && t.EtaPlanned >= 0 ? t.EtaReported - t.EtaPlanned : 0;
            Assert.AreEqual(late >= TransitRadioState.DelayMinutes, row.Delayed, where);
            Eq(t.KnownEta >= 0 ? "LLEGADA " + TransitRadio.Clock(context, t.KnownEta) + (late > 0 ? " · +" + late + " MIN SOBRE LO PREVISTO" : string.Empty) : string.Empty, row.EtaText, where + " · eta");
            if (t.KnownEta >= 0) Seen.Add(late > 0 ? "eta con retraso" : "eta");
            Eq(t.Requested ? "PETICIÓN EN CURSO" : string.Empty, row.RequestBlock, where + " · petición");
            Assert.AreEqual(!t.Requested, row.CanRequest, where);
            if (t.Requested) Seen.Add("petición en curso");
        }

        private void Relays(SimulationContext context, TransitRadioState state, RouteNetworkState network, double range, string where)
        {
            EconomyState economy;
            context.Services.TryGet(out economy);
            IUnlockQuery unlocks;
            context.Services.TryGet(out unlocks);
            double current = TransitRadio.NetworkCoverage(network, state.Sites, range);
            int k = 0;
            for (int i = 0; i < state.Sites.Count; i++)
            {
                RadioSiteState s = state.Sites[i];
                if (!s.Definition.Relay) continue;
                TransitRelayRow row = Model.Relays[k++];
                string at = where + " · " + s.Definition.Id;
                Assert.AreEqual(s.Definition.Id, row.Id, at);
                string work = s.Work == RelayWork.Install ? "INSTALACIÓN" : "REPARACIÓN";
                string text;
                if (s.Work != RelayWork.None)
                {
                    bool first = true;
                    for (int j = 0; j < state.Sites.Count; j++)
                    {
                        RadioSiteState o = state.Sites[j];
                        if (o != s && o.Work != RelayWork.None && o.Queue < s.Queue) first = false;
                    }

                    text = (s.Queue > 0 && !first ? work + " EN COLA" : work + " EN CURSO") + " · RESTAN " + RouteNetworkSystem.Hours(Math.Max(0, s.WorkLeft) * 60)
                        + (s.Down ? " · FUERA DE SERVICIO" : string.Empty);
                    Seen.Add(work == "INSTALACIÓN" ? (s.Queue > 0 && !first ? "instalación en cola" : "instalación en curso") : "reparación en curso");
                    if (s.Down) Seen.Add("fuera de servicio");
                }
                else if (s.Installed)
                {
                    text = "EN SERVICIO" + (s.Outages > 0 ? " · " + s.Outages + (s.Outages == 1 ? " CAÍDA" : " CAÍDAS") : string.Empty);
                    Seen.Add("en servicio");
                    if (s.Outages > 0) Seen.Add("con caídas");
                }
                else
                {
                    text = "SIN INSTALAR";
                    Seen.Add("sin instalar");
                }

                Eq(text, row.StateText, at + " · estado");
                List<RouteEdgeState> covered = TransitRadio.Covered(network, s.Definition, range);
                var names = new StringBuilder();
                for (int j = 0; j < covered.Count && j < 3; j++)
                {
                    if (j > 0) names.Append(", ");
                    names.Append(covered[j].Definition.Name);
                }

                if (covered.Count > 3) names.Append(" Y ").Append(covered.Count - 3).Append(covered.Count - 3 == 1 ? " RUTA MÁS" : " RUTAS MÁS");
                Eq("ALCANCE " + TransitRadio.Km(TransitRadio.Range(s.Definition, range, null)) + " KM" + (names.Length > 0 ? " · CUBRE " + names : string.Empty), row.RangeText, at + " · alcance");
                Eq(economy != null ? s.Definition.Cost.Describe(economy.Catalog) : string.Empty, row.CostText, at + " · coste");
                double with, gain;
                if (s.Operational)
                {
                    with = current;
                    gain = Math.Max(0, current - TransitRadio.CoverageWithout(network, state.Sites, range, s));
                }
                else
                {
                    with = TransitRadio.CoverageWith(network, state.Sites, range, s);
                    gain = Math.Max(0, with - current);
                }

                Assert.AreEqual(BitConverter.DoubleToInt64Bits(gain), BitConverter.DoubleToInt64Bits(row.Gain), at);
                Eq((s.Operational ? "COBERTURA QUE APORTA +" + TransitRadio.Percent(gain) : "COBERTURA CON EL REPETIDOR " + TransitRadio.Percent(with) + " (+" + TransitRadio.Percent(gain) + ")")
                   + " · INSTALACIÓN " + RouteNetworkSystem.Hours(s.Definition.InstallHours * 60) + " · REPARACIÓN " + RouteNetworkSystem.Hours(s.Definition.RepairHours * 60),
                    row.GainText, at + " · ganancia");
                Seen.Add(s.Operational ? "aporta" : "con el repetidor");

                string block = string.Empty;
                if (s.Installed) block = "INSTALADO";
                else if (s.Work != RelayWork.None) block = "EN LA COLA DE TRABAJOS";
                else if (s.Definition.Unlock.Length > 0 && (unlocks == null || !unlocks.IsUnlocked(s.Definition.Unlock))) block = "EXIGE AUTORIZACIÓN";
                else if (economy == null) block = "SIN ECONOMÍA";
                else if (!economy.Base.CanAfford(s.Definition.Cost)) block = "FALTAN " + BuildDepotCommand.Missing(economy, s.Definition.Cost);
                Eq(block, row.InstallBlock, at + " · bloqueo");
                Assert.AreEqual(block.Length == 0, row.CanInstall, at);
                Seen.Add(block.Length == 0 ? "instalable" : block.StartsWith("FALTAN ", StringComparison.Ordinal) ? "faltan" : block == "INSTALADO" ? "instalado" : block == "EN LA COLA DE TRABAJOS" ? "en la cola de trabajos" : block);
            }

            Assert.AreEqual(k, Model.Relays.Count, where);
        }
    }
}
