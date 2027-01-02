using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Evacuation
{
    /// <summary>Resultado de una operación de evacuación (0.0.54).</summary>
    public enum EvacuationOutcome : byte
    {
        /// <summary>Todo lo del plan fuera; el sector sigue en manos de su guarnición.</summary>
        Completed = 0,

        /// <summary>Evacuación total terminada y sector cedido.</summary>
        Ceded = 1,

        /// <summary>El sector cayó a mitad de la operación: lo que salió, salvado; el resto, perdido.</summary>
        Interrupted = 2,

        /// <summary>Suspendida por el mando: lo que ya iba en marcha sigue hasta Base Central.</summary>
        Suspended = 3,
    }

    /// <summary>Operación de evacuación en curso en un sector (0.0.54).</summary>
    public sealed class EvacuationOperation
    {
        internal EvacuationOperation(int id, FrontSector sector, EvacuationPlanDefinition plan, int items)
        {
            Id = id;
            Sector = sector;
            Plan = plan;
            Keep = plan.Depot ? new double[items] : null;
        }

        public int Id { get; }

        public FrontSector Sector { get; }

        public EvacuationPlanDefinition Plan { get; }

        /// <summary>Minuto de campaña de la orden.</summary>
        public long OrderedAt { get; internal set; }

        /// <summary>Minuto de campaña en que sale el próximo escalón.</summary>
        public long NextEchelon { get; internal set; }

        /// <summary>Escalones en marcha (la retaguardia cuenta como uno).</summary>
        public int Echelons { get; internal set; }

        /// <summary>Escuadras en marcha hacia Base Central.</summary>
        public int Squads { get; internal set; }

        /// <summary>Escuadras de armas de dotación en marcha (sus armas vuelven al parque).</summary>
        public int Heavy { get; internal set; }

        /// <summary>Hombres en marcha hacia Base Central.</summary>
        public int Men { get; internal set; }

        /// <summary>Escuadras en formación para el sector disueltas al ordenar.</summary>
        public int Disbanded { get; internal set; }

        public int Killed { get; internal set; }

        public int Evacuated { get; internal set; }

        public int Wounded { get; internal set; }

        /// <summary>Kilos del depósito al ordenar que el plan saca (sin la reserva de combate).</summary>
        public double StartKg { get; internal set; }

        /// <summary>Kilos sacados a Base Central.</summary>
        public double LiftedKg { get; internal set; }

        /// <summary>Unidades sacadas a Base Central (cajas, litros, repuestos…).</summary>
        public double LiftedUnits { get; internal set; }

        /// <summary>Cajas de munición sacadas.</summary>
        public double LiftedBoxes { get; internal set; }

        /// <summary>Kilos de capacidad de transporte acumulados y aún sin cargar.</summary>
        public double Credit { get; internal set; }

        /// <summary>Unidades de cada artículo que se dejan en el depósito (reserva de combate; null sin depósito).</summary>
        internal double[] Keep { get; }

        /// <summary>El depósito ya no tiene nada que sacar (o Base Central no admite lo que queda).</summary>
        public bool DepotDone { get; internal set; }

        /// <summary>Base Central sin capacidad para parte de lo que quedaba.</summary>
        public bool Blocked { get; internal set; }

        /// <summary>No queda escuadra del alcance en el sector (la retaguardia incluida).</summary>
        public bool SquadsDone { get; internal set; }

        /// <summary>La retaguardia ya salió.</summary>
        public bool RearguardOut { get; internal set; }

        /// <summary>Cesión ordenada: el sector cae en el minuto siguiente.</summary>
        public bool CedeOrdered { get; internal set; }

        /// <summary>El plan está sacando el depósito.</summary>
        public bool LiftingDepot => Plan.Depot && !DepotDone;

        /// <summary>Kilos que el plan aún tiene que sacar (aproximado al día del depósito).</summary>
        public double Progress => !Plan.Depot ? 1 : DepotDone ? 1 : StartKg <= 1e-9 ? 1 : Math.Min(1, LiftedKg / StartKg);
    }

    /// <summary>Operación de evacuación cerrada, para el registro del panel y el guardado.</summary>
    public sealed class EvacuationRecord
    {
        public string Sector { get; internal set; }

        public string Plan { get; internal set; }

        public EvacuationOutcome Outcome { get; internal set; }

        public long Ordered { get; internal set; }

        public long Resolved { get; internal set; }

        public int Squads { get; internal set; }

        public int Men { get; internal set; }

        public int Killed { get; internal set; }

        public int Evacuated { get; internal set; }

        public int Wounded { get; internal set; }

        public double Kg { get; internal set; }

        public double Boxes { get; internal set; }
    }

    /// <summary>Previsión de un plan sobre un sector (para la orden y el panel).</summary>
    public struct EvacuationForecast
    {
        /// <summary>Kilos del depósito que el plan sacaría (sin la reserva de combate).</summary>
        public double DepotKg;

        /// <summary>Minutos de la saca del depósito.</summary>
        public double LiftMinutes;

        /// <summary>Escuadras del alcance (en posición, en descanso o de camino).</summary>
        public int Squads;

        /// <summary>De ellas, de armas de dotación.</summary>
        public int Heavy;

        /// <summary>Hombres de esas escuadras.</summary>
        public int Men;

        /// <summary>Minutos hasta la salida del último escalón.</summary>
        public double EchelonMinutes;

        /// <summary>Minutos de la operación completa (lo que más tarde).</summary>
        public double TotalMinutes;

        /// <summary>Probabilidad de baja por hombre de un escalón con el estado actual.</summary>
        public double Loss;

        /// <summary>El plan no tiene nada que hacer en el sector.</summary>
        public bool Nothing => DepotKg <= 1e-6 && Squads == 0;
    }

    /// <summary>
    /// Evacuaciones de los sectores (0.0.54): operaciones en curso, registro de las cerradas y totales.
    /// Publica <see cref="ISectorEvacuation"/> para que la logística no reponga un puesto cuyo depósito
    /// se está sacando. Lo mueve <see cref="EvacuationSystem"/>; las órdenes, <see cref="OrderEvacuationCommand"/>
    /// y <see cref="SuspendEvacuationCommand"/>.
    /// </summary>
    public sealed class EvacuationState : ISaveParticipant, IStateHashContributor, ISectorEvacuation
    {
        public const string Callsign = "MANDO DEL PERÍMETRO";

        public const string RandomStream = "cmb.evacuation";

        public const int HistoryCap = 30;

        private readonly List<EvacuationOperation> _operations = new List<EvacuationOperation>();
        private readonly List<EvacuationRecord> _history = new List<EvacuationRecord>();
        private int[] _liftOrder;

        public EvacuationState(GameCatalog catalog, PerimeterState perimeter, GarrisonState garrison, SectorIntegrityState integrity)
        {
            Catalog = catalog;
            Perimeter = perimeter;
            Garrison = garrison;
            Integrity = integrity;
        }

        public GameCatalog Catalog { get; }

        public PerimeterState Perimeter { get; }

        public GarrisonState Garrison { get; }

        public SectorIntegrityState Integrity { get; }

        /// <summary>Depósitos de los puestos (lo resuelve el sistema al iniciarse).</summary>
        public ISectorSupply Supply { get; internal set; }

        /// <summary>Parque de Base Central (lo resuelve el sistema al iniciarse).</summary>
        public Stockpile Base { get; internal set; }

        public bool Configured => Catalog != null && Catalog.EvacuationPlans.Count > 0 && Perimeter != null && Garrison != null && Integrity != null;

        public IReadOnlyList<EvacuationOperation> Operations => _operations;

        /// <summary>Operaciones cerradas, la más reciente primero.</summary>
        public IReadOnlyList<EvacuationRecord> History => _history;

        public int NextId { get; internal set; } = 1;

        public int TotalOrdered { get; internal set; }

        public int TotalCompleted { get; internal set; }

        public int TotalCeded { get; internal set; }

        public int TotalInterrupted { get; internal set; }

        public int TotalSuspended { get; internal set; }

        /// <summary>Escuadras replegadas por evacuaciones.</summary>
        public int TotalSquads { get; internal set; }

        /// <summary>Armas de dotación replegadas por evacuaciones.</summary>
        public int TotalHeavy { get; internal set; }

        /// <summary>Hombres replegados por evacuaciones.</summary>
        public int TotalMen { get; internal set; }

        public int TotalKilled { get; internal set; }

        public int TotalEvacuated { get; internal set; }

        public int TotalWounded { get; internal set; }

        /// <summary>Kilos sacados de los depósitos a Base Central.</summary>
        public double TotalKg { get; internal set; }

        /// <summary>Cajas de munición sacadas de los depósitos.</summary>
        public double TotalBoxes { get; internal set; }

        public int Revision { get; private set; }

        public void Touch() => Revision++;

        public EvacuationOperation OperationIn(FrontSector s)
        {
            for (int i = 0; i < _operations.Count; i++) if (_operations[i].Sector == s) return _operations[i];
            return null;
        }

        public EvacuationOperation Find(int id)
        {
            for (int i = 0; i < _operations.Count; i++) if (_operations[i].Id == id) return _operations[i];
            return null;
        }

        public bool IsLiftingDepot(SectorDefinition sector)
        {
            for (int i = 0; i < _operations.Count; i++)
            {
                EvacuationOperation op = _operations[i];
                if (op.Sector.Sector == sector) return op.LiftingDepot;
            }

            return false;
        }

        /// <summary>El sector caído se cedió tras su evacuación.</summary>
        public bool IsCeded(FrontSector s)
        {
            SectorIntegrity si = Integrity != null ? Integrity.Of(s) : null;
            return si != null && si.Fallen && si.Ceded;
        }

        // ---------------------------------------------------------------- Reglas

        /// <summary>Escuadra de armas de dotación (todo lo que no son fusileros).</summary>
        public static bool IsHeavy(SquadDefinition d) => d.Kind != SquadKind.Rifle;

        /// <summary>La escuadra entra en el alcance del plan.</summary>
        public static bool InScope(EvacuationScope scope, SquadDefinition d) => scope == EvacuationScope.All || (scope == EvacuationScope.Heavy && IsHeavy(d));

        /// <summary>Orden de salida: morteros, anticarros, ametralladoras pesadas, medias y fusileros.</summary>
        public static int Rank(SquadKind kind)
        {
            switch (kind)
            {
                case SquadKind.Mortar: return 0;
                case SquadKind.AntiTank: return 1;
                case SquadKind.HeavyMachineGun: return 2;
                case SquadKind.MachineGun: return 3;
                default: return 4;
            }
        }

        /// <summary>Escuadra que un escalón puede sacar: en posición, en descanso o de camino al sector, fuera de una operación.</summary>
        public static bool Leaves(Squad q) => (q.Status == SquadStatus.Posted || q.Status == SquadStatus.Resting || q.Status == SquadStatus.Moving) && !q.InOperation;

        /// <summary>Probabilidad de baja por hombre de un escalón: entera en rojo, la mitad en ámbar, nada en verde.</summary>
        /// <summary>
        /// Siguiente escuadra en salir con el alcance del plan: la de arma de menor rango (morteros
        /// primero, fusileros los últimos) y, a igualdad, la de menor número. Cuenta los fusileros que
        /// quedan en el alcance (la retaguardia sale con ellos).
        /// </summary>
        public static Squad NextOut(FrontSector f, EvacuationScope scope, out int rifles)
        {
            Squad next = null;
            rifles = 0;
            if (f == null || scope == EvacuationScope.None) return null;
            for (int i = 0; i < f.Squads.Count; i++)
            {
                Squad q = f.Squads[i];
                if (!Leaves(q) || !InScope(scope, q.Definition)) continue;
                if (q.Definition.Kind == SquadKind.Rifle) rifles++;
                if (next == null) next = q;
                else
                {
                    int a = Rank(q.Definition.Kind), b = Rank(next.Definition.Kind);
                    if (a < b || (a == b && q.Id < next.Id)) next = q;
                }
            }

            return next;
        }

        /// <summary>Con solo la retaguardia en el sector: los fusileros que quedan ya no salen por escalones.</summary>
        public static bool RearguardOnly(EvacuationPlanDefinition plan, Squad next, int rifles)
            => next != null && plan.Withdraw == EvacuationScope.All && next.Definition.Kind == SquadKind.Rifle && rifles <= plan.Rearguard;

        public static double LossOf(EvacuationPlanDefinition plan, SectorStatus status)
        {
            if (plan == null || plan.PressureLoss <= 0) return 0;
            return status >= SectorStatus.Red ? plan.PressureLoss : status == SectorStatus.Amber ? plan.PressureLoss * 0.5 : 0;
        }

        /// <summary>Estado del sector para las reglas de la evacuación (el de la integridad si está en servicio).</summary>
        public SectorStatus StatusOf(FrontSector s)
        {
            SectorIntegrity si = Integrity != null && Integrity.Active ? Integrity.Of(s) : null;
            return si != null ? si.Status : s.Status;
        }

        /// <summary>
        /// Orden de saca del depósito: munición (cajas), repuestos, combustible y el resto; dentro de cada
        /// clase, el del catálogo. Se calcula una vez.
        /// </summary>
        internal int[] LiftOrder
        {
            get
            {
                if (_liftOrder != null) return _liftOrder;
                ItemCatalog items = Catalog.Items;
                var list = new List<int>(items.Count);
                for (int i = 0; i < items.Count; i++) list.Add(i);
                list.Sort((a, b) =>
                {
                    int ca = LiftClass(items[a]), cb = LiftClass(items[b]);
                    return ca != cb ? ca.CompareTo(cb) : a.CompareTo(b);
                });
                _liftOrder = list.ToArray();
                return _liftOrder;
            }
        }

        public static int LiftClass(ItemDefinition item)
        {
            if (item.StorageClass == StorageClass.Munitions || item.Category == ItemCategory.Ammunition) return 0;
            if (item.Category == ItemCategory.Parts) return 1;
            if (item.Category == ItemCategory.Fuel) return 2;
            return 3;
        }

        /// <summary>Munición de la reserva de combate (cajas).</summary>
        public static bool IsAmmo(ItemDefinition item) => LiftClass(item) == 0;

        /// <summary>Masa de una unidad para la capacidad de transporte (0,1 kg como poco).</summary>
        public static double MassOf(ItemDefinition item) => Math.Max(0.1, item.UnitMassKg);

        /// <summary>Artículo que se carga por unidades enteras (no a granel en litros o kilos).</summary>
        public static bool Whole(ItemDefinition item) => item.Unit != "L" && item.Unit != "kg";

        /// <summary>Unidades que la reserva de combate del plan deja del artículo con las existencias dadas.</summary>
        public static double KeepOf(EvacuationPlanDefinition plan, ItemDefinition item, double stock)
        {
            if (plan.AmmoReserve <= 0 || !IsAmmo(item)) return 0;
            return Math.Floor(stock * plan.AmmoReserve + 1e-9);
        }

        /// <summary>Previsión del plan en el sector con el depósito y la guarnición de este momento.</summary>
        public EvacuationForecast Forecast(EvacuationPlanDefinition plan, FrontSector s)
        {
            var f = new EvacuationForecast();
            if (plan == null || s == null) return f;
            if (plan.Depot)
            {
                Stockpile depot = Supply != null && !s.Fallen ? Supply.DepotOf(s.Sector) : null;
                if (depot != null)
                {
                    ItemCatalog items = Catalog.Items;
                    for (int i = 0; i < items.Count; i++)
                    {
                        var id = new ItemId(i);
                        double stock = depot.Get(id);
                        if (stock <= 1e-9) continue;
                        ItemDefinition item = items[i];
                        double take = stock - KeepOf(plan, item, stock);
                        if (take > 1e-9) f.DepotKg += take * MassOf(item);
                    }
                }

                f.LiftMinutes = plan.LiftKgPerHour > 0 ? Math.Ceiling(f.DepotKg / plan.LiftKgPerHour * 60) : 0;
            }

            if (plan.Withdraw != EvacuationScope.None)
            {
                for (int i = 0; i < s.Squads.Count; i++)
                {
                    Squad q = s.Squads[i];
                    if (!Leaves(q) || !InScope(plan.Withdraw, q.Definition)) continue;
                    f.Squads++;
                    if (IsHeavy(q.Definition)) f.Heavy++;
                    f.Men += q.Present;
                }

                int rear = plan.Withdraw == EvacuationScope.All ? Math.Min(plan.Rearguard, f.Squads - f.Heavy) : 0;
                int echelons = f.Squads - rear + (rear > 0 ? 1 : 0);
                f.EchelonMinutes = echelons * plan.EchelonMinutes;
                // La retaguardia sale con el depósito fuera.
                if (rear > 0) f.EchelonMinutes = Math.Max(f.EchelonMinutes, Math.Ceiling(f.LiftMinutes / plan.EchelonMinutes) * plan.EchelonMinutes + plan.EchelonMinutes);
            }

            f.TotalMinutes = Math.Max(f.LiftMinutes, f.EchelonMinutes);
            f.Loss = LossOf(plan, StatusOf(s));
            return f;
        }

        public static string Kg(double kg)
        {
            kg = Math.Max(0, kg);
            return kg >= 1000 ? (kg / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " T" : Math.Round(kg).ToString("0", CultureInfo.InvariantCulture) + " KG";
        }

        public static string Count(double v) => Math.Round(Math.Max(0, v)).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Kg"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddKg(TextComposer into, double kg)
        {
            kg = Math.Max(0, kg);
            return kg >= 1000 ? into.Add(kg / 1000, "0.0").Add(" T") : into.Add(Math.Round(kg), "0").Add(" KG");
        }

        /// <summary>El mismo texto que <see cref="Count"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddCount(TextComposer into, double v) => into.Add(Math.Round(Math.Max(0, v)), "0");

        public static string OutcomeText(EvacuationOutcome o)
        {
            switch (o)
            {
                case EvacuationOutcome.Completed: return "TERMINADA";
                case EvacuationOutcome.Ceded: return "SECTOR CEDIDO";
                case EvacuationOutcome.Interrupted: return "INTERRUMPIDA POR LA CAÍDA";
                default: return "SUSPENDIDA";
            }
        }

        /// <summary>Cláusula del parte de situación ("EVACUACIONES: ZI (TOTAL) 40 %, 3 ESCALONES").</summary>
        public string SitrepClause()
        {
            if (_operations.Count == 0) return string.Empty;
            var sb = new System.Text.StringBuilder("EVACUACIONES EN CURSO: ");
            for (int i = 0; i < _operations.Count; i++)
            {
                EvacuationOperation op = _operations[i];
                if (i > 0) sb.Append(", ");
                sb.Append(op.Sector.Callsign).Append(" (").Append(op.Plan.Short).Append(')');
                if (op.Plan.Depot) sb.Append(" DEPÓSITO ").Append(Math.Round(op.Progress * 100).ToString("0", CultureInfo.InvariantCulture)).Append(" %");
                if (op.Plan.Withdraw != EvacuationScope.None) sb.Append(' ').Append(op.Echelons).Append(op.Echelons == 1 ? " ESCALÓN" : " ESCALONES");
            }

            return sb.ToString();
        }

        // ---------------------------------------------------------------- Cambios (los aplican órdenes y sistema)

        internal EvacuationOperation Open(FrontSector s, EvacuationPlanDefinition plan, long minute)
        {
            var op = new EvacuationOperation(NextId++, s, plan, Catalog.Items.Count)
            {
                OrderedAt = minute,
                NextEchelon = minute + (long)Math.Ceiling(plan.EchelonMinutes),
            };
            _operations.Add(op);
            TotalOrdered++;
            Touch();
            return op;
        }

        internal EvacuationRecord Close(EvacuationOperation op, EvacuationOutcome outcome, long minute)
        {
            _operations.Remove(op);
            switch (outcome)
            {
                case EvacuationOutcome.Completed: TotalCompleted++; break;
                case EvacuationOutcome.Ceded: TotalCeded++; break;
                case EvacuationOutcome.Interrupted: TotalInterrupted++; break;
                default: TotalSuspended++; break;
            }

            var r = new EvacuationRecord
            {
                Sector = op.Sector.Callsign, Plan = op.Plan.Short, Outcome = outcome, Ordered = op.OrderedAt, Resolved = minute, Squads = op.Squads, Men = op.Men,
                Killed = op.Killed, Evacuated = op.Evacuated, Wounded = op.Wounded, Kg = op.LiftedKg, Boxes = op.LiftedBoxes,
            };
            _history.Insert(0, r);
            while (_history.Count > HistoryCap) _history.RemoveAt(_history.Count - 1);
            Touch();
            return r;
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.evacuation";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            // Sin operaciones ni historia no hay nada que guardar: el archivo no crece en las partidas sin evacuaciones.
            if (TotalOrdered == 0 && _operations.Count == 0 && _history.Count == 0) return root;
            root.Set("next", NextId).Set("ordered", TotalOrdered).Set("completed", TotalCompleted).Set("ceded", TotalCeded).Set("interrupted", TotalInterrupted)
                .Set("suspended", TotalSuspended).Set("squads", TotalSquads).Set("heavy", TotalHeavy).Set("men", TotalMen).Set("killed", TotalKilled).Set("evacuated", TotalEvacuated)
                .Set("wounded", TotalWounded).Set("kg", TotalKg).Set("boxes", TotalBoxes);
            var ops = new JsonArray();
            for (int i = 0; i < _operations.Count; i++)
            {
                EvacuationOperation op = _operations[i];
                var o = new JsonObject().Set("id", op.Id).Set("sector", op.Sector.Sector.Id).Set("plan", op.Plan.Id).Set("at", op.OrderedAt).Set("next", op.NextEchelon)
                    .Set("echelons", op.Echelons).Set("squads", op.Squads).Set("heavy", op.Heavy).Set("men", op.Men).Set("disbanded", op.Disbanded).Set("killed", op.Killed)
                    .Set("evacuated", op.Evacuated).Set("wounded", op.Wounded).Set("startKg", op.StartKg).Set("kg", op.LiftedKg).Set("units", op.LiftedUnits).Set("boxes", op.LiftedBoxes)
                    .Set("credit", op.Credit).Set("depotDone", op.DepotDone).Set("blocked", op.Blocked).Set("squadsDone", op.SquadsDone).Set("rear", op.RearguardOut).Set("cede", op.CedeOrdered);
                if (op.Keep != null)
                {
                    var keep = new JsonObject();
                    for (int k = 0; k < op.Keep.Length; k++) if (op.Keep[k] > 0) keep.Set(Catalog.Items.KeyOf(new ItemId(k)), op.Keep[k]);
                    o.Set("keep", keep);
                }

                ops.Add(o);
            }

            root.Set("operations", ops);
            var history = new JsonArray();
            for (int i = 0; i < _history.Count; i++)
            {
                EvacuationRecord r = _history[i];
                history.Add(new JsonObject().Set("s", r.Sector).Set("p", r.Plan).Set("o", (int)r.Outcome).Set("a", r.Ordered).Set("b", r.Resolved).Set("q", r.Squads).Set("m", r.Men)
                    .Set("k", r.Killed).Set("e", r.Evacuated).Set("w", r.Wounded).Set("x", r.Kg).Set("c", r.Boxes));
            }

            root.Set("history", history);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            NextId = Math.Max(1, state.GetInt("next", 1));
            TotalOrdered = Math.Max(0, state.GetInt("ordered", 0));
            TotalCompleted = Math.Max(0, state.GetInt("completed", 0));
            TotalCeded = Math.Max(0, state.GetInt("ceded", 0));
            TotalInterrupted = Math.Max(0, state.GetInt("interrupted", 0));
            TotalSuspended = Math.Max(0, state.GetInt("suspended", 0));
            TotalSquads = Math.Max(0, state.GetInt("squads", 0));
            TotalHeavy = Math.Max(0, state.GetInt("heavy", 0));
            TotalMen = Math.Max(0, state.GetInt("men", 0));
            TotalKilled = Math.Max(0, state.GetInt("killed", 0));
            TotalEvacuated = Math.Max(0, state.GetInt("evacuated", 0));
            TotalWounded = Math.Max(0, state.GetInt("wounded", 0));
            TotalKg = Math.Max(0, state.GetDouble("kg", 0));
            TotalBoxes = Math.Max(0, state.GetDouble("boxes", 0));
            _operations.Clear();
            JsonArray ops = state.GetArray("operations", true);
            for (int i = 0; i < ops.Count; i++)
            {
                JsonObject o = ops[i].AsObject();
                FrontSector f = Perimeter != null ? Perimeter.Find(o.GetString("sector", string.Empty)) : null;
                EvacuationPlanDefinition plan;
                int id = o.GetInt("id", 0);
                if (f == null || f.Fallen || Catalog == null || !Catalog.EvacuationPlans.TryGet(o.GetString("plan", string.Empty), out plan) || id <= 0 || Find(id) != null || OperationIn(f) != null)
                {
                    context?.Warn("EVACUACIÓN DESCARTADA AL CARGAR: " + o.GetString("sector", string.Empty));
                    continue;
                }

                var op = new EvacuationOperation(id, f, plan, Catalog.Items.Count)
                {
                    OrderedAt = Math.Max(0, o.GetLong("at", 0)),
                    NextEchelon = Math.Max(0, o.GetLong("next", 0)),
                    Echelons = Math.Max(0, o.GetInt("echelons", 0)),
                    Squads = Math.Max(0, o.GetInt("squads", 0)),
                    Heavy = Math.Max(0, o.GetInt("heavy", 0)),
                    Men = Math.Max(0, o.GetInt("men", 0)),
                    Disbanded = Math.Max(0, o.GetInt("disbanded", 0)),
                    Killed = Math.Max(0, o.GetInt("killed", 0)),
                    Evacuated = Math.Max(0, o.GetInt("evacuated", 0)),
                    Wounded = Math.Max(0, o.GetInt("wounded", 0)),
                    StartKg = Math.Max(0, o.GetDouble("startKg", 0)),
                    LiftedKg = Math.Max(0, o.GetDouble("kg", 0)),
                    LiftedUnits = Math.Max(0, o.GetDouble("units", 0)),
                    LiftedBoxes = Math.Max(0, o.GetDouble("boxes", 0)),
                    Credit = Math.Max(0, o.GetDouble("credit", 0)),
                    DepotDone = o.GetBool("depotDone", false),
                    Blocked = o.GetBool("blocked", false),
                    SquadsDone = o.GetBool("squadsDone", false),
                    RearguardOut = o.GetBool("rear", false),
                    CedeOrdered = o.GetBool("cede", false),
                };
                if (op.Keep != null)
                {
                    JsonObject keep = o.Has("keep") ? o.GetObject("keep") : new JsonObject();
                    for (int k = 0; k < op.Keep.Length; k++) op.Keep[k] = Math.Max(0, keep.GetDouble(Catalog.Items.KeyOf(new ItemId(k)), 0));
                }

                NextId = Math.Max(NextId, id + 1);
                _operations.Add(op);
            }

            _history.Clear();
            JsonArray history = state.GetArray("history", true);
            for (int i = 0; i < history.Count && _history.Count < HistoryCap; i++)
            {
                JsonObject o = history[i].AsObject();
                _history.Add(new EvacuationRecord
                {
                    Sector = o.GetString("s", string.Empty), Plan = o.GetString("p", string.Empty),
                    Outcome = (EvacuationOutcome)Math.Max(0, Math.Min((int)EvacuationOutcome.Suspended, o.GetInt("o", 0))),
                    Ordered = o.GetLong("a", 0), Resolved = o.GetLong("b", 0), Squads = o.GetInt("q", 0), Men = o.GetInt("m", 0), Killed = o.GetInt("k", 0),
                    Evacuated = o.GetInt("e", 0), Wounded = o.GetInt("w", 0), Kg = o.GetDouble("x", 0), Boxes = o.GetDouble("c", 0),
                });
            }

            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(NextId).Add(TotalOrdered).Add(TotalCompleted).Add(TotalCeded).Add(TotalInterrupted).Add(TotalSuspended).Add(TotalSquads).Add(TotalHeavy).Add(TotalMen)
                .Add(TotalKilled).Add(TotalEvacuated).Add(TotalWounded).Add(TotalKg).Add(TotalBoxes).Add(_operations.Count).Add(_history.Count);
            for (int i = 0; i < _operations.Count; i++)
            {
                EvacuationOperation op = _operations[i];
                hasher.Add(op.Id).Add(op.Sector.Sector.Id).Add(op.Plan.Id).Add(op.OrderedAt).Add(op.NextEchelon).Add(op.Echelons).Add(op.Squads).Add(op.Heavy).Add(op.Men).Add(op.Disbanded)
                    .Add(op.Killed).Add(op.Evacuated).Add(op.Wounded).Add(op.StartKg).Add(op.LiftedKg).Add(op.LiftedUnits).Add(op.LiftedBoxes).Add(op.Credit).Add(op.DepotDone).Add(op.Blocked)
                    .Add(op.SquadsDone).Add(op.RearguardOut).Add(op.CedeOrdered);
                if (op.Keep != null) for (int k = 0; k < op.Keep.Length; k++) hasher.Add(op.Keep[k]);
            }

            for (int i = 0; i < _history.Count; i++)
            {
                EvacuationRecord r = _history[i];
                hasher.Add(r.Sector).Add(r.Plan).Add((int)r.Outcome).Add(r.Ordered).Add(r.Resolved).Add(r.Squads).Add(r.Men).Add(r.Killed).Add(r.Evacuated).Add(r.Wounded).Add(r.Kg).Add(r.Boxes);
            }
        }
    }
}
