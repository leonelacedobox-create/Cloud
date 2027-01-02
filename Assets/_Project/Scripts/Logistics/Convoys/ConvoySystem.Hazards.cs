using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Radio;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Salvage;

namespace Retaguardia.Logistics.Convoys
{
    /// <summary>
    /// Riesgo en ruta (0.0.30): emboscadas de infectados y averías mecánicas de los convoyes en
    /// marcha, con su flujo de azar propio (<see cref="ConvoyHazards.RandomStream"/>).
    /// <list type="bullet">
    /// <item>Emboscada: detención para reagrupar; sin escolta, pérdida parcial de cada línea de la
    /// carga que viaja y posibilidad de que los vehículos calcinados corten la vía; daños de chasis
    /// según el blindaje de cada unidad; la actividad hostil del tramo sube.</item>
    /// <item>Escolta armada (0.0.31): su potencia de fuego disuade el contacto y, frente a la
    /// intensidad del ataque, lo rechaza (sin pérdida, mitad de detención y daños) o lo contiene
    /// (pérdida, corte de vía y daños en la fracción no detenida). Cada escolta gasta cajas de su
    /// dotación de munición.</item>
    /// <item>Avería: reparación en ruta (a la mitad si la carga lleva repuestos, que se consumen);
    /// una avería grave daña el chasis y deja la unidad a remolque.</item>
    /// </list>
    /// </summary>
    public sealed partial class ConvoySystem
    {
        private double _wearFactor = 1;
        private double _breakdownFactor = 1;
        private double _fireFactor = 1;

        /// <summary>
        /// Contacto y averías tras recorrer <paramref name="km"/> del tramo. Devuelve true si el
        /// convoy queda detenido (deja de avanzar en este minuto).
        /// </summary>
        private bool Hazards(Convoy c, RouteEdgeState leg, double km)
        {
            if (km <= 1e-9) return false;
            DeterministicRandom rng = Context.GetRandomStream(ConvoyHazards.RandomStream);
            double contact = ConvoyHazards.ContactChance(_network.Risk(leg), leg.Definition.DistanceKm, km);
            // Red de tránsito (0.0.39): el convoy avisado de la amenaza de su ruta reduce el contacto.
            if (_radio != null) contact *= _radio.ContactFactor(c.Number, leg);
            double deterrence = ConvoyHazards.Firepower(_fleet, c.Serials, _fireFactor);
            if (deterrence > 1e-9) contact = ConvoyHazards.Deterred(contact, deterrence);
            if (rng.NextDouble() < contact)
            {
                Ambush(c, leg, rng);
                return true;
            }

            if (_breakdownFactor <= 0) return false;
            for (int k = 0; k < c.Serials.Length; k++)
            {
                FleetUnit unit = _fleet.Unit(c.Serials[k]);
                if (unit == null) continue;
                double chance = ConvoyHazards.BreakdownChance(unit.Condition, leg.Road, km, LoadFraction(unit.Definition, c.UnitLoadKg[k]), _breakdownFactor * unit.BreakdownFactor);
                if (rng.NextDouble() < chance)
                {
                    Breakdown(c, unit, leg, rng);
                    return true;
                }
            }

            return false;
        }

