using System;
using System.Collections.Generic;
using System.Linq;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Costing;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const string CaliberSector = "sec.rail_depot";
        private const string CaliberPerimeter = "per.rail_depot";
        private const int CaliberTrialDays = 6;
        private const int CaliberSeeds = 3;
        private const int CaliberFrom = 120;
        private const double CaliberMassThreat = 0.5;

        /// <summary>Margen del ensayo de campo frente al mejor de la clase para dar por confirmado el empleo tasado.</summary>
        private const double CaliberFieldMargin = 0.9;

        /// <summary>Ensayo de campo de un arma frente a una clase de contacto.</summary>
        private sealed class CaliberTrial
        {
            public EngagementClass Class;
            public string Squad;
            public double Wear;
            public int Casualties;
            public int Contacts;
            public long Infected;
            public double Minutes;
            public long Rounds;
            public double MinIntegrity = 1;
            public bool Posted;
            public int ShortMinutes;
            public double[] ApproachWear = new double[8];
            public int[] ApproachContacts = new int[8];
            public int Approaches;
            public int Minutes0;
            public string[] Panel = new string[0];
            public bool PanelSound;

            /// <summary>
            /// Desgaste que ahorra frente a <paramref name="none"/>: un arma de acceso, en su acceso y por contacto (no
            /// cambia los contactos); el mortero, en todo el sector, porque además dispersa y diezma los grupos antes
            /// de que lleguen.
            /// </summary>
            public double SavedAgainst(CaliberTrial none, bool indirect, out double baseline)
            {
                if (indirect)
                {
                    baseline = none.Wear;
                    return none.Wear - Wear;
                }

                double saved = 0;
                baseline = 0;
                for (int a = 0; a < 1; a++)
                {
                    if (none.ApproachContacts[a] == 0 || ApproachContacts[a] == 0) continue;
                    double before = none.ApproachWear[a] / none.ApproachContacts[a], after = ApproachWear[a] / ApproachContacts[a];
                    saved += (before - after) * ApproachContacts[a];
                    baseline += before * ApproachContacts[a];
                }

                return saved;
            }
        }

        private static readonly string[] CaliberOptions = { null, "sqd.mg", "sqd.hmg", "sqd.at", "sqd.mortar" };

        private static readonly (EngagementClass Class, string Infected)[] CaliberClasses =
        {
            (EngagementClass.Groups, "inf.walker"),
            (EngagementClass.Runners, "inf.runner"),
            (EngagementClass.Masses, "inf.mass"),
            (EngagementClass.Armored, "inf.armored"),
        };

        /// <summary>
        /// 0.0.91: balance de escuadras pesadas y calibres. Tasa el armamento del catálogo (coste de fabricación
        /// por disparo y caja en minutos de máquina y materias primas, fuego que añade cada escuadra pesada a un
        /// acceso de fusileros frente a grupos, corredores, masas, oleadas y acorazados, rendimiento y fuego por
        /// puesto) y lo contrasta en ensayos de campo con el motor real: la Estación de Ferrocarril (DF) con un
        /// pelotón de fusileros por acceso y, en cada ensayo, una escuadra pesada más; el nivel de amenaza medio del
        /// frente, la amenaza reducida a una sola clase de infectado y sin hordas, los puestos siempre abastecidos y
        /// el fuego de vigilancia anulado para medir solo el gasto por contacto, durante seis días con tres semillas.
        /// Mide el desgaste que ahorra cada arma frente al ensayo sin ella (las de acceso, en su acceso y por
        /// contacto; el mortero, en todo el sector), las bajas y los minutos de máquina de su munición, y comprueba
        /// que cada calibre tiene en el motor el empleo que le da la tasación y que ninguno sobra.
        /// </summary>
        private static void Calibers(Report report, ulong seed)
        {
            GameCatalog catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            var cost = new ProductionCost(catalog);
            var appraisal = new ArmamentAppraisal(catalog, cost);
            Line("TASACIÓN DE ARMAMENTO (REFERENCIA: " + appraisal.Reference.Name + " POR ACCESO; " + appraisal.Rows.Count + " ESCUADRAS PESADAS):");
            Line("   CONTACTOS: " + string.Join(" · ", appraisal.Classes.Select(p => p.Name + " " + p.Size + " " + p.Infected.Noun + " (" + PerimeterState.Percent(p.CloseShare) + " A CORTA)")));
            foreach (ArmamentRow row in appraisal.Rows)
            {
                Line("   " + row.Squad.Short + " " + row.Caliber.ShortName + ": " + F(Math.Round(row.MinutesPerRound, 3)) + " MIN/DISPARO · CAJA " + F(Math.Round(row.MinutesPerBox)) + " MIN · FORMACIÓN "
                    + F(Math.Round(row.FormMinutes)) + " MIN · VIGILANCIA " + F(Math.Round(row.Squad.WatchRounds * 24 * row.MinutesPerRound)) + " MIN/DÍA");
                Line("      " + string.Join(" · ", appraisal.Classes.Select(p =>
                {
                    ArmamentCell c = row.Cell(p.Class);
                    return p.Name + " +" + PerimeterState.Percent(c.Gain) + " " + F(Math.Round(c.Minutes)) + " MIN R" + F(Math.Round(c.Efficiency, 1)) + " P" + F(Math.Round(c.PerSlot, 2))
                        + (c.LeadsEfficiency ? "*R" : string.Empty) + (c.LeadsSlot ? "*P" : string.Empty);
                })));
                Line("      " + row.RoleText + (row.DominatedBy != null ? " · SUPERADA POR " + row.DominatedBy.Short : string.Empty));
            }

            // Ensayos de campo.
            var trials = new List<CaliberTrial>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var cls in CaliberClasses)
            {
                foreach (string option in CaliberOptions)
                {
                    var sum = new CaliberTrial { Class = cls.Class, Squad = option, Posted = true };
                    for (int k = 0; k < CaliberSeeds; k++)
                    {
                        CaliberTrial t = RunCaliberTrial(seed + (ulong)k, cls.Class, cls.Infected, option, cost, appraisal.ThreatLevel);
                        sum.Wear += t.Wear;
                        sum.Casualties += t.Casualties;
                        sum.Contacts += t.Contacts;
                        sum.Infected += t.Infected;
                        sum.Minutes += t.Minutes;
                        sum.Rounds += t.Rounds;
                        sum.MinIntegrity = Math.Min(sum.MinIntegrity, t.MinIntegrity);
                        sum.Posted &= t.Posted;
                        sum.ShortMinutes += t.ShortMinutes;
                        sum.Minutes0 += t.Minutes0;
                        if (k == 0)
                        {
                            sum.Panel = t.Panel;
                            sum.PanelSound = t.PanelSound;
                        }

                        sum.Approaches = t.Approaches;
                        for (int a = 0; a < t.Approaches; a++)
                        {
                            sum.ApproachWear[a] += t.ApproachWear[a];
                            sum.ApproachContacts[a] += t.ApproachContacts[a];
                        }
                    }

                    trials.Add(sum);
                }
            }

            watch.Stop();
            Line("ENSAYOS DE CAMPO EN " + CaliberSector + " (" + trials.Count * CaliberSeeds + " PARTIDAS DE " + CaliberTrialDays + " DÍAS, " + F(Math.Round(watch.Elapsed.TotalSeconds, 1)) + " S):");
            foreach (var cls in CaliberClasses)
            {
                CaliberTrial none = trials.First(t => t.Class == cls.Class && t.Squad == null);
                Line("   " + ArmamentAppraisal.NameOf(cls.Class) + ": SIN PESADA DESGASTE " + F(Math.Round(none.Wear)) + " · BAJAS " + none.Casualties + " · " + none.Contacts + " CONTACTOS, " + none.Infected
                    + " INFECTADOS · ACCESO DE LA PESADA " + none.ApproachContacts[0] + " CONTACTOS, " + F(Math.Round(none.ApproachWear[0] / Math.Max(1, none.ApproachContacts[0]), 1)) + " POR CONTACTO · INTEGRIDAD MÍN " + PerimeterState.Percent(none.MinIntegrity));
                foreach (CaliberTrial t in trials.Where(t => t.Class == cls.Class && t.Squad != null))
                {
                    double baseline;
                    double saved = t.SavedAgainst(none, t.Squad == "sqd.mortar", out baseline);
                    Line("      " + t.Squad + ": AHORRA " + F(Math.Round(saved)) + " DE " + F(Math.Round(baseline)) + " (" + PerimeterState.Percent(saved / Math.Max(1, baseline)) + ") · "
                        + AmmunitionState.Num(t.Rounds) + " DISPAROS, " + F(Math.Round(t.Minutes)) + " MIN · RENDIMIENTO " + F(Math.Round(saved / Math.Max(1, t.Minutes) * 100, 2))
                        + " · DESGASTE DEL SECTOR " + F(Math.Round(t.Wear)) + " · BAJAS " + t.Casualties + " · MUNICIÓN CORTA " + t.ShortMinutes + " MIN" + (t.Posted ? string.Empty : " · SIN PUESTO"));
                }
            }

            Func<string, ArmamentRow> rowOf = id => appraisal.Rows.First(r => r.Squad.Id == id);
            Func<CaliberTrial, double> savedOf = t =>
            {
                double baseline;
                return t.SavedAgainst(trials.First(x => x.Class == t.Class && x.Squad == null), t.Squad == "sqd.mortar", out baseline);
            };
            Func<CaliberTrial, double> efficiencyOf = t => savedOf(t) / Math.Max(1, t.Minutes) * 100;

            // Empleo tasado frente al campo: el líder de la tasación queda a menos de un 10 % del mejor ensayo de su clase;
            // el fuego por puesto, entre las que rinden al menos la mitad que la mejor (la misma regla de la tasación).
            var roleLines = new List<string>();
            bool rolesHold = true;
            foreach (var cls in CaliberClasses)
            {
                var armed = trials.Where(t => t.Class == cls.Class && t.Squad != null).ToList();
                double bestEfficiency = armed.Max(efficiencyOf);
                var slotted = armed.Where(t => efficiencyOf(t) >= ArmamentAppraisal.SlotFloor * bestEfficiency).ToList();
                double bestSaved = slotted.Max(savedOf);
                foreach (bool slot in new[] { false, true })
                {
                    ArmamentRow leader = appraisal.Leader(cls.Class, slot);
                    if (leader == null) continue;
                    CaliberTrial field = armed.First(t => t.Squad == leader.Squad.Id);
                    double value = slot ? savedOf(field) : efficiencyOf(field), best = slot ? bestSaved : bestEfficiency;
                    bool holds = value >= CaliberFieldMargin * best && (!slot || slotted.Contains(field));
                    rolesHold &= holds;
                    roleLines.Add(ArmamentAppraisal.NameOf(cls.Class) + " " + (slot ? "P " : "R ") + leader.Squad.Short + " " + F(Math.Round(value / Math.Max(1e-9, best) * 100)) + " %" + (holds ? string.Empty : " FALLA"));
                }
            }

            Line("   EMPLEO TASADO EN EL CAMPO (% DEL MEJOR): " + string.Join(" · ", roleLines));
            CaliberTrial panel = trials.First(t => t.Class == EngagementClass.Masses && t.Squad == "sqd.hmg");
            foreach (string l in panel.Panel) Line("   PANEL · " + l);

            ArmamentRow mg = rowOf("sqd.mg"), hmg = rowOf("sqd.hmg"), at = rowOf("sqd.at"), mortar = rowOf("sqd.mortar");
            report.Check("CALIBRES: tasación de la munición por su receta hasta las materias primas; el disparo cuesta más cuanto mayor es el calibre (7.62 < 12.7 < granada < cohete)",
                appraisal.Rows.All(r => r.MinutesPerRound > 0 && r.RawPerRound.Count > 0 && r.FormMinutes > 0)
                && mg.MinutesPerRound < hmg.MinutesPerRound && hmg.MinutesPerRound < mortar.MinutesPerRound && mortar.MinutesPerRound < at.MinutesPerRound);
            report.Check("CALIBRES: ninguna escuadra pesada sobra en la tasación: cada una lidera el rendimiento o el fuego por puesto en alguna clase de contacto y ninguna queda superada en todo",
                appraisal.Rows.Count == 4 && appraisal.Rows.All(r => r.Useful && r.DominatedBy == null));
            report.Check("CALIBRES: empleo de cada calibre: 7.62 contra grupos y corredores, 12.7 contra masas, cohetes contra acorazados, mortero por puesto contra masas",
                appraisal.Leader(EngagementClass.Groups, false) == mg && appraisal.Leader(EngagementClass.Runners, false) == mg
                && appraisal.Leader(EngagementClass.Masses, false) == hmg && appraisal.Leader(EngagementClass.Armored, false) == at
                && appraisal.Leader(EngagementClass.Armored, true) == at && appraisal.Leader(EngagementClass.Masses, true) == mortar);
            report.Check("CALIBRES: ensayos de campo: cada líder de la tasación queda a menos de un 10 % del mejor ensayo de su clase, en rendimiento y en fuego por puesto",
                rolesHold);
            report.Check("CALIBRES: cada arma ahorra desgaste en el campo en toda clase donde la tasación le da empleo (fuego añadido de al menos un 15 %)",
                appraisal.Rows.All(r => CaliberClasses.All(c => !r.Cell(c.Class).Eligible || savedOf(trials.First(t => t.Class == c.Class && t.Squad == r.Squad.Id)) > 0)));
            Func<EngagementClass, string, CaliberTrial> trial = (c, id) => trials.First(t => t.Class == c && t.Squad == id);
            var heavies = new[] { "sqd.mg", "sqd.hmg", "sqd.at", "sqd.mortar" };
            report.Check("CALIBRES: los cohetes no son arma de masas (rinden menos de la mitad que la mejor contra ellas) y contra acorazados ahorran más desgaste que ninguna otra",
                efficiencyOf(trial(EngagementClass.Masses, "sqd.at")) < 0.5 * heavies.Max(id => efficiencyOf(trial(EngagementClass.Masses, id)))
                && heavies.Where(id => id != "sqd.at").All(id => savedOf(trial(EngagementClass.Armored, id)) < savedOf(trial(EngagementClass.Armored, "sqd.at"))));
            report.Check("CALIBRES: el mortero es el que más desgaste ahorra contra masas y no añade nada contra acorazados (menos del 5 % del desgaste del sector)",
                heavies.Where(id => id != "sqd.mortar").All(id => savedOf(trial(EngagementClass.Masses, id)) < savedOf(trial(EngagementClass.Masses, "sqd.mortar")))
                && savedOf(trial(EngagementClass.Armored, "sqd.mortar")) < 0.05 * trial(EngagementClass.Armored, null).Wear);
            report.Check("CALIBRES: la 12.7 rinde más que la 7.62 contra masas y la 7.62 más que la 12.7 contra grupos y corredores",
                efficiencyOf(trial(EngagementClass.Masses, "sqd.hmg")) > efficiencyOf(trial(EngagementClass.Masses, "sqd.mg"))
                && efficiencyOf(trial(EngagementClass.Groups, "sqd.mg")) > efficiencyOf(trial(EngagementClass.Groups, "sqd.hmg"))
                && efficiencyOf(trial(EngagementClass.Runners, "sqd.mg")) > efficiencyOf(trial(EngagementClass.Runners, "sqd.hmg")));
            report.Check("CALIBRES: en todos los ensayos la pesada conserva el puesto, la munición corta no pasa del 2 % del tiempo y el sector no cae",
                trials.All(t => t.Posted && t.ShortMinutes <= 0.02 * Math.Max(1, t.Minutes0) && t.MinIntegrity > 0.2));
            report.Check("CALIBRES: el panel de munición del FRENTE tasa las cuatro escuadras pesadas con su empleo y el gasto del sector",
                panel.PanelSound);
        }

        private static CaliberTrial RunCaliberTrial(ulong seed, EngagementClass cls, string infected, string squad, ProductionCost baseCost, double threatLevel)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            // El sector del ensayo, con el nivel de amenaza medio del frente: los grupos de la tasación.
            JsonObject sectorDoc = JsonReader.ParseObject(src.Get(CatalogDocuments.Sectors));
            JsonArray sectorList = sectorDoc.GetArray("entries");
            for (int i = 0; i < sectorList.Count; i++)
            {
                JsonObject o = (JsonObject)sectorList[i];
                if (o.GetString("id") == CaliberSector) o.Set("threat", JsonValue.From(Math.Round(threatLevel, 3)));
            }

            src.Set(CatalogDocuments.Sectors, JsonWriter.Write(sectorDoc));
            JsonObject threat = JsonReader.ParseObject(src.Get(CatalogDocuments.Threat));
            JsonArray stages = threat.GetArray("entries");
            for (int i = 0; i < stages.Count; i++)
            {
                JsonObject stage = (JsonObject)stages[i];
                var mix = new JsonArray();
                mix.Add(new JsonObject().Set("infected", JsonValue.From(infected)).Set("weight", JsonValue.From(100L)));
                stage.Set("mix", mix);
                stage.Set("hordeEvery", JsonValue.From(0L));
            }

            src.Set(CatalogDocuments.Threat, JsonWriter.Write(threat));
            JsonObject perimeter = JsonReader.ParseObject(src.Get(CatalogDocuments.Perimeter));
            JsonArray sectors = perimeter.GetArray("entries");
            for (int i = 0; i < sectors.Count; i++)
            {
                JsonObject p = (JsonObject)sectors[i];
                if (p.GetString("id") != CaliberPerimeter) continue;
                JsonArray approaches = p.GetArray("approaches");
                var garrison = new JsonArray();
                string first = null;
                for (int k = 0; k < approaches.Count; k++)
                {
                    string id = ((JsonObject)approaches[k]).GetString("id");
                    first = first ?? id;
                    garrison.Add(new JsonObject().Set("squad", JsonValue.From("sqd.rifle")).Set("approach", JsonValue.From(id)));
                }

                if (squad != null)
                {
                    var post = new JsonObject().Set("squad", JsonValue.From(squad));
                    if (squad != "sqd.mortar") post.Set("approach", JsonValue.From(first));
                    garrison.Add(post);
                }

                p.Set("garrison", garrison);
                p.Set("garrisonSlots", JsonValue.From((long)Math.Max(garrison.Count, 4)));
            }

            src.Set(CatalogDocuments.Perimeter, JsonWriter.Write(perimeter));
            JsonObject squads = JsonReader.ParseObject(src.Get(CatalogDocuments.Squads));
            JsonArray list = squads.GetArray("entries");
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject entry = (JsonObject)list[i];
                JsonObject ammo = entry.Has("ammo") ? entry.GetObject("ammo") : null;
                if (ammo != null && ammo.Has("watch")) ammo.Set("watch", JsonValue.From(0L));
            }

            src.Set(CatalogDocuments.Squads, JsonWriter.Write(squads));
            GameCatalog catalog = GameCatalog.Load(src);
            GameManager game = GameComposition.CreateGame(Program.Config(seed), new IGameModule[] { new DiagnosticsModule() }, catalog);
            game.Systems.AllocationProbe = GC.GetAllocatedBytesForCurrentThread;
            IntegrityWatch.Track(game);
            var trial = new CaliberTrial { Class = cls, Squad = squad };
            try
            {
                game.Start();
                game.Step(1);
                // Las masas, a la mitad de contactos: el sector sin pesadas no debe caer durante el ensayo.
                if (cls == EngagementClass.Masses) game.Context.Modifiers.SetSource("headless.calibers", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, CaliberMassThreat) });
                int tps = game.Config.TicksPerSecond;
                FrontSector s = null;
                AmmunitionState ammo = game.Context.Services.Get<AmmunitionState>();
                double wear0 = 0;
                var approachWear0 = new double[8];
                var approachContacts0 = new int[8];
                int cas0 = 0, contacts0 = 0;
                long infected0 = 0;
                var fired0 = new Dictionary<AmmoCaliber, long>();
                SquadDefinition def = squad != null ? catalog.Squads.Require(squad) : null;
                for (int minute = 1; minute <= CaliberTrialDays * 1440; minute++)
                {
                    if (minute == 1)
                    {
                        UnlockState unlocks = game.Context.Services.Get<UnlockState>();
                        unlocks.GrantSilently(RouteNetworkState.Unlock);
                        unlocks.GrantSilently(PerimeterState.Unlock);
                    }

                    if (minute % 60 == 0) SupplyFront(game);
                    game.Step(tps);
                    if (minute == CaliberFrom)
                    {
                        s = game.Context.Services.Get<PerimeterState>().Find(CaliberSector);
                        wear0 = s.Positions.Sum(x => x.TotalWear);
                        for (int a = 0; a < s.Approaches.Count; a++)
                        {
                            approachWear0[a] = s.Approaches[a].Positions.Sum(x => x.TotalWear);
                            approachContacts0[a] = s.Approaches[a].Contacts;
                        }
                        cas0 = s.Squads.Sum(q => q.Killed + q.Wounded);
                        contacts0 = s.Contacts;
                        infected0 = s.Infected;
                        foreach (AmmoCaliber c in ammo.Calibers) fired0[c] = c.FiredIn(s);
                        trial.Posted = def == null || s.Squads.Any(q => q.Definition == def && q.Status == SquadStatus.Posted);
                    }

                    if (s != null) trial.MinIntegrity = Math.Min(trial.MinIntegrity, s.Integrity);
                    if (s != null && def != null && s.Squads.Any(q => q.Definition == def && q.Ammo != AmmoStatus.Normal)) trial.ShortMinutes++;
                    if (s != null && def != null) trial.Minutes0++;
                }

                trial.Wear = s.Positions.Sum(x => x.TotalWear) - wear0;
                trial.Approaches = s.Approaches.Count;
                for (int a = 0; a < s.Approaches.Count; a++)
                {
                    trial.ApproachWear[a] = s.Approaches[a].Positions.Sum(x => x.TotalWear) - approachWear0[a];
                    trial.ApproachContacts[a] = s.Approaches[a].Contacts - approachContacts0[a];
                }
                trial.Casualties = s.Squads.Sum(q => q.Killed + q.Wounded) - cas0;
                if (def != null)
                {
                    var model = new PerimeterModel();
                    model.Select(CaliberSector);
                    model.Refresh(game);
                    AmmunitionPanel p = model.Ammunition;
                    ArmamentLine mine = p.Armament.FirstOrDefault(l => l.InSector);
                    trial.Panel = new[] { p.ArmamentText, p.ProfileText }.Concat(p.Armament.SelectMany(l => new[] { l.Title + " · " + l.CostText, "   " + l.ClassText, "   " + l.RoleText, "   " + l.SpendText })).ToArray();
                    trial.PanelSound = p.Visible && p.Armament.Count == 4 && p.Armament.All(l => l.Useful && l.RoleText.StartsWith("EMPLEO: ", StringComparison.Ordinal) && !l.RoleText.Contains("SIN EMPLEO"))
                        && p.Armament.Count(l => l.InSector) == 1 && mine != null && mine.SpendText.StartsWith("EN EL SECTOR: 1 ESCUADRA", StringComparison.Ordinal)
                        && mine.SpendText.Contains(def.Caliber.ShortName) && p.ProfileText.StartsWith("CONTACTOS DE REFERENCIA: ", StringComparison.Ordinal);
                }

                trial.Contacts = s.Contacts - contacts0;
                trial.Infected = s.Infected - infected0;
                if (def != null)
                {
                    foreach (CaliberDefinition cal in new[] { def.Caliber, def.Sidearm })
                    {
                        if (cal == null) continue;
                        AmmoCaliber c = ammo.Of(cal);
                        long rounds = c.FiredIn(s) - fired0[c];
                        if (cal == def.Caliber) trial.Rounds = rounds;
                        trial.Minutes += rounds * baseCost.MinutesPerRound(baseCost.Catalog.Calibers.Require(cal.Id));
                    }
                }
            }
            finally
            {
                game.Dispose();
            }

            return trial;
        }
    }
}
