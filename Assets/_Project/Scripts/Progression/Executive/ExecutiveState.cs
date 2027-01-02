using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Progression.Executive
{
    /// <summary>Situación de una orden ejecutiva para el mando.</summary>
    public enum ExecutiveStatus
    {
        /// <summary>Sin la autorización del Alto Mando que la habilita.</summary>
        Locked = 0,
        /// <summary>Se puede cursar.</summary>
        Ready = 1,
        /// <summary>En vigor.</summary>
        Active = 2,
        /// <summary>Ha cesado y su secuela sigue en vigor; en enfriamiento.</summary>
        Aftermath = 3,
        /// <summary>Ha cesado; en enfriamiento hasta que se pueda volver a cursar.</summary>
        Cooldown = 4,
    }

    /// <summary>Resultado de una orden al Gabinete del Mando.</summary>
    public enum ExecutiveResult
    {
        Ok = 0,
        NotReady = 1,
        Unknown = 2,
        Locked = 3,
        AlreadyActive = 4,
        Cooling = 5,
        NoSlot = 6,
        Exclusive = 7,
        Insufficient = 8,
        NotActive = 9,
    }

    /// <summary>Cómo cesa una orden ejecutiva.</summary>
    public enum ExecutiveEnd
    {
        /// <summary>Cumplida su vigencia.</summary>
        Expired = 0,
        /// <summary>Revocada por el mando.</summary>
        Revoked = 1,
        /// <summary>Caducada por falta de mantenimiento en Base Central.</summary>
        Lapsed = 2,
    }

    /// <summary>Una orden ejecutiva con su ciclo de vigencia, secuela y enfriamiento en la campaña.</summary>
    public sealed class ExecutiveOrder
    {
        internal ExecutiveOrder(ExecutiveOrderDefinition definition, int index)
        {
            Definition = definition;
            Index = index;
            Source = ExecutiveState.SourcePrefix + definition.Id;
            AfterSource = ExecutiveState.AfterPrefix + definition.Id;
        }

        public ExecutiveOrderDefinition Definition { get; }

        public int Index { get; }

        public string Id => Definition.Id;

        public string Abbr => Definition.Abbr;

        public string Name => Definition.Name;

        /// <summary>"JIL (JORNADA INTENSIVA EN LAS LÍNEAS)".</summary>
        public string Title => Definition.Abbr + " (" + Definition.Name + ")";

        public string Source { get; }

        public string AfterSource { get; }

        /// <summary>En vigor.</summary>
        public bool Active { get; internal set; }

        /// <summary>Minuto en que se cursó la última vez (−1 si nunca).</summary>
        public long IssuedAt { get; internal set; } = -1;

        /// <summary>Minuto en que cesa (en vigor) o en que cesó (después).</summary>
        public long Until { get; internal set; } = -1;

        /// <summary>Minuto en que cesa la secuela (−1 si no hay secuela en vigor).</summary>
        public long AfterUntil { get; internal set; } = -1;

        /// <summary>Minuto desde el que se puede volver a cursar (−1 si no está en enfriamiento).</summary>
        public long ReadyAt { get; internal set; } = -1;

        /// <summary>Minuto del siguiente cargo de mantenimiento (−1 si no está en vigor).</summary>
        public long NextUpkeep { get; internal set; } = -1;

        /// <summary>Veces cursada en la campaña.</summary>
        public int Issued { get; internal set; }

        /// <summary>Minutos en vigor en la campaña.</summary>
        public long Minutes { get; internal set; }

        /// <summary>Cómo cesó la última vez.</summary>
        public ExecutiveEnd LastEnd { get; internal set; }

        /// <summary>Ha cesado al menos una vez en la campaña.</summary>
        public bool Ended { get; internal set; }

        /// <summary>Se ha dado parte de su autorización.</summary>
        public bool Announced { get; internal set; }

        public bool InAftermath => AfterUntil >= 0;

        public bool Cooling => ReadyAt >= 0;
    }

    /// <summary>Asiento del diario del Gabinete del Mando.</summary>
    public sealed class ExecutiveEntry
    {
        public long Minute { get; internal set; }

        public string Text { get; internal set; }
    }

    /// <summary>
    /// GABINETE DEL MANDO (0.0.65). Órdenes ejecutivas que el jefe de la retaguardia cursa a demanda:
    /// <list type="bullet">
    /// <item>cada orden tiene vigencia, coste en Base Central al cursarla y, en algunas, mantenimiento a cada hora de
    /// vigencia; si Base Central no lo cubre, la orden caduca;</item>
    /// <item>sus medidas rigen como fuente <c>exo:&lt;id&gt;</c> mientras está en vigor; al cesar (cumplida, revocada o
    /// caducada) entra en vigor su secuela como fuente <c>exs:&lt;id&gt;</c> y empieza el enfriamiento, acortado por
    /// <see cref="StatKeys.ExecutiveCooldown"/>, hasta que se puede volver a cursar;</item>
    /// <item>las plazas del gabinete limitan las órdenes en vigor a la vez (base del catálogo más
    /// <see cref="StatKeys.ExecutiveSlots"/>) y las de un mismo grupo se excluyen entre sí.</item>
    /// </list>
    /// Es estado de campaña: el repliegue estratégico abre la siguiente con el gabinete en blanco.
    /// </summary>
    public sealed class ExecutiveState : IStateHashContributor, ISaveParticipant
    {
        public const string Callsign = "GABINETE DEL MANDO";

        public const string SourcePrefix = "exo:";

        public const string AfterPrefix = "exs:";

        public const int MaxJournal = 16;

        public const int MaxSlots = 6;

        private readonly ModifierRegistry _modifiers;
        private readonly UnlockState _unlocks;
        private readonly List<ExecutiveOrder> _orders = new List<ExecutiveOrder>();
        private readonly Dictionary<string, ExecutiveOrder> _byId = new Dictionary<string, ExecutiveOrder>(StringComparer.Ordinal);
        private readonly List<ExecutiveEntry> _journal = new List<ExecutiveEntry>();

        public ExecutiveState(GameCatalog catalog, EconomyState economy, ModifierRegistry modifiers, UnlockState unlocks)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Economy = economy ?? throw new ArgumentNullException(nameof(economy));
            _modifiers = modifiers;
            _unlocks = unlocks;
            Cabinet = catalog.ExecutiveCabinet;
            for (int i = 0; i < catalog.ExecutiveOrders.Count; i++)
            {
                var o = new ExecutiveOrder(catalog.ExecutiveOrders[i], i);
                _orders.Add(o);
                _byId[o.Id] = o;
            }
        }

        public GameCatalog Catalog { get; }

        public EconomyState Economy { get; }

        public ExecutiveOrderDefinition Cabinet { get; }

        public bool Configured => Catalog.HasExecutive;

        public IReadOnlyList<ExecutiveOrder> Orders => _orders;

        /// <summary>Asientos del diario, del más reciente al más antiguo.</summary>
        public IReadOnlyList<ExecutiveEntry> Journal => _journal;

        /// <summary>Último minuto de campaña tratado por el sistema.</summary>
        public long Now { get; internal set; } = -1;

        public bool Started { get; internal set; }

        public int TotalIssued { get; internal set; }

        public int TotalExpired { get; internal set; }

        public int TotalRevoked { get; internal set; }

        public int TotalLapsed { get; internal set; }

        /// <summary>Cambia con cada orden cursada, cesada, secuela terminada u orden disponible: la presentación lo compara.</summary>
        public long Revision { get; private set; }

        /// <summary>Plazas de orden simultánea: base del gabinete más las obras, hasta <see cref="MaxSlots"/>.</summary>
        public int Slots
        {
            get
            {
                if (Cabinet == null) return 0;
                double extra = _modifiers != null ? _modifiers.Apply(StatKeys.ExecutiveSlots, 0) : 0;
                return Math.Max(1, Math.Min(MaxSlots, Cabinet.Slots + (int)Math.Floor(Math.Max(0, extra) + 1e-9)));
            }
        }

        /// <summary>Factor del enfriamiento (entre 0,25 y 2).</summary>
        public double CooldownFactor => _modifiers != null ? Math.Max(0.25, Math.Min(2, _modifiers.Factor(StatKeys.ExecutiveCooldown))) : 1;

        public int ActiveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _orders.Count; i++) if (_orders[i].Active) n++;
                return n;
            }
        }

        public ExecutiveOrder Find(string id)
        {
            ExecutiveOrder o;
            return id != null && _byId.TryGetValue(id, out o) ? o : null;
        }

        public bool Authorized(ExecutiveOrder o) => o != null && (o.Definition.Unlock.Length == 0 || (_unlocks != null && _unlocks.IsUnlocked(o.Definition.Unlock)));

        public ExecutiveStatus StatusOf(ExecutiveOrder o)
        {
            if (o == null) return ExecutiveStatus.Locked;
            if (o.Active) return ExecutiveStatus.Active;
            if (o.InAftermath) return ExecutiveStatus.Aftermath;
            if (o.Cooling) return ExecutiveStatus.Cooldown;
            return Authorized(o) ? ExecutiveStatus.Ready : ExecutiveStatus.Locked;
        }

        /// <summary>Orden en vigor del mismo grupo de exclusión (null si ninguna).</summary>
        public ExecutiveOrder Rival(ExecutiveOrder o)
        {
            if (o == null || o.Definition.Group.Length == 0) return null;
            for (int i = 0; i < _orders.Count; i++)
            {
                ExecutiveOrder r = _orders[i];
                if (r != o && r.Active && string.Equals(r.Definition.Group, o.Definition.Group, StringComparison.Ordinal)) return r;
            }

            return null;
        }

        /// <summary>Comprueba si se puede cursar la orden ahora; <paramref name="detail"/> da el motivo si no.</summary>
        public ExecutiveResult CanIssue(ExecutiveOrder o, out string detail)
        {
            detail = string.Empty;
            if (!Configured)
            {
                detail = "SIN GABINETE DEL MANDO";
                return ExecutiveResult.NotReady;
            }

            if (o == null)
            {
                detail = "ORDEN NO CATALOGADA";
                return ExecutiveResult.Unknown;
            }

            if (!Authorized(o))
            {
                detail = "SIN AUTORIZACIÓN DEL ALTO MANDO: " + UnlockName(o.Definition.Unlock);
                return ExecutiveResult.Locked;
            }

            if (o.Active)
            {
                detail = "EN VIGOR HASTA " + When(o.Until);
                return ExecutiveResult.AlreadyActive;
            }

            if (o.Cooling)
            {
                detail = "EN ENFRIAMIENTO HASTA " + When(o.ReadyAt);
                return ExecutiveResult.Cooling;
            }

            ExecutiveOrder rival = Rival(o);
            if (rival != null)
            {
                detail = "EXCLUYENTE CON " + rival.Abbr + " EN VIGOR HASTA " + When(rival.Until);
                return ExecutiveResult.Exclusive;
            }

            int slots = Slots;
            if (ActiveCount >= slots)
            {
                detail = "SIN PLAZA EN EL GABINETE: " + ActiveCount + " DE " + slots + " ÓRDENES EN VIGOR";
                return ExecutiveResult.NoSlot;
            }

            ItemBundle cost = o.Definition.Cost;
            if (!cost.IsEmpty && !Economy.Base.CanAfford(cost))
            {
                detail = "BASE CENTRAL NO CUBRE EL COSTE: " + Shortfall(cost);
                return ExecutiveResult.Insufficient;
            }

            return ExecutiveResult.Ok;
        }

        /// <summary>
        /// Como <see cref="CanIssue(ExecutiveOrder, out string)"/>, con el motivo compuesto en <paramref name="detail"/> (0.0.96):
        /// lee lo mismo y en el mismo orden.
        /// </summary>
        public ExecutiveResult CanIssue(ExecutiveOrder o, TextComposer detail)
        {
            if (detail == null) throw new ArgumentNullException(nameof(detail));
            if (!Configured)
            {
                detail.Add("SIN GABINETE DEL MANDO");
                return ExecutiveResult.NotReady;
            }

            if (o == null)
            {
                detail.Add("ORDEN NO CATALOGADA");
                return ExecutiveResult.Unknown;
            }

            if (!Authorized(o))
            {
                detail.Add("SIN AUTORIZACIÓN DEL ALTO MANDO: ").Add(UnlockName(o.Definition.Unlock));
                return ExecutiveResult.Locked;
            }

            if (o.Active)
            {
                AddWhen(detail.Add("EN VIGOR HASTA "), o.Until);
                return ExecutiveResult.AlreadyActive;
            }

            if (o.Cooling)
            {
                AddWhen(detail.Add("EN ENFRIAMIENTO HASTA "), o.ReadyAt);
                return ExecutiveResult.Cooling;
            }

            ExecutiveOrder rival = Rival(o);
            if (rival != null)
            {
                AddWhen(detail.Add("EXCLUYENTE CON ").Add(rival.Abbr).Add(" EN VIGOR HASTA "), rival.Until);
                return ExecutiveResult.Exclusive;
            }

            int slots = Slots;
            if (ActiveCount >= slots)
            {
                detail.Add("SIN PLAZA EN EL GABINETE: ").Add(ActiveCount).Add(" DE ").Add(slots).Add(" ÓRDENES EN VIGOR");
                return ExecutiveResult.NoSlot;
            }

            ItemBundle cost = o.Definition.Cost;
            if (!cost.IsEmpty && !Economy.Base.CanAfford(cost))
            {
                AddShortfall(detail.Add("BASE CENTRAL NO CUBRE EL COSTE: "), cost);
                return ExecutiveResult.Insufficient;
            }

            return ExecutiveResult.Ok;
        }

        /// <summary>Minutos de enfriamiento que tendría la orden si cesara ahora.</summary>
        public long CooldownMinutes(ExecutiveOrder o) => o == null ? 0 : (long)Math.Round(o.Definition.Cooldown * CooldownFactor);

        // ---------------------------------------------------------------- Cambios

        /// <summary>Cursa la orden: cobra el coste y pone sus medidas en vigor. Llamar tras <see cref="CanIssue"/>.</summary>
        internal void Issue(ExecutiveOrder o, long now)
        {
            ExecutiveOrderDefinition d = o.Definition;
            if (!d.Cost.IsEmpty) Economy.Base.TrySpend(d.Cost);
            o.Active = true;
            o.IssuedAt = now;
            o.Until = now + d.Duration;
            o.NextUpkeep = d.Upkeep.IsEmpty ? -1 : now + 60;
            o.Issued++;
            TotalIssued++;
            if (_modifiers != null) _modifiers.SetSource(o.Source, d.Effects);
            Touch();
        }

        /// <summary>Cesa la orden: retira sus medidas, pone en vigor la secuela y abre el enfriamiento.</summary>
        internal void End(ExecutiveOrder o, long now, ExecutiveEnd how)
        {
            ExecutiveOrderDefinition d = o.Definition;
            o.Minutes += Math.Max(0, now - o.IssuedAt);
            o.Active = false;
            o.Until = now;
            o.NextUpkeep = -1;
            o.LastEnd = how;
            o.Ended = true;
            if (_modifiers != null) _modifiers.ClearSource(o.Source);
            if (d.Aftermath > 0 && d.AfterEffects.Count > 0)
            {
                o.AfterUntil = now + d.Aftermath;
                if (_modifiers != null) _modifiers.SetSource(o.AfterSource, d.AfterEffects);
            }

            long cool = CooldownMinutes(o);
            o.ReadyAt = cool > 0 ? now + cool : -1;
            switch (how)
            {
                case ExecutiveEnd.Revoked: TotalRevoked++; break;
                case ExecutiveEnd.Lapsed: TotalLapsed++; break;
                default: TotalExpired++; break;
            }

            Touch();
        }

        /// <summary>Cobra el mantenimiento de la hora. Devuelve false si Base Central no lo cubre (la orden caduca).</summary>
        internal bool Upkeep(ExecutiveOrder o)
        {
            ItemBundle upkeep = o.Definition.Upkeep;
            if (upkeep.IsEmpty) return true;
            if (!Economy.Base.TrySpend(upkeep)) return false;
            o.NextUpkeep += 60;
            return true;
        }

        internal void EndAftermath(ExecutiveOrder o)
        {
            o.AfterUntil = -1;
            if (_modifiers != null) _modifiers.ClearSource(o.AfterSource);
            Touch();
        }

        internal void Release(ExecutiveOrder o)
        {
            o.ReadyAt = -1;
            Touch();
        }

        internal void Note(long minute, string text)
        {
            _journal.Insert(0, new ExecutiveEntry { Minute = minute, Text = text });
            while (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
        }

        internal void Touch() => Revision++;

        // ---------------------------------------------------------------- Textos

        public static string When(long minute)
        {
            long day = Math.Max(0, minute) / 1440;
            long m = Math.Max(0, minute) % 1440;
            return "D+" + day.ToString(CultureInfo.InvariantCulture) + " " + (m / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (m % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>"8 H", "1 H 30 MIN", "45 MIN", "3 DÍAS".</summary>
        public static string Span(long minutes)
        {
            if (minutes <= 0) return "0 MIN";
            if (minutes >= 2880 && minutes % 1440 == 0) return (minutes / 1440).ToString(CultureInfo.InvariantCulture) + " DÍAS";
            long h = minutes / 60, m = minutes % 60;
            if (h == 0) return m.ToString(CultureInfo.InvariantCulture) + " MIN";
            return h.ToString(CultureInfo.InvariantCulture) + " H" + (m > 0 ? " " + m.ToString(CultureInfo.InvariantCulture) + " MIN" : string.Empty);
        }

        /// <summary>El mismo texto que <see cref="When"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddWhen(TextComposer into, long minute)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            long day = Math.Max(0, minute) / 1440;
            long m = Math.Max(0, minute) % 1440;
            return into.Add("D+").Add(day, "0").Add(' ').Add(m / 60, "00").Add(':').Add(m % 60, "00");
        }

        /// <summary>El mismo texto que <see cref="Span"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddSpan(TextComposer into, long minutes)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (minutes <= 0) return into.Add("0 MIN");
            if (minutes >= 2880 && minutes % 1440 == 0) return into.Add(minutes / 1440, "0").Add(" DÍAS");
            long h = minutes / 60, m = minutes % 60;
            if (h == 0) return into.Add(m, "0").Add(" MIN");
            into.Add(h, "0").Add(" H");
            return m > 0 ? into.Add(' ').Add(m, "0").Add(" MIN") : into;
        }

        public string Describe(ItemBundle bundle) => bundle.IsEmpty ? "SIN COSTE" : bundle.Describe(Economy.Catalog);

        /// <summary>El mismo texto que <see cref="Describe"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public TextComposer AddDescribe(TextComposer into, ItemBundle bundle)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return bundle.IsEmpty ? into.Add("SIN COSTE") : bundle.AddDescribe(into, Economy.Catalog);
        }

        /// <summary>El mismo texto que <see cref="Shortfall"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public TextComposer AddShortfall(TextComposer into, ItemBundle bundle)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            int start = into.Length;
            for (int i = 0; i < bundle.Count; i++)
            {
                ItemAmount a = bundle[i];
                double have = Economy.Base.Get(a.Item);
                if (have + 1e-9 >= a.Amount) continue;
                ItemDefinition item = Economy.Catalog[a.Item];
                if (into.Length > start) into.Add(", ");
                AddNumber(AddNumber(into, have).Add(" DE "), a.Amount);
                if (item.Unit.Length > 0) into.Add(' ').AddUpperInvariant(item.Unit);
                into.Add(" DE ").Add(item.Name);
            }

            return into;
        }

        /// <summary>Lo que falta en Base Central para cubrir el paquete.</summary>
        public string Shortfall(ItemBundle bundle)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < bundle.Count; i++)
            {
                ItemAmount a = bundle[i];
                double have = Economy.Base.Get(a.Item);
                if (have + 1e-9 >= a.Amount) continue;
                ItemDefinition item = Economy.Catalog[a.Item];
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(Number(have)).Append(" DE ").Append(Number(a.Amount)).Append(item.Unit.Length > 0 ? " " + item.Unit.ToUpperInvariant() : string.Empty).Append(" DE ").Append(item.Name);
            }

            return sb.ToString();
        }

        public string UnlockName(string unlockId)
        {
            if (string.IsNullOrEmpty(unlockId)) return string.Empty;
            UnlockDefinition u;
            return Catalog.Unlocks.TryGet(unlockId, out u) ? u.Name : unlockId;
        }

        public static string Number(double value)
        {
            double r = Math.Round(value, 1);
            return Math.Abs(r - Math.Round(r)) < 1e-9 ? r.ToString("0", CultureInfo.InvariantCulture) : r.ToString("0.0", CultureInfo.InvariantCulture);
        }

        /// <summary>La misma cifra que <see cref="Number"/>, compuesta en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddNumber(TextComposer into, double value)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            double r = Math.Round(value, 1);
            return into.Add(r, Math.Abs(r - Math.Round(r)) < 1e-9 ? "0" : "0.0");
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "prog.executive";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("started", Started).Set("now", Now).Set("issued", TotalIssued).Set("expired", TotalExpired).Set("revoked", TotalRevoked).Set("lapsed", TotalLapsed);
            var orders = new JsonArray();
            for (int i = 0; i < _orders.Count; i++)
            {
                ExecutiveOrder o = _orders[i];
                if (o.Issued == 0 && !o.Announced) continue;
                orders.Add(new JsonObject().Set("id", o.Id).Set("a", o.Active).Set("ia", o.IssuedAt).Set("u", o.Until).Set("au", o.AfterUntil).Set("ra", o.ReadyAt)
                    .Set("nu", o.NextUpkeep).Set("n", o.Issued).Set("m", o.Minutes).Set("le", (int)o.LastEnd).Set("e", o.Ended).Set("an", o.Announced));
            }

            root.Set("orders", orders);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Minute).Set("x", _journal[i].Text));
            root.Set("log", journal);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            for (int i = 0; i < _orders.Count; i++)
            {
                ExecutiveOrder o = _orders[i];
                o.Active = false;
                o.IssuedAt = -1;
                o.Until = -1;
                o.AfterUntil = -1;
                o.ReadyAt = -1;
                o.NextUpkeep = -1;
                o.Issued = 0;
                o.Minutes = 0;
                o.LastEnd = ExecutiveEnd.Expired;
                o.Ended = false;
                o.Announced = false;
            }

            _journal.Clear();
            Started = state.GetBool("started", false);
            Now = state.GetLong("now", -1);
            TotalIssued = Math.Max(0, state.GetInt("issued", 0));
            TotalExpired = Math.Max(0, state.GetInt("expired", 0));
            TotalRevoked = Math.Max(0, state.GetInt("revoked", 0));
            TotalLapsed = Math.Max(0, state.GetInt("lapsed", 0));
            JsonArray orders = state.GetArray("orders", true);
            for (int i = 0; orders != null && i < orders.Count; i++)
            {
                JsonObject j = orders[i].AsObject();
                ExecutiveOrder o = Find(j.GetString("id", string.Empty));
                if (o == null)
                {
                    context?.Warn("GABINETE DEL MANDO: ORDEN EJECUTIVA RETIRADA DEL CATÁLOGO " + j.GetString("id", string.Empty) + ".");
                    continue;
                }

                o.Active = j.GetBool("a", false);
                o.IssuedAt = j.GetLong("ia", -1);
                o.Until = j.GetLong("u", -1);
                o.AfterUntil = j.GetLong("au", -1);
                o.ReadyAt = j.GetLong("ra", -1);
                o.NextUpkeep = o.Active ? j.GetLong("nu", -1) : -1;
                o.Issued = Math.Max(0, j.GetInt("n", 0));
                o.Minutes = Math.Max(0, j.GetLong("m", 0));
                int le = j.GetInt("le", 0);
                o.LastEnd = le >= 0 && le <= (int)ExecutiveEnd.Lapsed ? (ExecutiveEnd)le : ExecutiveEnd.Expired;
                o.Ended = j.GetBool("e", false);
                o.Announced = j.GetBool("an", false);
            }

            JsonArray journal = state.GetArray("log", true);
            for (int i = 0; journal != null && i < journal.Count && i < MaxJournal; i++)
            {
                JsonObject j = journal[i].AsObject();
                _journal.Add(new ExecutiveEntry { Minute = j.GetLong("m", 0), Text = j.GetString("x", string.Empty) });
            }

            ApplyAll();
            Touch();
        }

        /// <summary>Pone en vigor las medidas y las secuelas según el estado (tras cargar).</summary>
        internal void ApplyAll()
        {
            if (_modifiers == null) return;
            for (int i = 0; i < _orders.Count; i++)
            {
                ExecutiveOrder o = _orders[i];
                if (o.Active) _modifiers.SetSource(o.Source, o.Definition.Effects);
                else _modifiers.ClearSource(o.Source);
                if (o.InAftermath) _modifiers.SetSource(o.AfterSource, o.Definition.AfterEffects);
                else _modifiers.ClearSource(o.AfterSource);
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Started).Add(Now).Add(TotalIssued).Add(TotalExpired).Add(TotalRevoked).Add(TotalLapsed).Add(_orders.Count);
            for (int i = 0; i < _orders.Count; i++)
            {
                ExecutiveOrder o = _orders[i];
                hasher.Add(o.Active).Add(o.IssuedAt).Add(o.Until).Add(o.AfterUntil).Add(o.ReadyAt).Add(o.NextUpkeep).Add(o.Issued).Add(o.Minutes).Add((int)o.LastEnd).Add(o.Ended).Add(o.Announced);
            }

            hasher.Add(_journal.Count);
        }
    }
}