        private void Ambush(Convoy c, RouteEdgeState leg, DeterministicRandom rng)
        {
            double protection = ConvoyHazards.Protection(_fleet, c);
            double intensity = ConvoyHazards.Intensity(rng.NextDouble(), leg.Definition.SectorThreat, leg.Activity);
            double firepower = ConvoyHazards.Firepower(_fleet, c.Serials, intensity, _fireFactor);
            EscortOutcome outcome = ConvoyHazards.Outcome(firepower, intensity);
            double shortfall = ConvoyHazards.Shortfall(firepower, intensity);
            double factor = ConvoyHazards.HaltFactor(outcome);
            double halt = Math.Max(1, Math.Round(rng.Range(ConvoyHazards.MinContactMinutes, ConvoyHazards.MaxContactMinutes) * factor));
            var escorts = new StringBuilder();
            var spent = new List<ConvoyLoad>();
            var dry = new StringBuilder();
            if (outcome != EscortOutcome.Unescorted) Engage(c, intensity, firepower, escorts, spent, dry);
            var lost = new StringBuilder();
            _plundered.Clear();
            double lostKg = outcome == EscortOutcome.Repelled ? 0 : Plunder(c, rng, (1 - protection) * shortfall, lost);
            var damage = new StringBuilder();
            string crippled = null;
            for (int k = 0; k < c.Serials.Length; k++)
            {
                FleetUnit unit = _fleet.Unit(c.Serials[k]);
                if (unit == null) continue;
                bool wasServiceable = !unit.Unserviceable;
                double hit = rng.Range(ConvoyHazards.MinDamage, ConvoyHazards.MaxDamage) * (1 - Math.Max(0, Math.Min(1, unit.Definition.Armor))) * factor;
                double applied = _fleet.Damage(unit, hit);
                if (applied > 0.005) Append(damage, unit.Callsign + " −" + FleetSystem.Percent(applied));
                if (wasServiceable && unit.Unserviceable && crippled == null) crippled = unit.Callsign;
            }

            bool wreck = rng.NextDouble() < ConvoyHazards.WreckChance * shortfall && leg.Status != RouteStatus.Blocked;
            double wreckMinutes = rng.Range(ConvoyHazards.MinWreckMinutes, ConvoyHazards.MaxWreckMinutes);
            c.Halt = ConvoyHalt.Contact;
            c.HaltMinutes = c.HaltTotal = Math.Min(ConvoyState.MaxHaltMinutes, halt);
            c.Ambushes++;
            _state.TotalAmbushes++;
            if (outcome == EscortOutcome.Repelled)
            {
                _state.TotalRepelled++;
                Context.Counters.Increment(LogisticsCounters.EscortRepelled);
            }
            else if (outcome == EscortOutcome.Contained)
            {
                _state.TotalContained++;
                Context.Counters.Increment(LogisticsCounters.EscortContained);
            }

            bool towing = crippled != null && !c.Towing;
            if (crippled != null) c.Towing = true;
            _state.Touch();
            Context.Counters.Increment(LogisticsCounters.ConvoyAmbushes);
            var sb = new StringBuilder("CONTACTO: ").Append(c.Label).Append(" EMBOSCADO EN ").Append(leg.Definition.Name).Append(" A ")
                .Append(Km(Math.Max(0, Math.Min(leg.Definition.DistanceKm, c.LegKm)))).Append(" KM DE ").Append(c.At.Callsign);
            string consumption = spent.Count > 0 ? ": CONSUMO " + LoadsText(spent) : string.Empty;
            if (outcome == EscortOutcome.Repelled)
            {
                sb.Append(". LA ESCOLTA (").Append(escorts).Append(") RECHAZA EL ATAQUE SIN PÉRDIDA DE CARGA").Append(consumption);
            }
            else
            {
                if (outcome == EscortOutcome.Contained)
                {
                    sb.Append(". LA ESCOLTA (").Append(escorts).Append(") CONTIENE EL ATAQUE, ").Append(FleetSystem.Percent(1 - shortfall)).Append(" DETENIDO")
                        .Append(consumption).Append(". ");
                }
                else
                {
                    sb.Append(" SIN ESCOLTA. ");
                }

                sb.Append(lost.Length > 0 ? "PERDIDOS: " + lost + " (" + FleetSystem.Tonnes(lostKg) + ")" : "SIN PÉRDIDA DE CARGA");
            }

            if (dry.Length > 0) sb.Append(". SIN MUNICIÓN: ").Append(dry).Append(", SIN CAPACIDAD DE ESCOLTA HASTA REMUNICIONAR");
            if (damage.Length > 0) sb.Append(". DAÑOS DE CHASIS: ").Append(damage);
            if (towing) sb.Append(". ").Append(crippled).Append(" INUTILIZADO: SIGUE A REMOLQUE, MARCHA REDUCIDA A LA MITAD");
            sb.Append(". DETENIDO ").Append(FleetSystem.Hours(c.HaltMinutes)).Append(" PARA REAGRUPAR");
            if (wreck) sb.Append(". VEHÍCULOS CALCINADOS CORTAN LA VÍA");
            Report(LogChannel.Logistics, Precedence.Immediate, sb.ToString());
            var mark = new StringBuilder(c.Label).Append(" EMBOSCADO EN ").Append(leg.Definition.Name);
            if (outcome == EscortOutcome.Repelled) mark.Append(": RECHAZADO POR LA ESCOLTA");
            else if (lostKg > 0) mark.Append(": PERDIDOS ").Append(FleetSystem.Tonnes(lostKg));
            else mark.Append(": SIN PÉRDIDA DE CARGA");
            if (crippled != null) mark.Append(" · ").Append(crippled).Append(" INUTILIZADO");
            double at = MapGeometry.RouteFraction(c);
            MapIncidents.Record(Context, MapIncidentKind.Ambush, MapGeometry.Of(c), leg.Definition.Id, string.Empty, mark.ToString(), Precedence.Immediate);
            RouteIncidents.Sighting(Context, _network, leg, ConvoyHazards.AmbushActivity, at, false);
            if (wreck) RouteIncidents.Block(Context, _network, leg, wreckMinutes, RouteNetworkState.WreckCause, at);

            // Salvamento en ruta (0.0.38): parte de la carga perdida queda dispersa en la cuneta.
            if (_plundered.Count > 0) SalvageSites.Record(Context, SalvageSource.Ambush, leg, at, c.Label + " EMBOSCADO", _plundered);
        }

