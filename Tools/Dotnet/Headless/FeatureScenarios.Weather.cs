using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;
using Retaguardia.Simulation.Weather;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int WxDays = 7;

        private const int WxSwapMinute = 2 * 1440 + 13 * 60 + 41;

        private const int WxDispatchMinutes = 40;

        /// <summary>
        /// 0.0.81: siete jornadas con tiempo cambiante y la red de rutas en servicio, despachando convoyes de combustible
        /// por turno. Cada cambio debe traer lo previsto a la hora prevista, cada estado debe durar lo que manda su catálogo
        /// y empezar en una fase permitida, cada estado serio debe ir precedido de su aviso en la hora anterior, los efectos
        /// del minuto deben regir ya en la red, el puente aéreo y el perímetro, y los despegues deben suspenderse
        /// exactamente con el temporal. El tráfico de cada ruta debe ser el recuento real de convoyes en marcha y su marcha
        /// debe caer solo por encima de su capacidad. El plano debe mostrar el tiempo y colorear por clima lo que dicta el
        /// catálogo. La gemela se guarda y se carga a mitad de campaña; una partida con el tiempo fijo no cambia nunca y una
        /// partida sin sección meteorológica guardada (anterior a la 0.0.81) la abre en su primer ciclo.
        /// </summary>
        private static void MapWeather(Report report, ulong seed)
        {
            GameConfig Dynamic()
            {
                GameConfig c = Program.Config(seed);
                c.DynamicWeather = true;
                return c;
            }

            GameManager game = Program.CreateGameUnstarted(Dynamic());
            GameManager twin = Program.CreateGameUnstarted(Dynamic());
            game.Start();
            twin.Start();
            game.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
            twin.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
            int tps = game.Config.TicksPerSecond;
            WeatherState wx = game.Context.Services.Get<WeatherState>();
            RouteNetworkState network = game.Context.Services.Get<RouteNetworkState>();
            ConvoyState convoys = game.Context.Services.Get<ConvoyState>();
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            long origin = game.CurrentTime.TotalSeconds / 60;
            var model = new LogisticsMapModel();
            model.SetRouteShade(MapRouteShade.Weather);

            int forecastFaults = 0, changes = 0, effectFaults = 0, groundFaults = 0, groundedMinutes = 0, trafficFaults = 0, speedFaults = 0;
            int modelChecks = 0, modelFaults = 0, warningFaults = 0, severeStarts = 0, dispatches = 0, refused = 0, peakTraffic = 0;
            double peakLoad = 0;
            string peakEdge = "—";
            long lastWarning = long.MinValue;
            int swapWarnings = -1;
            bool swapHash = false;
            int turn = 0;
            var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
            int reportsSeen = 0, warningsSeen = 0, reportFaults = 0;

            for (int minute = 1; minute <= WxDays * 1440; minute++)
            {
                WeatherDefinition expectNext = wx.Next;
                long expectAt = wx.Until;
                int warningsBefore = wx.Warnings;
                int reportsBefore = wx.Reports;
                int before = wx.Changes;
                bool started = wx.Started;

                if (minute % WxDispatchMinutes == 0 && minute > 60)
                {
                    SectorDefinition target = catalog.Sectors[turn++ % catalog.Sectors.Count];
                    var a = WxConvoy(game, target);
                    var b = WxConvoy(twin, target);
                    game.Enqueue(a);
                    twin.Enqueue(b);
                    game.Step(1);
                    twin.Step(1);
                    if (a.Result == ConvoyOrderResult.Done) dispatches++;
                    else
                    {
                        refused++;
                        string why = a.Result + ": " + a.Detail;
                        reasons[why] = reasons.TryGetValue(why, out int n) ? n + 1 : 1;
                    }
                    game.Step(tps - 1);
                    twin.Step(tps - 1);
                }
                else
                {
                    game.Step(tps);
                    twin.Step(tps);
                }

                long now = wx.Minute;
                if (wx.Warnings > warningsBefore)
                {
                    lastWarning = now;
                    warningsSeen += wx.Warnings - warningsBefore;
                }

                if (wx.Reports > reportsBefore)
                {
                    reportsSeen += wx.Reports - reportsBefore;
                    if (!wx.LastReport.StartsWith("PARTE METEOROLÓGICO: " + wx.Current.Name, StringComparison.Ordinal)) reportFaults++;
                }
                if (started && wx.Changes > before)
                {
                    changes++;
                    if (wx.Current != expectNext || wx.Since != expectAt || now != expectAt) forecastFaults++;
                    if (wx.Current.Severity >= WeatherState.WarningSeverity)
                    {
                        severeStarts++;
                        if (lastWarning < now - WeatherState.WarningMinutes || lastWarning >= now) warningFaults++;
                    }
                }

                // Efectos del minuto: la red, el puente aéreo y el perímetro leen ya el estado en curso.
                WeatherDefinition cur = wx.Current;
                double track = 1 + cur.Effect(StatKeys.TrackSpeed);
                double decay = 1 + cur.Effect(StatKeys.FortificationDecay);
                bool hasSource = game.Context.Modifiers.HasSource(WeatherState.Source);
                if (hasSource != (cur.Effects.Count > 0 || cur.Grounded)) effectFaults++;
                if (Math.Abs(network.TrackFactor - Math.Max(0.05, track)) > 1e-9) effectFaults++;
                if (Math.Abs(game.Context.Modifiers.Factor(StatKeys.FortificationDecay) - decay) > 1e-9) effectFaults++;
                if (Math.Abs(AirPlanner.ScatterFactor(game.Context) - (1 + cur.Effect(StatKeys.AirScatter))) > 1e-9) effectFaults++;
                if (AirPlanner.Grounded(game.Context) != cur.Grounded) groundFaults++;
                if (cur.Grounded) groundedMinutes++;

                // Tráfico: recuento real de convoyes en marcha y marcha solo por encima de la capacidad.
                foreach (RouteEdgeState e in network.Edges)
                {
                    int moving = 0;
                    foreach (Convoy c in convoys.Convoys)
                        if (c.Leg == e && c.Phase != ConvoyPhase.Loading && c.Phase != ConvoyPhase.Unloading) moving++;
                    if (moving != e.Traffic) trafficFaults++;
                    if (e.Traffic > peakTraffic || e.Load > peakLoad + 1e-12)
                    {
                        peakTraffic = Math.Max(peakTraffic, e.Traffic);
                        if (e.Load > peakLoad)
                        {
                            peakLoad = e.Load;
                            peakEdge = e.Definition.Name + " (" + RoadClasses.Label(e.Road) + ", " + e.Traffic + "/" + e.Capacity + ")";
                        }
                    }

                    double congestion = RoadClasses.CongestionFactor(e.Road, e.Traffic);
                    if (e.Traffic <= e.Capacity && Math.Abs(congestion - 1) > 1e-12) speedFaults++;
                    if (e.Traffic > e.Capacity && congestion >= 1) speedFaults++;
                }

                if (minute % 60 == 0)
                {
                    model.Refresh(game);
                    modelChecks++;
                    if (!model.HasWeather || model.WeatherName != cur.Name || !model.ClockText.EndsWith(" · " + cur.Name, StringComparison.Ordinal)) modelFaults++;
                    if (model.Grounded != cur.Grounded || model.WeatherVisual != cur.Visual) modelFaults++;
                    foreach (MapEdgeMark m in model.Edges)
                    {
                        double slow = LogisticsMapModel.WeatherSlowOf(cur, m.Track);
                        int level = LogisticsMapModel.WeatherLevelOf(slow, Math.Max(0, cur.Effect(StatKeys.LogisticsRisk)));
                        if (m.WeatherLevel != level || m.Shade != level) modelFaults++;
                    }

                    if (wx.HasForecast && !model.ForecastText.StartsWith("PREVISTO " + wx.Next.Name + " HACIA LAS " + WeatherState.Clock(wx.Until), StringComparison.Ordinal)) modelFaults++;
                }

                if (minute == WxSwapMinute)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), Program.Config(seed));
                    if (load.Status == LoadStatus.Loaded && load.Game != null)
                    {
                        swapWarnings = load.Warnings.Count;
                        swapHash = load.Game.ComputeStateHash() == twin.ComputeStateHash();
                        twin.Dispose();
                        twin = load.Game;
                    }
                }
            }

            WeatherState twinWx = twin.Context.Services.Get<WeatherState>();
            bool twinHash = twin.ComputeStateHash() == game.ComputeStateHash();
            bool twinWeather = twinWx.Current == wx.Current && twinWx.Changes == wx.Changes && twinWx.LastReport == wx.LastReport && twinWx.Dynamic;

            // Duraciones y comienzos sobre el historial completo de la campaña.
            int spellFaults = 0, onsetFaults = 0;
            var history = wx.History.Reverse().ToList();
            for (int i = 0; i < history.Count; i++)
            {
                WeatherSpell s = history[i];
                long min = (long)Math.Max(30, Math.Round(s.Definition.MinHours * 60)), max = (long)Math.Round(s.Definition.MaxHours * 60);
                if (s.Minutes < min || s.Minutes > max) spellFaults++;
                if (s.From > origin && !s.Definition.AllowsOnset(game.Context.Calendar.PhaseAt(new CampaignTime(s.From * 60)))) onsetFaults++;
                if (i > 0 && history[i - 1].To != s.From) spellFaults++;
            }

            int bulletins = reportsSeen, warnings = warningsSeen;
            Line(string.Format(CultureInfo.InvariantCulture, "TIEMPO EN {0} JORNADAS: {1} CAMBIOS ({7} FUERA DE PREVISIÓN) · {2} PARTES ({8} MAL ENCABEZADOS) · {3} AVISOS · {4} ESTADOS SERIOS · {5} MIN SIN DESPEGUES · AHORA {6}",
                WxDays, wx.Changes, bulletins, warnings, severeStarts, groundedMinutes, wx.Current.Name, forecastFaults, reportFaults));
            Line("  " + string.Join(" · ", catalog.Weather.All.Select(d => d.Abbreviation + " " + wx.SpellsOf(d) + "×" + (wx.MinutesIn(d) / 60.0).ToString("0", CultureInfo.InvariantCulture) + " H")));
            Line("  ÚLTIMO PARTE: " + wx.LastReport);
            report.Check("PREVISIÓN: cada cambio trae el estado previsto a la hora prevista y encadena el siguiente sin hueco",
                changes == wx.Changes && changes >= 10 && forecastFaults == 0 && bulletins == wx.Reports && bulletins == changes + 1 && reportFaults == 0);
            report.Check("DURACIONES Y FASES: cada estado dura lo que manda su catálogo y empieza en una fase del día permitida",
                history.Count > 0 && spellFaults == 0 && onsetFaults == 0);
            report.Check("AVISOS: cada estado serio va precedido de su aviso en la hora anterior",
                severeStarts > 0 && warningFaults == 0 && warnings == wx.Warnings);
            report.Check("EFECTOS: el estado en curso rige ya en el minuto en la red, el puente aéreo y el perímetro, y se retira con despejado",
                effectFaults == 0);
            report.Check("PUENTE AÉREO: los despegues se suspenden exactamente mientras dura el temporal",
                groundFaults == 0 && groundedMinutes > 0);

            Line(string.Format(CultureInfo.InvariantCulture, "TRÁFICO: {0} CONVOYES DESPACHADOS ({1} RECHAZADOS) · PICO {2} CONVOYES EN UNA RUTA · CARGA MÁXIMA {3:0.00} EN {4}",
                dispatches, refused, peakTraffic, peakLoad, peakEdge));
            foreach (var r in reasons) Line("  RECHAZO " + r.Key + " × " + r.Value);
            report.Check("TRÁFICO: cada ruta cuenta en cada minuto los convoyes en marcha por ella y solo pierde marcha por encima de su capacidad",
                dispatches > 0 && peakTraffic > 0 && trafficFaults == 0 && speedFaults == 0);

            // Saturación forzada sobre la partida guardada: siete convoyes en una carretera de cinco.
            string satDetail;
            bool satOk = SaturatedRouteSlows(game, out satDetail);
            Line("SATURACIÓN: " + satDetail);
            report.Check("SATURACIÓN: una ruta por encima de su capacidad marcha por la ley de congestión, el plano la marca SATURADA y el recuento del minuto la devuelve a su cifra real",
                satOk);

            Line(string.Format(CultureInfo.InvariantCulture, "PLANO: {0} LECTURAS CON COLOR POR CLIMA ({1} FALLOS) · {2}", modelChecks, modelFaults, model.WeatherText));
            report.Check("PLANO: muestra el tiempo en curso, la previsión y el color por clima que dicta el catálogo en cada ruta",
                modelChecks == WxDays * 24 && modelFaults == 0);

            Line(string.Format(CultureInfo.InvariantCulture, "GUARDADO: LA GEMELA SE CARGA EN {0} ({1} AVISOS, HUELLA {2}) · AL FINAL HUELLA {3}, TIEMPO {4}",
                new CampaignTimeText(origin + WxSwapMinute), swapWarnings, swapHash ? "IGUAL" : "DISTINTA", twinHash ? "IGUAL" : "DISTINTA", twinWeather ? "IDÉNTICO" : "DISTINTO"));
            report.Check("GUARDADO: la gemela cargada con la configuración de tiempo fijo conserva el tiempo cambiante de su partida y termina igual",
                swapWarnings == 0 && swapHash && twinHash && twinWeather);

            // Tiempo fijo y partida anterior.
            string fixedDetail, oldDetail;
            bool fixedOk = FixedWeatherNeverChanges(seed, out fixedDetail);
            Line("TIEMPO FIJO: " + fixedDetail);
            report.Check("TIEMPO FIJO: sin tiempo cambiante rige despejado en silencio, sin partes, sin efectos y sin previsión",
                fixedOk);
            bool oldOk = OldSaveOpensTheWeather(game, out oldDetail);
            Line("PARTIDA SIN SECCIÓN METEOROLÓGICA: " + oldDetail);
            report.Check("PARTIDA ANTERIOR: sin sección meteorológica guardada, carga con su único aviso de estado inicial y abre el tiempo en su primer ciclo",
                oldOk);
            twin.Dispose();
            game.Dispose();
        }

        /// <summary>Convoy de un vehículo de carga listo con una caja de munición de la base; sin vehículo, orden vacía.</summary>
        private static DispatchConvoyCommand WxConvoy(GameManager g, SectorDefinition target)
        {
            FleetState fleet = g.Context.Services.Get<FleetState>();
            FleetUnit ready = fleet.Units.FirstOrDefault(u => u.Ready && !u.Stationed && !u.Definition.Airborne && ConvoyPlanner.CarriesPacked(u.Definition));
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            string item = "box.556";
            foreach (string key in new[] { "box.556", "box.9mm", "box.762" })
            {
                if (eco.Base.Get(eco.Catalog.Require(key)) < 1) continue;
                item = key;
                break;
            }

            return new DispatchConvoyCommand(target.Id, new[] { ready != null ? ready.Serial : 0 }, new[] { (item, 1.0) });
        }

        private static int CountLogged(GameManager game, string fragment)
        {
            int n = 0;
            for (int i = 0; i < game.Log.Count; i++)
            {
                string m = game.Log[i].Message;
                if (m != null && m.StartsWith(fragment, StringComparison.Ordinal)) n++;
            }

            return n;
        }

        private static bool SaturatedRouteSlows(GameManager source, out string detail)
        {
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            saves.Save(source, SaveReason.Manual);
            LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), source.Config);
            if (load.Status != LoadStatus.Loaded || load.Game == null)
            {
                detail = "NO CARGA: " + load.Error;
                load.Game?.Dispose();
                return false;
            }

            using (GameManager g = load.Game)
            {
                RouteNetworkState network = g.Context.Services.Get<RouteNetworkState>();
                ConvoyState convoys = g.Context.Services.Get<ConvoyState>();
                RouteEdgeState edge = network.Edges.FirstOrDefault(e => e.Road == RoadClass.Road && e.Opened && convoys.Convoys.All(c => c.Leg != e))
                    ?? network.Edges.First(e => e.Opened && convoys.Convoys.All(c => c.Leg != e));
                double free = network.SpeedOn(edge, 60);
                int forced = edge.Capacity + 2;
                JsonObject o = network.CaptureState();
                foreach (JsonValue v in o.GetArray("edges").Items)
                    if (v.AsObject().GetString("id") == edge.Definition.Id) v.AsObject().Set("traffic", forced);
                network.RestoreState(JsonReader.ParseObject(JsonWriter.Write(o)), new RestoreContext(g.Context));
                double slowed = network.SpeedOn(edge, 60);
                double expect = 1 / (1 + RoadClasses.CongestionSlope * (forced / (double)edge.Capacity - 1));
                var model = new LogisticsMapModel();
                model.SetRouteShade(MapRouteShade.Load);
                model.Refresh(g);
                MapEdgeMark mark = model.Edges.First(m => m.Id == edge.Definition.Id);
                g.Step(g.Config.TicksPerSecond);
                int after = edge.Traffic;
                detail = string.Format(CultureInfo.InvariantCulture, "{0} ({1}) CON {2}/{3} CONVOYES: MARCHA ×{4:0.000} (LEY ×{5:0.000}) · PLANO {6}, NIVEL {7} · TRAS UN MINUTO {8} EN MARCHA",
                    edge.Definition.Name, RoadClasses.Label(edge.Road), forced, edge.Capacity, slowed / free, expect, LogisticsMapModel.LoadLabel(mark.LoadBand), mark.Shade, after);
                return Math.Abs(slowed / free - expect) < 1e-9 && mark.LoadBand == MapLoadBand.Saturated && mark.Shade == 2 && model.SaturatedRoutes >= 1
                    && after == convoys.Convoys.Count(c => c.Leg == edge && c.Phase != ConvoyPhase.Loading && c.Phase != ConvoyPhase.Unloading);
            }
        }

        private static bool FixedWeatherNeverChanges(ulong seed, out string detail)
        {
            using (GameManager g = Program.CreateGame(seed))
            {
                g.Start();
                g.Step(g.Config.TicksPerSecond * 3L * 1440);
                WeatherState s = g.Context.Services.Get<WeatherState>();
                int bulletins = CountLogged(g, "PARTE METEOROLÓGICO") + CountLogged(g, "AVISO METEOROLÓGICO");
                detail = string.Format(CultureInfo.InvariantCulture, "3 JORNADAS EN {0} · {1} CAMBIOS · {2} PARTES · PREVISIÓN {3} · EFECTOS {4}",
                    s.Current.Name, s.Changes, bulletins, s.HasForecast ? "SÍ" : "NO", g.Context.Modifiers.HasSource(WeatherState.Source) ? "SÍ" : "NO");
                return s.Started && !s.Dynamic && s.Current == s.Catalog.Initial && s.Changes == 0 && bulletins == 0 && !s.HasForecast
                    && !g.Context.Modifiers.HasSource(WeatherState.Source) && s.MinutesIn(s.Current) == 3 * 1440;
            }
        }

        private static bool OldSaveOpensTheWeather(GameManager game, out string detail)
        {
            var storage = new MemorySaveStorage();
            var saves = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false });
            saves.Save(game, SaveReason.Manual);
            storage.TryRead("save", out string text);
            JsonObject doc = JsonReader.ParseObject(text);
            JsonObject g = doc.GetObject("game");
            g.GetObject("participants").Remove(WeatherState.Key);
            doc.Set("checksum", SaveDocument.Checksum(g));
            storage.Overwrite("save", JsonWriter.Write(doc));
            GameConfig config = Program.Config(game.Config.Seed);
            config.DynamicWeather = true;
            LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), config);
            if (load.Status != LoadStatus.Loaded || load.Game == null)
            {
                detail = "NO CARGA: " + load.Error;
                load.Game?.Dispose();
                return false;
            }

            using (GameManager old = load.Game)
            {
                WeatherState s = old.Context.Services.Get<WeatherState>();
                bool unopened = !s.Started;
                old.Step(old.Config.TicksPerSecond);
                bool onlyNotice = load.Warnings.Count == 1 && load.Warnings[0].Contains("SIN DATOS GUARDADOS PARA " + WeatherState.Key);
                detail = string.Format(CultureInfo.InvariantCulture, "{0} AVISO ({1}) · SIN ABRIR AL CARGAR {2} · ABIERTO EN {3} CON {4} · PREVISIÓN HASTA LAS {5}",
                    load.Warnings.Count, load.Warnings.Count > 0 ? load.Warnings[0] : "—", unopened ? "SÍ" : "NO", s.Started ? WeatherState.Stamp(s.Since) : "—",
                    s.Current != null ? s.Current.Name : "—", s.HasForecast ? WeatherState.Clock(s.Until) : "—");
                return onlyNotice && unopened && s.Started && s.Current == s.Catalog.Initial && s.HasForecast && s.Dynamic;
            }
        }
    }
}
