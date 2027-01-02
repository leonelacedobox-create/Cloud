using System;
using System.Linq;
using System.Text;
using NUnit.Framework;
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
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Costing;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Tests
{
    /// <summary>0.0.91: coste de fabricación, reglas de área por calibre y tasación de las escuadras pesadas.</summary>
    public sealed class ArmamentTests
    {
        private const string Ec = "sec.east_containment";

        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static SquadDefinition SquadDef(string id) => Catalog.Squads.Require(id);

        private static InfectedDefinition Kind(InfectedKind k) => Catalog.InfectedOf(k);

        private static int MainBursts(string squad, InfectedKind kind, int size, bool close, out int side) =>
            AmmunitionState.Bursts(SquadDef(squad), Kind(kind), size, close, 1, 1, 1, out side);

        // ---------------------------------------------------------------- Coste de fabricación

        [Test]
        public void ProductionCostFollowsTheCanonicalRecipeDownToTheRawMaterials()
        {
            var cost = new ProductionCost(Catalog);
            ItemCatalog items = Catalog.Items;
            int checkedItems = 0;
            for (int i = 0; i < items.Count; i++)
            {
                var id = new ItemId(i);
                RecipeDefinition r = cost.RecipeOf(id);
                if (r == null || r.Inputs.Count == 0) continue;
                double output = r.Outputs[0].Amount;
                double expected = r.Seconds / output;
                bool cycle = false;
                for (int k = 0; k < r.Inputs.Count; k++)
                {
                    ItemAmount input = r.Inputs[k];
                    RecipeDefinition sub = cost.RecipeOf(input.Item);
                    if (sub != null && sub.Inputs.AmountOf(id) > 0) cycle = true;
                    expected += cost.MinutesOf(input.Item) * input.Amount / output;
                }

                if (cycle) continue;
                Assert.AreEqual(expected, cost.MinutesOf(id), 1e-6, items.KeyOf(id) + ": minutos de su receta más los de sus entradas.");
                ItemBundle raw = cost.RawOf(id);
                Assert.Greater(raw.Count, 0, items.KeyOf(id));
                for (int k = 0; k < raw.Count; k++) Assert.IsTrue(cost.IsRaw(raw[k].Item), items.KeyOf(id) + " se reduce a materias primas.");
                checkedItems++;
            }

            Assert.Greater(checkedItems, 30);
            Assert.IsTrue(ProductionCost.Automatic(cost.RecipeOf(items.Require("box.762"))), "La caja de 7.62 se tasa por su línea automática.");
        }

        [Test]
        public void EveryHeavyCaliberCostsMorePerRoundThanTheOneBelowIt()
        {
            var cost = new ProductionCost(Catalog);
            double m762 = cost.MinutesPerRound(Catalog.Calibers.Require("cal.762"));
            double m127 = cost.MinutesPerRound(Catalog.Calibers.Require("cal.127"));
            double mortar = cost.MinutesPerRound(Catalog.Calibers.Require("cal.mortar"));
            double rocket = cost.MinutesPerRound(Catalog.Calibers.Require("cal.at"));
            Assert.Greater(m762, cost.MinutesPerRound(Catalog.Calibers.Require("cal.556")));
            Assert.Greater(m127, 3 * m762, "Un disparo de 12.7 cuesta varias veces uno de 7.62.");
            Assert.Greater(mortar, 10 * m127, "Una granada de 81 mm cuesta decenas de disparos de 12.7.");
            Assert.Greater(rocket, mortar, "El cohete AT es la munición más cara por disparo.");
            ItemId chemicals = Catalog.Items.Require("res.chemicals");
            Assert.IsTrue(cost.IsRaw(chemicals));
            Assert.IsFalse(cost.IsRaw(Catalog.Items.Require("res.explosive")), "El explosivo se fabrica con química y pólvora.");
            Assert.Greater(cost.RawPerRound(Catalog.Calibers.Require("cal.mortar"), chemicals), 1, "La carga de la granada se reduce a química.");
        }

        // ---------------------------------------------------------------- Reglas de área

        [Test]
        public void DirectFireAgainstAMassSpendsOneBurstPerCaliberArea()
        {
            int side;
            Assert.AreEqual(3.0, AmmunitionState.Area(SquadDef("sqd.hmg")), 1e-12, "La 12.7 bate tres infectados de una masa por ráfaga.");
            Assert.AreEqual(1.0, AmmunitionState.Area(SquadDef("sqd.mg")), 1e-12, "La 7.62 es puntual.");
            Assert.AreEqual(7, MainBursts("sqd.hmg", InfectedKind.Walker, 20, false, out side), "Masa de 20 a distancia: ceil(20/3).");
            Assert.AreEqual(8, MainBursts("sqd.hmg", InfectedKind.Walker, 8, false, out side), "Un grupo disperso pide una ráfaga por infectado.");
            Assert.AreEqual(20, MainBursts("sqd.mg", InfectedKind.Walker, 20, false, out side), "La 7.62 no reparte ráfagas entre la masa.");
            Assert.AreEqual(30, MainBursts("sqd.mg", InfectedKind.Walker, 20, true, out side), "A corta distancia, ×1.5.");
            Assert.AreEqual(0, side);
            InfectedDefinition armored = Kind(InfectedKind.Armored);
            Assert.AreEqual((int)Math.Ceiling(3 * (1 + AmmunitionState.ArmorBursts * armored.Armor) - 1e-9), MainBursts("sqd.hmg", InfectedKind.Armored, 3, false, out side),
                "Contra acorazados no hay reparto de área.");
        }

        [Test]
        public void AntiTankFiresOneRocketPerArmoredAndOnePerFiveOfAMass()
        {
            int side;
            Assert.AreEqual(3, MainBursts("sqd.at", InfectedKind.Armored, 3, false, out side), "Un cohete por acorazado.");
            Assert.AreEqual(0, side);
            Assert.AreEqual(4, MainBursts("sqd.at", InfectedKind.Mass, 17, false, out side), "Masa de 17: ceil(17/5) cohetes.");
            Assert.AreEqual(0, MainBursts("sqd.at", InfectedKind.Walker, 6, false, out side), "Contra grupos dispersos no gasta cohetes.");
            Assert.AreEqual(3, side, "Solo el arma personal: la mitad de las ráfagas.");
        }

        [Test]
        public void MortarFiresOneRoundPerTwelveAndHoldsAgainstDispersedGroupsAtCloseRange()
        {
            int side;
            Assert.AreEqual(1, SquadDef("sqd.mortar").Burst, "Granada a granada.");
            Assert.AreEqual(0, MainBursts("sqd.mortar", InfectedKind.Walker, 8, true, out side), "No bate grupos dispersos a corta distancia.");
            Assert.AreEqual(1, MainBursts("sqd.mortar", InfectedKind.Walker, 8, false, out side));
            Assert.AreEqual(3, MainBursts("sqd.mortar", InfectedKind.Walker, 30, true, out side), "Oleada de 30: ceil(30/12), también a corta distancia.");
            Assert.AreEqual(2, MainBursts("sqd.mortar", InfectedKind.Mass, 17, false, out side));
        }

        [Test]
        public void TheFireRuleOfTheAppraisalIsTheOneOfTheApproach()
        {
            InfectedDefinition mass = Kind(InfectedKind.Mass), armored = Kind(InfectedKind.Armored), walker = Kind(InfectedKind.Walker);
            Assert.IsTrue(PerimeterSystem.IsMass(mass, 3), "La masa es compacta con cualquier tamaño.");
            Assert.IsTrue(PerimeterSystem.IsMass(walker, PerimeterSystem.MassSize));
            Assert.IsFalse(PerimeterSystem.IsMass(walker, PerimeterSystem.MassSize - 1));
            Assert.AreEqual(0.5 * mass.Evasion, PerimeterSystem.FireAgainst(0.3, 0.5, 0.9, mass, 4), 1e-12);
            Assert.AreEqual(0.3 * armored.Evasion * (1 - armored.Armor) + 0.9 * armored.Armor, PerimeterSystem.FireAgainst(0.3, 0.5, 0.9, armored, 2), 1e-12);
        }

        // ---------------------------------------------------------------- Tasación

        [Test]
        public void EveryHeavySquadHasARoleAndNoneIsBeatenInEverything()
        {
            var a = new ArmamentAppraisal(Catalog);
            Assert.AreEqual("sqd.rifle", a.Reference.Id);
            CollectionAssert.AreEqual(new[] { "sqd.mg", "sqd.hmg", "sqd.at", "sqd.mortar" }, a.Rows.Select(r => r.Squad.Id).ToArray());
            foreach (ArmamentRow row in a.Rows)
            {
                Assert.IsTrue(row.Useful, row.Squad.Id + " tiene empleo preferente: " + row.RoleText);
                Assert.IsNull(row.DominatedBy, row.Squad.Id + " no la supera otra en todo.");
                Assert.IsFalse(row.RoleText.Contains("SIN EMPLEO"), row.RoleText);
            }

            foreach (EngagementProfile p in a.Classes)
            {
                Assert.IsNotNull(a.Leader(p.Class, false), p.Name + " tiene arma de mejor rendimiento.");
                Assert.IsNotNull(a.Leader(p.Class, true), p.Name + " tiene arma de más fuego por puesto.");
            }
        }

        [Test]
        public void EachCaliberLeadsWhereItsWeaponIsMeantToFight()
        {
            var a = new ArmamentAppraisal(Catalog);
            Func<EngagementClass, bool, string> leader = (c, slot) => a.Leader(c, slot).Squad.Id;
            Assert.AreEqual("sqd.mg", leader(EngagementClass.Groups, false), "La 7.62 es la más rentable contra grupos.");
            Assert.AreEqual("sqd.mg", leader(EngagementClass.Runners, false));
            Assert.AreEqual("sqd.hmg", leader(EngagementClass.Masses, false), "La 12.7 es la más rentable contra masas.");
            Assert.AreEqual("sqd.mg", leader(EngagementClass.Runners, true), "Contra corredores la 12.7 rinde menos de la mitad que la 7.62: no cuenta por puesto.");
            Assert.AreEqual("sqd.mortar", leader(EngagementClass.Groups, true), "El mortero cubre todos los accesos contra grupos a distancia.");
            Assert.AreEqual("sqd.mortar", leader(EngagementClass.Masses, true), "El mortero da más fuego por puesto contra masas.");
            Assert.AreEqual("sqd.mortar", leader(EngagementClass.Waves, true));
            Assert.AreEqual("sqd.at", leader(EngagementClass.Armored, false), "El cohete es lo más rentable contra acorazados.");
            Assert.AreEqual("sqd.at", leader(EngagementClass.Armored, true));
            Assert.AreNotEqual("sqd.at", leader(EngagementClass.Masses, false), "El cohete ya no es la respuesta barata a las masas.");
            StringAssert.Contains("MEJOR RENDIMIENTO Y MÁS FUEGO POR PUESTO CONTRA ACORAZADOS", a.Of(SquadDef("sqd.at")).RoleText);
            StringAssert.Contains("MÁS FUEGO POR PUESTO CONTRA GRUPOS Y MASAS", a.Of(SquadDef("sqd.mortar")).RoleText);
            StringAssert.Contains("MEJOR RENDIMIENTO CONTRA MASAS", a.Of(SquadDef("sqd.hmg")).RoleText);
            StringAssert.Contains("MEJOR RENDIMIENTO CONTRA GRUPOS", a.Of(SquadDef("sqd.mg")).RoleText);
        }

        [Test]
        public void TheAppraisalUsesTheBurstsOfTheGameAndTheGroupSizesOfTheThreatEngine()
        {
            var a = new ArmamentAppraisal(Catalog);
            EngagementProfile waves = a.Classes[(int)EngagementClass.Waves];
            Assert.GreaterOrEqual(waves.Size, PerimeterSystem.MassSize, "La oleada de referencia cuenta como masa.");
            Assert.AreEqual(1, waves.MassShare, 1e-12);
            double level = Catalog.Perimeters.Where(p => p.Sector != null).Average(p => p.Sector.ThreatLevel);
            Assert.AreEqual(level, a.ThreatLevel, 1e-12, "El nivel de amenaza medio de los sectores con perímetro.");

            // Grupos: la tirada del motor (3 a 12 por el nivel de amenaza, ×1.5 de noche), con los pesos de día y de noche.
            EngagementProfile groups = a.Classes[(int)EngagementClass.Groups];
            Assert.AreEqual(2 * ArmamentAppraisal.SizeSteps, groups.Points.Count);
            Assert.AreEqual(1, groups.Points.Sum(p => p.Weight), 1e-12, "Los pesos suman 1.");
            Assert.AreEqual(ArmamentAppraisal.NightWeight / (ArmamentAppraisal.DayWeight + ArmamentAppraisal.NightWeight), groups.Points.Where((p, i) => i % 2 == 1).Sum(p => p.Weight), 1e-12,
                "La noche pesa más: más horas de actividad por el factor de fase.");
            Assert.AreEqual(Math.Round(3.5 * level, MidpointRounding.AwayFromZero), groups.Points[0].Size, "El grupo diurno más pequeño.");
            Assert.AreEqual(Math.Round(11.5 * level * 1.5, MidpointRounding.AwayFromZero), groups.Points[groups.Points.Count - 1].Size, "El grupo nocturno más grande.");
            Assert.Greater(groups.MassShare, 0, "Los grupos nocturnos grandes llegan a masa.");
            Assert.Less(groups.MassShare, 0.5);
            Assert.Greater(groups.Points[1].CloseShare, groups.Points[0].CloseShare, "De noche llegan más grupos sin detectar.");
            EngagementProfile masses = a.Classes[(int)EngagementClass.Masses];
            Assert.AreEqual(1, masses.MassShare, 1e-12, "La masa compacta cuenta siempre como masa.");

            // Cada celda integra los tamaños: disparos del motor por tamaño y distancia.
            ArmamentRow hmg = a.Of(SquadDef("sqd.hmg"));
            double rounds = 0, infected = 0;
            foreach (EngagementPoint point in masses.Points)
            {
                int side;
                int near = AmmunitionState.Bursts(hmg.Squad, masses.Infected, point.Size, true, 1, 1, 1, out side);
                int far = AmmunitionState.Bursts(hmg.Squad, masses.Infected, point.Size, false, 1, 1, 1, out side);
                Assert.AreEqual((int)Math.Ceiling(point.Size / 3.0 - 1e-9), far, "Una ráfaga de 12.7 por cada tres infectados de la masa.");
                rounds += point.Weight * (point.CloseShare * near + (1 - point.CloseShare) * far) * hmg.Squad.Burst;
                infected += point.Weight * point.Size;
            }

            ArmamentCell cell = hmg.Cell(EngagementClass.Masses);
            Assert.AreEqual(rounds, cell.MainRounds, 1e-9, "Media de tamaños, de corta distancia y a distancia.");
            Assert.AreEqual(cell.MainRounds * hmg.MinutesPerRound, cell.Minutes, 1e-9);
            Assert.AreEqual(cell.Gain * infected / cell.Minutes * 100, cell.Efficiency, 1e-9);
            Assert.AreEqual(cell.Gain * a.Coverage, cell.PerSlot, 1e-12, "Un arma de acceso cubre su acceso.");
            ArmamentRow mortar = a.Of(SquadDef("sqd.mortar"));
            Assert.AreEqual(mortar.Cell(EngagementClass.Masses).Gain, mortar.Cell(EngagementClass.Masses).PerSlot, 1e-12, "El mortero cubre todos los accesos.");
            Assert.Greater(a.Of(SquadDef("sqd.at")).Cell(EngagementClass.Groups).SideRounds, 0, "Contra grupos dispersos el contracarro tira con el arma personal.");
            Assert.Greater(a.Of(SquadDef("sqd.at")).Cell(EngagementClass.Groups).MainRounds, 0, "Y con cohetes contra los grupos nocturnos que llegan a masa.");
            Assert.Less(a.Of(SquadDef("sqd.at")).Cell(EngagementClass.Groups).MainRounds, a.Of(SquadDef("sqd.at")).Cell(EngagementClass.Masses).MainRounds);
        }

        [Test]
        public void ACheaperEqualWeaponDominatesAndLosesItsRole()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject calibers = JsonReader.ParseObject(src.Get(CatalogDocuments.Calibers));
            JsonArray list = calibers.GetArray("entries");
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject o = (JsonObject)list[i];
                if (o.GetString("id") == "cal.127") o.Set("area", new JsonNumber(1));
            }

            src.Set(CatalogDocuments.Calibers, JsonWriter.Write(calibers));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Squads));
            JsonArray entries = doc.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                JsonObject o = (JsonObject)entries[i];
                if (o.GetString("id") != "sqd.hmg") continue;
                // La pesada, puntual y con el fuego de la media: la media la iguala en fuego y cuesta menos.
                o.Set("firepower", new JsonNumber(0.55));
                o.Set("massFire", new JsonNumber(0.45));
                o.Set("armorFire", new JsonNumber(0.08));
            }

            src.Set(CatalogDocuments.Squads, JsonWriter.Write(doc));
            var a = new ArmamentAppraisal(GameCatalog.Load(src));
            ArmamentRow hmg = a.Rows.First(r => r.Squad.Id == "sqd.hmg");
            Assert.AreEqual("sqd.mg", hmg.DominatedBy != null ? hmg.DominatedBy.Id : null, "La media la supera en todo: " + hmg.RoleText);
            Assert.IsFalse(hmg.Useful, hmg.RoleText);
            Assert.AreEqual("EMPLEO: SIN EMPLEO PREFERENTE", hmg.RoleText);
        }

        // ---------------------------------------------------------------- En partida

        [Test]
        public void TheGameSpendsWhatTheRuleSaysAgainstAMass()
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config());
            try
            {
                game.Start();
                game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 0) });
                UnlockState unlocks = game.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                AmmunitionState ammo = game.Context.Services.Get<AmmunitionState>();
                for (int i = 0; i < 5 && !ammo.Active; i++) game.Step(60L * game.Config.TicksPerSecond);
                Assert.IsTrue(ammo.Active);
                FrontSector ec = game.Context.Services.Get<PerimeterState>().Find(Ec);
                Squad hmg = ec.Squads.First(q => q.Definition.Id == "sqd.hmg");
                Squad mortar = ec.Squads.First(q => q.Definition.Id == "sqd.mortar");
                Squad at = ec.Squads.First(q => q.Definition.Id == "sqd.at");
                InfectedDefinition mass = game.Context.Services.Get<GameCatalog>().InfectedOf(InfectedKind.Mass);
                int side;
                int hBefore = hmg.Rounds, mBefore = mortar.Rounds;
                int hBursts = AmmunitionState.Bursts(hmg.Definition, mass, 17, false, hmg.Manning, hmg.FatigueAmmo, ammo.AmmoUse, out side);
                int mBursts = AmmunitionState.Bursts(mortar.Definition, mass, 17, false, mortar.Manning, mortar.FatigueAmmo, ammo.AmmoUse, out side);
                ammo.Engage(ec, hmg.Post, mass, 17, false, new StringBuilder());
                Assert.AreEqual(Math.Min(hBefore, hBursts * hmg.Definition.Burst), hBefore - hmg.Rounds, "La 12.7 gasta las ráfagas de la regla.");
                Assert.AreEqual(Math.Min(mBefore, mBursts * mortar.Definition.Burst), mBefore - mortar.Rounds, "El mortero, sus granadas.");
                if (at.Post == hmg.Post)
                {
                    Assert.Less(at.Rounds, at.Definition.AmmoLoad, "El contracarro del acceso tira contra la masa.");
                }

                var model = new PerimeterModel();
                model.Select(Ec);
                model.Refresh(game);
                AmmunitionPanel panel = model.Ammunition;
                Assert.AreEqual(4, panel.Armament.Count);
                StringAssert.StartsWith("RENDIMIENTO POR CALIBRE: ", panel.ArmamentText);
                StringAssert.StartsWith("CONTACTOS DE REFERENCIA: GRUPOS: 13 CAMINANTES · CORREDORES: 9 · MASAS: 28 INFECTADOS · OLEADAS: 29 CAMINANTES · ACORAZADOS: 4", panel.ProfileText);
                ArmamentLine line = panel.Armament.First(l => l.Title.StartsWith(hmg.Definition.Name, StringComparison.Ordinal));
                StringAssert.EndsWith("· 12.7X99MM", line.Title);
                StringAssert.StartsWith("FABRICACIÓN 1.3 MIN DE MÁQUINA POR DISPARO · CAJA DE 100 EN ", line.CostText);
                StringAssert.StartsWith("MATERIAS POR CAJA: ", line.RawText);
                StringAssert.Contains("MASAS +", line.ClassText);
                StringAssert.Contains("(R)", line.ClassText);
                StringAssert.StartsWith("EMPLEO: ", line.RoleText);
                Assert.IsTrue(line.Useful);
                Assert.IsTrue(line.InSector);
                StringAssert.StartsWith("EN EL SECTOR: 1 ESCUADRA · DESDE EL ENLACE ", line.SpendText);
                StringAssert.Contains(" DISPAROS DE 12.7", line.SpendText);
                string spend = line.SpendText;
                model.Refresh(game);
                Assert.AreSame(spend, line.SpendText, "Sin disparos nuevos el texto no se recompone.");
                ammo.Engage(ec, hmg.Post, mass, 17, false, new StringBuilder());
                // El frente recompone en el minuto o por una orden (0.0.93): lo disparado fuera de un ciclo se ve al pasar el minuto.
                game.Step(game.Config.TicksPerSecond);
                model.Refresh(game);
                Assert.AreNotSame(spend, line.SpendText);
                GarrisonFormRow form = model.Garrison.Forms.First(f => f.Id == "sqd.mortar");
                StringAssert.StartsWith("EMPLEO: ", form.RoleText);
                Assert.AreEqual(string.Empty, model.Garrison.Forms.First(f => f.Id == "sqd.rifle").RoleText);
            }
            finally
            {
                game.Dispose();
            }
        }

        [Test]
        public void TheSpendOfEachHeavySquadWritesAsTheConcatenationAndKeepsItsString()
        {
            // 0.0.93: el gasto de campaña de cada escuadra pesada se compone en el búfer del panel. En cada sector, mientras
            // se dispara contra masas de distintos tamaños, dice lo mismo que la concatenación de la base, y lo que dice lo
            // mismo (otro sector sin escuadras ni disparos, o un refresco sin cambios) es la misma cadena.
            GameManager game = GameComposition.CreateGame(TestGames.Config());
            try
            {
                game.Start();
                game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 0) });
                UnlockState unlocks = game.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                AmmunitionState ammo = game.Context.Services.Get<AmmunitionState>();
                for (int i = 0; i < 5 && !ammo.Active; i++) game.Step(60L * game.Config.TicksPerSecond);
                Assert.IsTrue(ammo.Active);
                PerimeterState perimeter = game.Context.Services.Get<PerimeterState>();
                ArmamentAppraisal appraisal = game.Context.Services.Get<ArmamentAppraisal>();
                InfectedDefinition mass = game.Context.Services.Get<GameCatalog>().InfectedOf(InfectedKind.Mass);
                var model = new PerimeterModel();
                var previous = new string[appraisal.Rows.Count];
                var counts = new System.Collections.Generic.HashSet<int>();
                int checks = 0, kept = 0, changed = 0, formed = 0;
                long most = 0;
                int[] sizes = { 3, 17, 40, 120, 600 };
                void CheckAll(string when)
                {
                    foreach (FrontSector s in perimeter.Sectors) CheckSector(s, when);
                }

                void CheckSector(FrontSector s, string when)
                {
                    {
                        model.Select(s.Sector.Id);
                        for (int pass = 0; pass < 2; pass++)
                        {
                            model.Refresh(game);
                            AmmunitionPanel panel = model.Ammunition;
                            Assert.AreEqual(appraisal.Rows.Count, panel.Armament.Count);
                            for (int i = 0; i < panel.Armament.Count; i++)
                            {
                                SquadDefinition d = appraisal.Rows[i].Squad;
                                int squads = s.Squads.Count(q => q.Definition == d);
                                AmmoCaliber c = ammo.Of(d.Caliber);
                                long fired = c != null ? c.FiredIn(s) : 0;
                                string expected = "EN EL SECTOR: " + (squads == 0 ? "NINGUNA" : squads + (squads == 1 ? " ESCUADRA" : " ESCUADRAS")) + " · DESDE EL ENLACE "
                                    + AmmunitionState.Num(fired) + " DISPAROS DE " + d.Caliber.ShortName + ", " + AmmunitionState.Num(fired * appraisal.Rows[i].MinutesPerRound) + " MIN DE MÁQUINA";
                                string at = when + " · " + s.Sector.Id + " · " + d.Id + " · pasada " + pass;
                                string now = panel.Armament[i].SpendText;
                                Assert.AreEqual(expected, now, at);
                                Assert.AreEqual(squads > 0, panel.Armament[i].InSector, at);
                                if (previous[i] != null && previous[i] == now)
                                {
                                    Assert.AreSame(previous[i], now, at + ": dice lo mismo y es otra cadena");
                                    kept++;
                                }
                                else if (previous[i] != null) changed++;

                                previous[i] = now;
                                counts.Add(squads);
                                most = Math.Max(most, fired);
                                checks++;
                            }
                        }
                    }
                }

                for (int round = 0; round < 24; round++)
                {
                    CheckAll("vuelta " + round);
                    if (round == 8)
                    {
                        // Otra escuadra pesada del mismo tipo en un sector que ya tiene una: «2 ESCUADRAS».
                        EconomyState eco = game.Context.Services.Get<EconomyState>();
                        foreach (string key in new[] { ItemKeys.Scrap, ItemKeys.SpareParts })
                        {
                            ItemId item = eco.Catalog.Require(key);
                            eco.Base.SetCapacity(item, 1e7);
                            eco.Base.SetAmount(item, 5000);
                        }

                        foreach (FrontSector s in perimeter.Sectors)
                        {
                            foreach (ArmamentRow row in appraisal.Rows)
                            {
                                if (s.Squads.Count(q => q.Definition == row.Squad) != 1) continue;
                                CheckSector(s, "antes de formar");
                                var form = new FormSquadCommand(s.Sector.Id, row.Squad.Id);
                                game.Enqueue(form);
                                game.Step(1);
                                if (form.Result == GarrisonResult.Done) formed++;

                                // El mismo sector sin disparos de por medio: solo cambia el número de escuadras.
                                CheckSector(s, "tras formar");
                            }
                        }
                    }

                    // Cada escuadra pesada tira contra una masa en su acceso; el frente lo ve al pasar el minuto.
                    foreach (FrontSector s in perimeter.Sectors)
                    {
                        foreach (Squad q in s.Squads.Where(q => q.Definition.WeaponTeam && q.Post != null).ToArray())
                        {
                            ammo.Engage(s, q.Post, mass, sizes[(round + s.Index) % sizes.Length], round % 3 == 0, new StringBuilder());
                        }
                    }

                    game.Step(game.Config.TicksPerSecond);
                }

                Assert.Greater(checks, 500, "Textos comprobados.");
                Assert.Greater(formed, 0, "Escuadras pesadas formadas junto a otra del mismo tipo.");
                Assert.IsTrue(counts.Contains(0) && counts.Contains(1) && counts.Contains(2), "Sectores sin escuadras, con una y con dos.");
                Assert.GreaterOrEqual(most, 1000, "Disparos con separador de millares.");
                Assert.Greater(changed, 50, "Textos que cambian.");
                Assert.Greater(kept, 100, "Textos que dicen lo mismo.");
                TestContext.WriteLine($"GASTO: {checks} textos · {kept} conservados · {changed} cambiados · hasta {most} disparos · {formed} formadas · escuadras {string.Join(",", counts.OrderBy(n => n))}");
            }
            finally
            {
                game.Dispose();
            }
        }
    }
}