        /// <summary>Carga perdida en la última emboscada (para el salvamento en ruta).</summary>
        private readonly List<ConvoyLoad> _plundered = new List<ConvoyLoad>();

        /// <summary>
        /// Fuego de la escolta: cada unidad armada gasta las cajas que pide el contacto, en
        /// proporción a la parte del ataque que le toca (intensidad / potencia, hasta 1), al menos una.
        /// </summary>
        private void Engage(Convoy c, double intensity, double firepower, StringBuilder names, List<ConvoyLoad> spent, StringBuilder dry)
        {
            double share = firepower > 1e-9 ? Math.Min(1, intensity / firepower) : 0;
            for (int k = 0; k < c.Serials.Length; k++)
            {
                FleetUnit unit = _fleet.Unit(c.Serials[k]);
                if (ConvoyHazards.UnitFirepower(unit, intensity, _fireFactor) <= 1e-9) continue;
                EscortProfile profile = unit.Definition.Escort;
                double want = Math.Max(1, Math.Ceiling(ConvoyHazards.BoxesFor(profile, intensity) * share - 1e-9));
                double used = _fleet.Expend(unit, want);
                Append(names, unit.Callsign);
                if (used > 1e-9)
                {
                    c.EscortBoxes += used;
                    _state.TotalEscortBoxes += used;
                    ConvoyState.AddTo(_state.Expended, profile.Ammo, used);
                    ConvoyState.AddTo(spent, profile.Ammo, used);
                    Context.Counters.Add(LogisticsCounters.EscortBoxes, used);
                }

                if (!unit.Armed) Append(dry, unit.Callsign);
            }
        }

        private string LoadsText(List<ConvoyLoad> loads)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < loads.Count; i++) Append(sb, ConvoyPlanner.AmountText(_state.Catalog, loads[i].Item, loads[i].Amount));
            return sb.ToString();
        }

        /// <summary>Pérdida de carga de una emboscada sin escolta: fracción aleatoria de cada línea que viaja. Devuelve los kg perdidos.</summary>
        private double Plunder(Convoy c, DeterministicRandom rng, double scale, StringBuilder text)
        {
            List<ConvoyLoad> aboard = c.Aboard;
            if (aboard.Count == 0 || scale <= 0) return 0;
            GameCatalog catalog = _state.Catalog;
            ItemCatalog items = catalog.Items;
            bool outbound = c.Phase != ConvoyPhase.Return;
            double lostKg = 0;
            for (int i = aboard.Count - 1; i >= 0; i--)
            {
                ConvoyLoad line = aboard[i];
                double fraction = rng.Range(ConvoyHazards.MinLoss, ConvoyHazards.MaxLoss) * scale;
                double rounding = rng.NextDouble();
                CargoDefinition packing = catalog.CargoOf(line.Item);
                bool liquid = packing != null && packing.Liquid;
                double lost = line.Amount * fraction;
                lost = liquid ? Math.Floor(lost * 10) / 10 : Math.Floor(lost + rounding);
                lost = Math.Max(0, Math.Min(line.Amount, lost));
                if (lost <= 1e-9) continue;
                ItemDefinition def = items[line.Item];
                double kg = lost * def.UnitMassKg;
                if (outbound && liquid && c.TareKg > 1e-9 && c.Liters > 1e-9)
                {
                    // Los bidones perdidos se van con su combustible (la cisterna no tiene tara).
                    double tare = Math.Min(c.TareKg, c.TareKg * lost / c.Liters);
                    c.TareKg -= tare;
                    kg += tare;
                }

                double left = line.Amount - lost;
                if (left <= 1e-9) aboard.RemoveAt(i);
                else aboard[i] = new ConvoyLoad(line.Item, left);
                if (outbound)
                {
                    if (liquid) c.Liters = Math.Max(0, c.Liters - lost);
                    else if (def.Category == ItemCategory.Cargo) c.Pallets = Math.Max(0, c.Pallets - lost);
                }

                ConvoyState.AddTo(c.Lost, line.Item, lost);
                ConvoyState.AddTo(_state.Lost, line.Item, lost);
                _state.Custody.Lose(line.Item, lost);
                ConvoyState.AddTo(_plundered, line.Item, lost);
                lostKg += kg;
                text.Insert(0, ConvoyPlanner.AmountText(catalog, line.Item, lost) + (text.Length > 0 ? ", " : string.Empty));
            }

            Unload(c, lostKg, outbound);
            bool first = c.LostKg <= 1e-9;
            c.LostKg += lostKg;
            _state.TotalLostKg += lostKg;
            if (lostKg > 0) Context.Counters.Add(LogisticsCounters.ConvoyLostKg, lostKg);
            if (lostKg > 0 && first) Context.Counters.Increment(LogisticsCounters.ConvoysHit);
            return lostKg;
        }

        private void Breakdown(Convoy c, FleetUnit unit, RouteEdgeState leg, DeterministicRandom rng)
        {
            int cause = rng.NextInt(ConvoyHazards.BreakdownCauses.Length);
            bool severe = rng.NextDouble() < ConvoyHazards.SevereChance;
            double minutes = rng.Range(ConvoyHazards.MinRepairMinutes, ConvoyHazards.MaxRepairMinutes);
            bool withParts = UseParts(c);
            if (withParts) minutes *= ConvoyHazards.PartsRepairFactor;
            minutes = Math.Max(1, Math.Round(minutes));
            double damage = severe ? _fleet.Damage(unit, ConvoyHazards.SevereDamage) : 0;
            bool towing = severe && !c.Towing;
            if (severe) c.Towing = true;
            c.Halt = ConvoyHalt.Repair;
            c.HaltMinutes = c.HaltTotal = Math.Min(ConvoyState.MaxHaltMinutes, minutes);
            c.Breakdowns++;
            _state.TotalBreakdowns++;
            _state.Touch();
            Context.Counters.Increment(LogisticsCounters.ConvoyBreakdowns);
            var sb = new StringBuilder(c.Label).Append(": ").Append(severe ? "AVERÍA GRAVE EN " : "AVERÍA EN ").Append(unit.Callsign).Append(" (")
                .Append(ConvoyHazards.BreakdownCauses[cause]).Append(") EN ").Append(leg.Definition.Name);
            if (severe) sb.Append(". CHASIS −").Append(FleetSystem.Percent(damage));
            sb.Append(withParts ? ". REPARACIÓN EN RUTA CON " + Count(ConvoyHazards.RepairParts) + " LOTES DE REPUESTOS DE LA CARGA: " : ". REPARACIÓN EN RUTA: ")
                .Append(FleetSystem.Hours(c.HaltMinutes));
            if (severe) sb.Append(towing ? ". SIGUE A REMOLQUE, MARCHA DEL CONVOY REDUCIDA A LA MITAD" : ". SIGUE A REMOLQUE");
            Report(LogChannel.Logistics, Precedence.Priority, sb.ToString());
            MapIncidents.Record(Context, MapIncidentKind.Breakdown, MapGeometry.Of(c), leg.Definition.Id, string.Empty,
                c.Label + ": " + (severe ? "AVERÍA GRAVE EN " : "AVERÍA EN ") + unit.Callsign + " EN " + leg.Definition.Name + ", " + FleetSystem.Hours(c.HaltMinutes) + " DE REPARACIÓN",
                Precedence.Priority);
        }

        /// <summary>Consume repuestos de la carga que viaja para la reparación en ruta. Falso si no lleva bastantes.</summary>
        private bool UseParts(Convoy c)
        {
            ItemId parts;
            if (!_state.Catalog.Items.TryGet(ItemKeys.SpareParts, out parts)) return false;
            List<ConvoyLoad> aboard = c.Aboard;
            for (int i = 0; i < aboard.Count; i++)
            {
                if (aboard[i].Item.Index != parts.Index || aboard[i].Amount + 1e-9 < ConvoyHazards.RepairParts) continue;
                double left = aboard[i].Amount - ConvoyHazards.RepairParts;
                if (left <= 1e-9) aboard.RemoveAt(i);
                else aboard[i] = new ConvoyLoad(parts, left);
                Unload(c, ConvoyHazards.RepairParts * _state.Catalog.Items[parts].UnitMassKg, c.Phase != ConvoyPhase.Return);
                c.PartsUsed += ConvoyHazards.RepairParts;
                _state.TotalPartsUsed += ConvoyHazards.RepairParts;
                _state.Custody.Use(parts, ConvoyHazards.RepairParts);
                return true;
            }

            return false;
        }

        /// <summary>Descuenta masa de la carga que viaja: reparto proporcional entre unidades y masa de ida.</summary>
        private static void Unload(Convoy c, double kg, bool outbound)
        {
            if (kg <= 1e-9) return;
            double total = 0;
            for (int k = 0; k < c.UnitLoadKg.Length; k++) total += c.UnitLoadKg[k];
            double ratio = total > 1e-9 ? Math.Max(0, Math.Min(1, (total - kg) / total)) : 0;
            for (int k = 0; k < c.UnitLoadKg.Length; k++) c.UnitLoadKg[k] *= ratio;
            if (outbound) c.MassKg = Math.Max(0, c.MassKg - kg);
        }

        /// <summary>Fracción de carga de una unidad [0, 1] (las cisternas por litros a la densidad del gasóleo).</summary>
        internal static double LoadFraction(VehicleDefinition def, double kg)
        {
            if (def.PayloadKg <= 0) return 0;
            double capacity = def.Cargo == CargoRestriction.LiquidOnly ? def.PayloadKg * ConvoyPlanner.FuelDensity : def.PayloadKg;
            return Math.Max(0, Math.Min(1, kg / capacity));
        }

        /// <summary>Cuenta atrás de la detención por contacto o avería. Devuelve true mientras siga detenido.</summary>
        private bool Hold(Convoy c)
        {
            if (!c.Holding) return false;
            c.HaltMinutes = Math.Max(0, c.HaltMinutes - 1);
            if (c.HaltMinutes > 1e-9) return true;
            bool contact = c.Halt == ConvoyHalt.Contact;
            c.Halt = ConvoyHalt.None;
            c.HaltMinutes = 0;
            c.HaltTotal = 0;
            _state.Touch();
            TextComposer t = c.AddLabel(Draft()).Add(contact ? " REAGRUPADO TRAS EL CONTACTO" : " REPARADO EN RUTA").Add(": REANUDA LA MARCHA");
            if (c.Leg != null) t.Add(" POR ").Add(c.Leg.Definition.Name);
            else t.Add(" DESDE ").Add(c.At.Callsign);
            Report(LogChannel.Logistics, Precedence.Routine, t.Add(c.Towing ? " CON UNIDADES A REMOLQUE" : string.Empty));
            return false;
        }

        /// <summary>El mismo texto que <see cref="IncidentsText"/>, compuesto sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddIncidentsText(TextComposer into, Convoy c)
        {
            if (c == null) return into;
            int start = into.Length;
            if (c.Ambushes > 0) into.Add(c.Ambushes).Add(c.Ambushes == 1 ? " EMBOSCADA" : " EMBOSCADAS");
            if (c.Breakdowns > 0) into.Add(into.Length > start ? ", " : string.Empty).Add(c.Breakdowns).Add(c.Breakdowns == 1 ? " AVERÍA" : " AVERÍAS");
            if (c.LostKg > 1e-6) FleetSystem.AddTonnes(into.Add(into.Length > start ? ", " : string.Empty), c.LostKg).Add(" PERDIDOS");
            if (c.PartsUsed > 1e-6) AddCount(into.Add(into.Length > start ? ", " : string.Empty), c.PartsUsed).Add(" LOTES DE REPUESTOS EN REPARACIONES");
            if (c.EscortBoxes > 1e-6)
                AddCount(into.Add(into.Length > start ? ", " : string.Empty), c.EscortBoxes).Add(c.EscortBoxes < 1.5 ? " CAJA DE MUNICIÓN DE ESCOLTA" : " CAJAS DE MUNICIÓN DE ESCOLTA");
            return into;
        }

        /// <summary>"1 EMBOSCADA, 2 AVERÍAS, 640 KG PERDIDOS, 3 CAJAS DE MUNICIÓN DE ESCOLTA" (vacío si el convoy no tuvo incidencias).</summary>
        public static string IncidentsText(Convoy c)
        {
            if (c == null) return string.Empty;
            var sb = new StringBuilder();
            if (c.Ambushes > 0) sb.Append(c.Ambushes).Append(c.Ambushes == 1 ? " EMBOSCADA" : " EMBOSCADAS");
            if (c.Breakdowns > 0) sb.Append(sb.Length > 0 ? ", " : string.Empty).Append(c.Breakdowns).Append(c.Breakdowns == 1 ? " AVERÍA" : " AVERÍAS");
            if (c.LostKg > 1e-6) sb.Append(sb.Length > 0 ? ", " : string.Empty).Append(FleetSystem.Tonnes(c.LostKg)).Append(" PERDIDOS");
            if (c.PartsUsed > 1e-6) sb.Append(sb.Length > 0 ? ", " : string.Empty).Append(Count(c.PartsUsed)).Append(" LOTES DE REPUESTOS EN REPARACIONES");
            if (c.EscortBoxes > 1e-6) sb.Append(sb.Length > 0 ? ", " : string.Empty).Append(Count(c.EscortBoxes)).Append(c.EscortBoxes < 1.5 ? " CAJA DE MUNICIÓN DE ESCOLTA" : " CAJAS DE MUNICIÓN DE ESCOLTA");
            return sb.ToString();
        }
    }
}
