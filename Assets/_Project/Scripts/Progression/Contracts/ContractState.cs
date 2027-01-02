using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Stats;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Progression.Contracts
{
    /// <summary>Cómo terminó un contrato del Alto Mando.</summary>
    public enum ContractEnd : byte
    {
        Fulfilled = 0,
        Failed = 1,
        Abandoned = 2,
    }

    /// <summary>Resultado de una orden sobre los contratos.</summary>
    public enum ContractResult : byte
    {
        Ok = 0,
        Closed = 1,
        Unknown = 2,
        NotOffered = 3,
        NoSlot = 4,
        NotActive = 5,
        NotDelivery = 6,
        NothingToDeliver = 7,
    }

    /// <summary>Oferta del pliego en vigor: el contrato con su cantidad para la jornada del pliego.</summary>
    public sealed class ContractOffer
    {
        internal ContractOffer(ContractDefinition definition, double amount, long issued, long expires)
        {
            Definition = definition;
            Amount = amount;
            IssuedAt = issued;
            ExpiresAt = expires;
        }

        public ContractDefinition Definition { get; }

        public string Id => Definition.Id;

        public double Amount { get; }

        public long IssuedAt { get; }

        /// <summary>Minuto en que la sustituye el pliego siguiente.</summary>
        public long ExpiresAt { get; }
    }

    /// <summary>Contrato aceptado y en curso.</summary>
    public sealed class ContractRun
    {
        internal ContractRun(ContractDefinition definition, int serial, double amount, long accepted, long deadline, double baseline, double factor)
        {
            Definition = definition;
            Serial = serial;
            Amount = amount;
            AcceptedAt = accepted;
            Deadline = deadline;
            Baseline = baseline;
            RewardFactor = factor;
        }

        public ContractDefinition Definition { get; }

        public string Id => Definition.Id;

        /// <summary>Número de contrato de la campaña ("CONTRATO 7").</summary>
        public int Serial { get; }

        public double Amount { get; }

        public long AcceptedAt { get; }

        public long Deadline { get; }

        /// <summary>Valor del contador al aceptarlo (cifra y límite).</summary>
        public double Baseline { get; }

        /// <summary>Factor de recompensa del crédito al aceptarlo.</summary>
        public double RewardFactor { get; }

        /// <summary>Entregado de Base Central (entregas).</summary>
        public double Delivered { get; internal set; }

        /// <summary>Avance: subida del contador o entregado.</summary>
        public double Progress { get; internal set; }
    }

    /// <summary>Medida temporal en vigor por un contrato cumplido o incumplido.</summary>
    public sealed class ContractMeasure
    {
        internal ContractMeasure(ContractDefinition definition, bool fail, long until)
        {
            Definition = definition;
            Fail = fail;
            Until = until;
        }

        public ContractDefinition Definition { get; }

        /// <summary>Penalización por incumplimiento (en lugar de recompensa).</summary>
        public bool Fail { get; }

        public long Until { get; internal set; }

        public string Source => ContractState.SourceOf(Definition, Fail);

        public IReadOnlyList<StatModifier> Effects => Fail ? Definition.FailEffects : Definition.Effects;

        public string Legend => Fail ? Definition.FailLegend : Definition.Legend;
    }

    /// <summary>Contrato cerrado de la campaña, para el libro de contratos.</summary>
    public sealed class ContractClosure
    {
        public int Serial { get; internal set; }

        public string Id { get; internal set; }

        public string Abbr { get; internal set; }

        public string Name { get; internal set; }

        public ContractEnd End { get; internal set; }

        public long Minute { get; internal set; }

        public double Amount { get; internal set; }

        public double Progress { get; internal set; }

        public int CreditBefore { get; internal set; }

        public int CreditAfter { get; internal set; }

        /// <summary>Lo recibido en Base Central ("2 U EXPEDIENTES DE DOCTRINA, 4 U REPUESTOS") o vacío.</summary>
        public string Received { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// ENLACE DEL ALTO MANDO (0.0.69, Progresión, guardado y legado <c>prog.contracts</c>). Lee <c>contracts.json</c>:
    /// cada mañana, desde la jornada del primer pliego, el Alto Mando remite un pliego de contratos sorteados por peso
    /// con su propio flujo de azar (<see cref="Stream"/>) entre los que tienen su autorización, su jornada mínima, no
    /// están en curso ni en enfriamiento. Ofertas por pliego: las de base más una por escalón de crédito alcanzado.
    /// Un contrato aceptado ocupa una plaza hasta su plazo:
    /// <list type="bullet">
    /// <item>Cifra (Reach): se cumple en el minuto en que el contador sube la cantidad desde la aceptación; vence incumplido.</item>
    /// <item>Límite (Limit): se incumple en el minuto en que el contador sube más de la cantidad; vence cumplido.</item>
    /// <item>Entrega (Deliver): cada orden de entrega retira de Base Central lo que falta o lo que hay; se cumple al completar.</item>
    /// </list>
    /// Al cumplirse entrega la recompensa en Base Central por el factor de crédito fijado al aceptarlo, suma crédito y
    /// pone en vigor sus medidas (fuente <c>hcc:&lt;id&gt;</c>) por sus horas; al incumplirse o renunciar resta crédito y
    /// pone en vigor sus penalizaciones (<c>hcc:&lt;id&gt;:fail</c>). Los contadores <see cref="FulfilledCounter"/> y
    /// <see cref="FailedCounter"/> son méritos de la valoración del Alto Mando. El crédito y los totales pasan el repliegue.
    /// </summary>
    public sealed class ContractState : IStateHashContributor, ISaveParticipant, ILegacyParticipant
    {
        public const string Callsign = "ENLACE DEL ALTO MANDO";

        public const string SourcePrefix = "hcc:";

        public const string Stream = "prog.contracts";

        public const string AcceptedCounter = "prog.contracts.accepted";

        public const string FulfilledCounter = "prog.contracts.fulfilled";

        public const string FailedCounter = "prog.contracts.failed";

        public const int MaxJournal = 12;

        public const int MaxBook = 12;

        private readonly ModifierRegistry _modifiers;
        private readonly CampaignCounters _counters;
        private readonly UnlockState _unlocks;
        private readonly List<ContractOffer> _offers = new List<ContractOffer>();
        private readonly List<ContractRun> _active = new List<ContractRun>();
        private readonly List<ContractMeasure> _measures = new List<ContractMeasure>();
        private readonly List<ContractClosure> _book = new List<ContractClosure>();
        private readonly List<KeyValuePair<long, string>> _journal = new List<KeyValuePair<long, string>>();
        private readonly Dictionary<string, long> _ready = new Dictionary<string, long>(StringComparer.Ordinal);
        private readonly List<ContractDefinition> _pool = new List<ContractDefinition>();
        private readonly List<double> _weights = new List<double>();

        public ContractState(GameCatalog catalog, EconomyState economy, ModifierRegistry modifiers, CampaignCounters counters, UnlockState unlocks)
        {
            Catalog = catalog;
            Economy = economy;
            _modifiers = modifiers;
            _counters = counters;
            _unlocks = unlocks;
            Configured = catalog != null && catalog.HasContracts && economy != null;
            Office = Configured ? catalog.ContractOffice : null;
            Credit = Configured ? Clamp(Office.StartCredit) : 0;
        }

        public GameCatalog Catalog { get; }

        public EconomyState Economy { get; }

        public bool Configured { get; }

        public ContractDefinition Office { get; }

        public string SaveKey => "prog.contracts";

        public string LegacyKey => "prog.contracts";

        public bool Started { get; internal set; }

        public long Now { get; internal set; } = -1;

        /// <summary>Jornada del último pliego (−1 si aún no hubo).</summary>
        public int LastPliegoDay { get; internal set; } = -1;

        /// <summary>Crédito ante el Alto Mando, de 0 a 100.</summary>
        public int Credit { get; private set; }

        /// <summary>Contratos numerados en la campaña.</summary>
        public int Serial { get; private set; }

        public int Pliegos { get; private set; }

        public int TotalOffered { get; private set; }

        public int TotalAccepted { get; private set; }

        public int TotalRefused { get; private set; }

        public int TotalExpired { get; private set; }

        public int TotalFulfilled { get; private set; }

        public int TotalFailed { get; private set; }

        public int TotalAbandoned { get; private set; }

        /// <summary>Cumplidos en campañas anteriores (legado).</summary>
        public int PastFulfilled { get; private set; }

        /// <summary>Incumplidos o renunciados en campañas anteriores (legado).</summary>
        public int PastFailed { get; private set; }

        /// <summary>Campañas anteriores con el enlace en servicio (legado).</summary>
        public int PastCampaigns { get; private set; }

        public long Revision { get; private set; }

        public IReadOnlyList<ContractOffer> Offers => _offers;

        public IReadOnlyList<ContractRun> Active => _active;

        public IReadOnlyList<ContractMeasure> Measures => _measures;

        /// <summary>Libro de contratos cerrados, el más reciente primero.</summary>
        public IReadOnlyList<ContractClosure> Book => _book;

        /// <summary>Diario del enlace, el más reciente primero.</summary>
        public IReadOnlyList<KeyValuePair<long, string>> Journal => _journal;

        public int Slots => Configured ? Office.Slots : 0;

        public int FreeSlots => Math.Max(0, Slots - _active.Count);

        public void Touch() => Revision++;

        // ---------------------------------------------------------------- Reglas

        public static string SourceOf(ContractDefinition d, bool fail) => SourcePrefix + d.Id + (fail ? ":fail" : string.Empty);

        public static int Clamp(int credit) => Math.Max(0, Math.Min(100, credit));

        /// <summary>Ofertas del pliego con el crédito dado: las de base más una por escalón alcanzado.</summary>
        public int OffersFor(int credit)
        {
            if (!Configured) return 0;
            int n = Office.Offers;
            for (int i = 0; i < Office.CreditSteps.Count; i++)
            {
                if (credit >= Office.CreditSteps[i]) n++;
            }

            return n;
        }

        public int OfferCount => OffersFor(Credit);

        /// <summary>Siguiente escalón de crédito que suma una oferta (−1 si no queda ninguno).</summary>
        public int NextStep
        {
            get
            {
                if (!Configured) return -1;
                for (int i = 0; i < Office.CreditSteps.Count; i++)
                {
                    if (Credit < Office.CreditSteps[i]) return Office.CreditSteps[i];
                }

                return -1;
            }
        }

        /// <summary>Factor de recompensa del crédito dado: 1 hasta el pivote, después crece hasta su tope.</summary>
        public double RewardFactorFor(int credit)
        {
            if (!Configured) return 1;
            double f = 1 + Math.Max(0, credit - Office.Pivot) * Office.RewardPerCredit;
            return Math.Min(Office.MaxReward, f);
        }

        public double RewardFactor => RewardFactorFor(Credit);

        /// <summary>Cantidad de un contrato ofrecido en la jornada <paramref name="day"/>.</summary>
        public static double AmountFor(ContractDefinition d, int day)
        {
            if (d.Goal == ContractGoal.Limit) return d.Amount;
            double scale = Math.Min(d.MaxScale, 1 + d.Growth * Math.Max(0, day - 1));
            double v = d.Amount * scale;
            v = v >= 100 ? Math.Round(v / 10) * 10 : Math.Round(v);
            return Math.Max(1, v);
        }

        /// <summary>Recompensa de un contrato con el factor dado, en unidades enteras (al menos 1 de cada ítem).</summary>
        public static ItemBundle RewardOf(ContractDefinition d, double factor)
        {
            if (d.Reward.IsEmpty) return ItemBundle.Empty;
            var list = new List<ItemAmount>(d.Reward.Count);
            for (int i = 0; i < d.Reward.Count; i++)
            {
                ItemAmount a = d.Reward[i];
                list.Add(new ItemAmount(a.Item, Math.Max(1, Math.Round(a.Amount * factor))));
            }

            return new ItemBundle(list);
        }

        /// <summary>Cumple las condiciones para entrar en el pliego (sin contar el sorteo).</summary>
        public bool Eligible(ContractDefinition d, int day, long now)
        {
            if (d.Kind != ContractKind.Contract) return false;
            if (day < d.MinDay) return false;
            if (d.Unlock.Length > 0 && (_unlocks == null || !_unlocks.IsUnlocked(d.Unlock))) return false;
            if (FindActive(d.Id) != null || FindOffer(d.Id) != null) return false;
            long ready;
            return !_ready.TryGetValue(d.Id, out ready) || now >= ready;
        }

        public ContractOffer FindOffer(string id)
        {
            for (int i = 0; i < _offers.Count; i++)
            {
                if (_offers[i].Id == id) return _offers[i];
            }

            return null;
        }

        public ContractRun FindActive(string id)
        {
            for (int i = 0; i < _active.Count; i++)
            {
                if (_active[i].Id == id) return _active[i];
            }

            return null;
        }

        public ContractMeasure FindMeasure(ContractDefinition d, bool fail)
        {
            for (int i = 0; i < _measures.Count; i++)
            {
                if (_measures[i].Definition == d && _measures[i].Fail == fail) return _measures[i];
            }

            return null;
        }

        /// <summary>Minuto en que el contrato puede volver a ofrecerse (−1 si ya puede).</summary>
        public long ReadyAt(string id) => _ready.TryGetValue(id, out long v) ? v : -1;

        /// <summary>Avance actual de un contrato en curso (subida del contador o entregado).</summary>
        public double ProgressOf(ContractRun run)
        {
            if (run.Definition.Goal == ContractGoal.Deliver) return run.Delivered;
            return Math.Max(0, (_counters != null ? _counters.Get(run.Definition.Counter) : 0) - run.Baseline);
        }

        /// <summary>Fracción de avance para la barra: en un límite, lo consumido del margen (1 = incumplido).</summary>
        public static double Share(ContractRun run)
        {
            if (run.Definition.Goal == ContractGoal.Limit) return run.Progress > run.Amount ? 1 : run.Amount > 0 ? run.Progress / (run.Amount + 1) : 0;
            return run.Amount > 0 ? Math.Min(1, run.Progress / run.Amount) : 1;
        }

        /// <summary>Minuto del próximo pliego desde <paramref name="now"/>.</summary>
        public long NextPliego(long now)
        {
            if (!Configured) return -1;
            long day = Math.Max(Office.StartDay, now / 1440 + (now % 1440 >= Office.PliegoMinute ? 1 : 0));
            if (LastPliegoDay >= day) day = LastPliegoDay + 1;
            return day * 1440 + Office.PliegoMinute;
        }

        // ---------------------------------------------------------------- Pliego

        /// <summary>
        /// Pliego de la jornada: retira las ofertas no aceptadas del pliego anterior y sortea las nuevas por peso, sin
        /// repetir, entre los contratos que cumplen sus condiciones. Devuelve las ofertas retiradas sin aceptar.
        /// </summary>
        public int Pliego(long now, DeterministicRandom rng)
        {
            if (!Configured) return 0;
            int expired = _offers.Count;
            TotalExpired += expired;
            _offers.Clear();
            int day = (int)(now / 1440);
            LastPliegoDay = day;
            Pliegos++;
            _pool.Clear();
            _weights.Clear();
            IReadOnlyList<ContractDefinition> all = Catalog.ContractList;
            for (int i = 0; i < all.Count; i++)
            {
                if (!Eligible(all[i], day, now)) continue;
                _pool.Add(all[i]);
                _weights.Add(all[i].Weight);
            }

            int n = Math.Min(OfferCount, _pool.Count);
            long expires = (day + 1) * 1440L + Office.PliegoMinute;
            for (int k = 0; k < n; k++)
            {
                double sum = 0;
                for (int i = 0; i < _weights.Count; i++) sum += _weights[i];
                double x = rng.NextDouble() * sum;
                int pick = _weights.Count - 1;
                for (int i = 0; i < _weights.Count; i++)
                {
                    x -= _weights[i];
                    if (x < 0)
                    {
                        pick = i;
                        break;
                    }
                }

                ContractDefinition d = _pool[pick];
                _pool.RemoveAt(pick);
                _weights.RemoveAt(pick);
                _offers.Add(new ContractOffer(d, AmountFor(d, day), now, expires));
                TotalOffered++;
            }

            // Orden de presentación: el del catálogo.
            _offers.Sort((a, b) => a.Definition.Order != b.Definition.Order ? a.Definition.Order.CompareTo(b.Definition.Order) : string.CompareOrdinal(a.Id, b.Id));
            Touch();
            return expired;
        }

        // ---------------------------------------------------------------- Órdenes

        public ContractResult CanAccept(string id, out string detail)
        {
            detail = string.Empty;
            if (!Configured || !Started)
            {
                detail = "ENLACE DEL ALTO MANDO SIN SERVICIO";
                return ContractResult.Closed;
            }

            ContractOffer o = FindOffer(id);
            if (o == null)
            {
                bool known = Catalog.Contracts.TryGet(id, out ContractDefinition d) && d.Kind == ContractKind.Contract;
                detail = known ? "EL CONTRATO NO FIGURA EN EL PLIEGO EN VIGOR" : "CONTRATO DESCONOCIDO";
                return known ? ContractResult.NotOffered : ContractResult.Unknown;
            }

            if (FreeSlots == 0)
            {
                detail = "SIN PLAZA: " + _active.Count + " CONTRATOS EN CURSO DE " + Slots;
                return ContractResult.NoSlot;
            }

            return ContractResult.Ok;
        }

        /// <summary>Como <see cref="CanAccept(string, out string)"/>, con el motivo compuesto en <paramref name="detail"/> (0.0.96).</summary>
        public ContractResult CanAccept(string id, TextComposer detail)
        {
            if (detail == null) throw new ArgumentNullException(nameof(detail));
            if (!Configured || !Started)
            {
                detail.Add("ENLACE DEL ALTO MANDO SIN SERVICIO");
                return ContractResult.Closed;
            }

            ContractOffer o = FindOffer(id);
            if (o == null)
            {
                bool known = Catalog.Contracts.TryGet(id, out ContractDefinition d) && d.Kind == ContractKind.Contract;
                detail.Add(known ? "EL CONTRATO NO FIGURA EN EL PLIEGO EN VIGOR" : "CONTRATO DESCONOCIDO");
                return known ? ContractResult.NotOffered : ContractResult.Unknown;
            }

            if (FreeSlots == 0)
            {
                detail.Add("SIN PLAZA: ").Add(_active.Count).Add(" CONTRATOS EN CURSO DE ").Add(Slots);
                return ContractResult.NoSlot;
            }

            return ContractResult.Ok;
        }

        /// <summary>Acepta la oferta: ocupa plaza, fija la base del contador, el plazo y el factor de recompensa.</summary>
        internal ContractRun Accept(string id, long now)
        {
            ContractOffer o = FindOffer(id);
            _offers.Remove(o);
            ContractDefinition d = o.Definition;
            double baseline = d.Goal == ContractGoal.Deliver || _counters == null ? 0 : _counters.Get(d.Counter);
            var run = new ContractRun(d, ++Serial, o.Amount, now, now + d.Hours * 60L, baseline, RewardFactor);
            _active.Add(run);
            TotalAccepted++;
            if (_counters != null) _counters.Increment(AcceptedCounter);
            Touch();
            return run;
        }

        public ContractResult CanRefuse(string id, out string detail)
        {
            detail = string.Empty;
            if (!Configured || !Started)
            {
                detail = "ENLACE DEL ALTO MANDO SIN SERVICIO";
                return ContractResult.Closed;
            }

            if (FindOffer(id) != null) return ContractResult.Ok;
            detail = "EL CONTRATO NO FIGURA EN EL PLIEGO EN VIGOR";
            return ContractResult.NotOffered;
        }

        /// <summary>Rehúsa la oferta: sale del pliego y entra en enfriamiento, sin coste de crédito.</summary>
        internal void Refuse(string id, long now)
        {
            ContractOffer o = FindOffer(id);
            _offers.Remove(o);
            TotalRefused++;
            _ready[o.Id] = now + o.Definition.Cooldown * 60L;
            Touch();
        }

        public ContractResult CanDeliver(string id, out string detail)
        {
            detail = string.Empty;
            if (!Configured || !Started)
            {
                detail = "ENLACE DEL ALTO MANDO SIN SERVICIO";
                return ContractResult.Closed;
            }

            ContractRun run = FindActive(id);
            if (run == null)
            {
                detail = "CONTRATO NO EN CURSO";
                return ContractResult.NotActive;
            }

            if (run.Definition.Goal != ContractGoal.Deliver)
            {
                detail = "EL CONTRATO NO ES DE ENTREGA";
                return ContractResult.NotDelivery;
            }

            if (Economy.Base.Get(run.Definition.Item) < 1e-9)
            {
                detail = "SIN " + Catalog.Items[run.Definition.Item].Name + " EN BASE CENTRAL";
                return ContractResult.NothingToDeliver;
            }

            return ContractResult.Ok;
        }

        /// <summary>Como <see cref="CanDeliver(string, out string)"/>, con el motivo compuesto en <paramref name="detail"/> (0.0.96).</summary>
        public ContractResult CanDeliver(string id, TextComposer detail)
        {
            if (detail == null) throw new ArgumentNullException(nameof(detail));
            if (!Configured || !Started)
            {
                detail.Add("ENLACE DEL ALTO MANDO SIN SERVICIO");
                return ContractResult.Closed;
            }

            ContractRun run = FindActive(id);
            if (run == null)
            {
                detail.Add("CONTRATO NO EN CURSO");
                return ContractResult.NotActive;
            }

            if (run.Definition.Goal != ContractGoal.Deliver)
            {
                detail.Add("EL CONTRATO NO ES DE ENTREGA");
                return ContractResult.NotDelivery;
            }

            if (Economy.Base.Get(run.Definition.Item) < 1e-9)
            {
                detail.Add("SIN ").Add(Catalog.Items[run.Definition.Item].Name).Add(" EN BASE CENTRAL");
                return ContractResult.NothingToDeliver;
            }

            return ContractResult.Ok;
        }

        /// <summary>Entrega de Base Central lo que falta o lo que hay; devuelve lo entregado.</summary>
        internal double Deliver(ContractRun run)
        {
            double missing = Math.Max(0, run.Amount - run.Delivered);
            double taken = Economy.Base.Remove(run.Definition.Item, missing);
            run.Delivered += taken;
            run.Progress = run.Delivered;
            Touch();
            return taken;
        }

        public ContractResult CanAbandon(string id, out string detail)
        {
            detail = string.Empty;
            if (!Configured || !Started)
            {
                detail = "ENLACE DEL ALTO MANDO SIN SERVICIO";
                return ContractResult.Closed;
            }

            if (FindActive(id) != null) return ContractResult.Ok;
            detail = "CONTRATO NO EN CURSO";
            return ContractResult.NotActive;
        }

        // ---------------------------------------------------------------- Cierre

        /// <summary>Cierra un contrato en curso: recompensa o penalización, crédito, medidas, enfriamiento y libro.</summary>
        internal ContractClosure Close(ContractRun run, ContractEnd end, long now)
        {
            ContractDefinition d = run.Definition;
            _active.Remove(run);
            int before = Credit;
            var c = new ContractClosure
            {
                Serial = run.Serial, Id = d.Id, Abbr = d.Abbr, Name = d.Name, End = end, Minute = now, Amount = run.Amount,
                Progress = run.Progress, CreditBefore = before,
            };
            if (end == ContractEnd.Fulfilled)
            {
                ItemBundle reward = RewardOf(d, run.RewardFactor);
                var received = new StringBuilder();
                for (int i = 0; i < reward.Count; i++)
                {
                    double got = Economy.Base.Add(reward[i].Item, reward[i].Amount);
                    if (got <= 0) continue;
                    if (received.Length > 0) received.Append(", ");
                    ItemDefinition item = Catalog.Items[reward[i].Item];
                    received.Append(Number(got)).Append(item.Unit.Length > 0 ? " " + item.Unit.ToUpperInvariant() : string.Empty).Append(' ').Append(item.Name);
                }

                c.Received = received.ToString();
                Credit = Clamp(Credit + d.Credit);
                TotalFulfilled++;
                if (_counters != null) _counters.Increment(FulfilledCounter);
                if (d.Effects.Count > 0) Apply(d, false, now + d.EffectHours * 60L);
            }
            else
            {
                Credit = Clamp(Credit - d.Penalty);
                if (end == ContractEnd.Abandoned) TotalAbandoned++;
                else TotalFailed++;
                if (_counters != null) _counters.Increment(FailedCounter);
                if (d.FailEffects.Count > 0) Apply(d, true, now + d.FailHours * 60L);
            }

            c.CreditAfter = Credit;
            _ready[d.Id] = now + d.Cooldown * 60L;
            _book.Insert(0, c);
            if (_book.Count > MaxBook) _book.RemoveAt(_book.Count - 1);
            Touch();
            return c;
        }

        private void Apply(ContractDefinition d, bool fail, long until)
        {
            ContractMeasure m = FindMeasure(d, fail);
            if (m == null)
            {
                m = new ContractMeasure(d, fail, until);
                _measures.Add(m);
            }
            else m.Until = Math.Max(m.Until, until);

            if (_modifiers != null) _modifiers.SetSource(m.Source, m.Effects);
        }

        /// <summary>Retira las medidas vencidas en <paramref name="now"/>; devuelve la primera retirada o null.</summary>
        internal ContractMeasure Lapse(long now)
        {
            for (int i = 0; i < _measures.Count; i++)
            {
                ContractMeasure m = _measures[i];
                if (now < m.Until) continue;
                _measures.RemoveAt(i);
                if (_modifiers != null) _modifiers.ClearSource(m.Source);
                Touch();
                return m;
            }

            return null;
        }

        /// <summary>Pone en vigor las medidas guardadas (tras cargar).</summary>
        internal void ApplyAll()
        {
            if (_modifiers == null) return;
            for (int i = 0; i < _measures.Count; i++) _modifiers.SetSource(_measures[i].Source, _measures[i].Effects);
        }

        internal void Say(long now, string text)
        {
            _journal.Insert(0, new KeyValuePair<long, string>(now, text));
            if (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
            Touch();
        }

        // ---------------------------------------------------------------- Textos

        public static string Number(double v)
        {
            double r = Math.Round(v);
            if (Math.Abs(v - r) > 1e-9) return v.ToString("0.#", CultureInfo.InvariantCulture);
            return r.ToString("#,0", CultureInfo.InvariantCulture).Replace(",", " ");
        }

        /// <summary>"6.000 CARTUCHOS FABRICADOS EN 48 H", "NINGUNA AVERÍA DE MAQUINARIA EN 48 H".</summary>
        public static string GoalText(ContractDefinition d, double amount)
        {
            string hours = " EN " + d.Hours + " H";
            if (d.Goal == ContractGoal.Limit)
            {
                return (amount <= 0 ? "SIN " + d.Label : "NO MÁS DE " + Number(amount) + " " + d.Label) + hours;
            }

            return Number(amount) + " " + d.Label + hours;
        }

        public string RewardText(ContractDefinition d, double factor)
        {
            var sb = new StringBuilder();
            ItemBundle reward = RewardOf(d, factor);
            for (int i = 0; i < reward.Count; i++)
            {
                if (sb.Length > 0) sb.Append(", ");
                ItemDefinition item = Catalog.Items[reward[i].Item];
                sb.Append(Number(reward[i].Amount)).Append(item.Unit.Length > 0 ? " " + item.Unit.ToUpperInvariant() : string.Empty).Append(' ').Append(item.Name);
            }

            if (d.Effects.Count > 0)
            {
                if (sb.Length > 0) sb.Append("; ");
                sb.Append(d.Legend).Append(" DURANTE ").Append(d.EffectHours).Append(" H");
            }

            return sb.ToString();
        }

        public static string PenaltyText(ContractDefinition d)
        {
            string text = "CRÉDITO −" + d.Penalty;
            if (d.FailEffects.Count > 0) text += "; " + d.FailLegend + " DURANTE " + d.FailHours + " H";
            return text;
        }

        public static string ProgressText(ContractRun run)
        {
            ContractDefinition d = run.Definition;
            if (d.Goal == ContractGoal.Limit) return Number(run.Progress) + " " + d.Label + " DE " + Number(run.Amount) + " ADMITIDOS";
            return Number(Math.Min(run.Progress, run.Amount)) + " DE " + Number(run.Amount) + " " + d.Label;
        }

        /// <summary>La misma cifra que <see cref="Number"/>, compuesta en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddNumber(TextComposer into, double v)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            double r = Math.Round(v);
            if (Math.Abs(v - r) > 1e-9) return into.Add(v, "0.#");

            // Por debajo de mil no hay separador y la cifra se escribe igual (también −0). Las enormes, los infinitos y NaN,
            // que la partida no muestra, con la cadena de siempre.
            if (Math.Abs(r) < 1000) return into.Add(r, "#,0");
            if (!(Math.Abs(r) < 1e15)) return into.Add(Number(v));
            if (r < 0) into.Add('-');
            return AddThousands(into, (long)Math.Abs(r));
        }

        /// <summary>Un entero no negativo con el espacio de los millares: "4 000", "1 234 567".</summary>
        private static TextComposer AddThousands(TextComposer into, long n)
        {
            if (n < 1000) return into.Add(n, "0");
            return AddThousands(into, n / 1000).Add(' ').Add(n % 1000, "000");
        }

        /// <summary>El mismo texto que <see cref="GoalText"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddGoalText(TextComposer into, ContractDefinition d, double amount)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (d.Goal == ContractGoal.Limit)
            {
                if (amount <= 0) into.Add("SIN ").Add(d.Label);
                else AddNumber(into.Add("NO MÁS DE "), amount).Add(' ').Add(d.Label);
            }
            else
            {
                AddNumber(into, amount).Add(' ').Add(d.Label);
            }

            return into.Add(" EN ").Add(d.Hours).Add(" H");
        }

        /// <summary>
        /// El mismo texto que <see cref="RewardText"/>, compuesto en <paramref name="into"/> (0.0.96) sin crear el lote de
        /// <see cref="RewardOf"/>: la recompensa del catálogo ya va ordenada por artículo y sin repetidos, y el lote solo
        /// descarta lo que no es positivo.
        /// </summary>
        public TextComposer AddRewardText(TextComposer into, ContractDefinition d, double factor)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            int start = into.Length;
            for (int i = 0; i < d.Reward.Count; i++)
            {
                ItemAmount a = d.Reward[i];
                double amount = Math.Max(1, Math.Round(a.Amount * factor));
                if (!(amount > 0)) continue;
                if (into.Length > start) into.Add(", ");
                ItemDefinition item = Catalog.Items[a.Item];
                AddNumber(into, amount);
                if (item.Unit.Length > 0) into.Add(' ').AddUpperInvariant(item.Unit);
                into.Add(' ').Add(item.Name);
            }

            if (d.Effects.Count > 0)
            {
                if (into.Length > start) into.Add("; ");
                into.Add(d.Legend).Add(" DURANTE ").Add(d.EffectHours).Add(" H");
            }

            return into;
        }

        /// <summary>El mismo texto que <see cref="PenaltyText"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddPenaltyText(TextComposer into, ContractDefinition d)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Add("CRÉDITO −").Add(d.Penalty);
            if (d.FailEffects.Count > 0) into.Add("; ").Add(d.FailLegend).Add(" DURANTE ").Add(d.FailHours).Add(" H");
            return into;
        }

        /// <summary>El mismo texto que <see cref="ProgressText"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddProgressText(TextComposer into, ContractRun run)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            ContractDefinition d = run.Definition;
            if (d.Goal == ContractGoal.Limit) return AddNumber(AddNumber(into, run.Progress).Add(' ').Add(d.Label).Add(" DE "), run.Amount).Add(" ADMITIDOS");
            return AddNumber(AddNumber(into, Math.Min(run.Progress, run.Amount)).Add(" DE "), run.Amount).Add(' ').Add(d.Label);
        }

        // ---------------------------------------------------------------- Guardado

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("started", Started).Set("now", Now).Set("pday", LastPliegoDay).Set("credit", Credit).Set("serial", Serial).Set("pliegos", Pliegos)
                .Set("offered", TotalOffered).Set("accepted", TotalAccepted).Set("refused", TotalRefused).Set("expired", TotalExpired)
                .Set("fulfilled", TotalFulfilled).Set("failed", TotalFailed).Set("abandoned", TotalAbandoned)
                .Set("pastFulfilled", PastFulfilled).Set("pastFailed", PastFailed).Set("pastCampaigns", PastCampaigns);
            var offers = new JsonArray();
            for (int i = 0; i < _offers.Count; i++)
            {
                ContractOffer o = _offers[i];
                offers.Add(new JsonObject().Set("id", o.Id).Set("a", o.Amount).Set("i", o.IssuedAt).Set("x", o.ExpiresAt));
            }

            root.Set("offers", offers);
            var active = new JsonArray();
            for (int i = 0; i < _active.Count; i++)
            {
                ContractRun r = _active[i];
                active.Add(new JsonObject().Set("id", r.Id).Set("n", r.Serial).Set("a", r.Amount).Set("at", r.AcceptedAt).Set("dl", r.Deadline)
                    .Set("b", r.Baseline).Set("f", r.RewardFactor).Set("d", r.Delivered).Set("p", r.Progress));
            }

            root.Set("active", active);
            var measures = new JsonArray();
            for (int i = 0; i < _measures.Count; i++) measures.Add(new JsonObject().Set("id", _measures[i].Definition.Id).Set("fail", _measures[i].Fail).Set("u", _measures[i].Until));
            root.Set("measures", measures);
            var ready = new JsonArray();
            foreach (KeyValuePair<string, long> p in Sorted(_ready)) ready.Add(new JsonObject().Set("id", p.Key).Set("r", p.Value));
            root.Set("ready", ready);
            var book = new JsonArray();
            for (int i = 0; i < _book.Count; i++)
            {
                ContractClosure c = _book[i];
                book.Add(new JsonObject().Set("n", c.Serial).Set("id", c.Id).Set("e", (int)c.End).Set("m", c.Minute).Set("a", c.Amount).Set("p", c.Progress)
                    .Set("cb", c.CreditBefore).Set("ca", c.CreditAfter).Set("r", c.Received));
            }

            root.Set("book", book);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Key).Set("t", _journal[i].Value));
            root.Set("journal", journal);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            if (!Configured || state == null) return;
            ClearSources();
            _offers.Clear();
            _active.Clear();
            _measures.Clear();
            _ready.Clear();
            _book.Clear();
            _journal.Clear();
            Started = state.GetBool("started", false);
            Now = state.GetLong("now", -1);
            LastPliegoDay = state.GetInt("pday", -1);
            Credit = Clamp(state.GetInt("credit", Office.StartCredit));
            Serial = Math.Max(0, state.GetInt("serial", 0));
            Pliegos = Math.Max(0, state.GetInt("pliegos", 0));
            TotalOffered = Math.Max(0, state.GetInt("offered", 0));
            TotalAccepted = Math.Max(0, state.GetInt("accepted", 0));
            TotalRefused = Math.Max(0, state.GetInt("refused", 0));
            TotalExpired = Math.Max(0, state.GetInt("expired", 0));
            TotalFulfilled = Math.Max(0, state.GetInt("fulfilled", 0));
            TotalFailed = Math.Max(0, state.GetInt("failed", 0));
            TotalAbandoned = Math.Max(0, state.GetInt("abandoned", 0));
            PastFulfilled = Math.Max(0, state.GetInt("pastFulfilled", 0));
            PastFailed = Math.Max(0, state.GetInt("pastFailed", 0));
            PastCampaigns = Math.Max(0, state.GetInt("pastCampaigns", 0));
            JsonArray offers = state.GetArray("offers", true);
            for (int i = 0; offers != null && i < offers.Count; i++)
            {
                JsonObject o = offers[i].AsObject();
                ContractDefinition d = Find(o.GetString("id", string.Empty));
                if (d == null || FindOffer(d.Id) != null) continue;
                _offers.Add(new ContractOffer(d, o.GetDouble("a", d.Amount), o.GetLong("i", 0), o.GetLong("x", 0)));
            }

            JsonArray active = state.GetArray("active", true);
            for (int i = 0; active != null && i < active.Count; i++)
            {
                JsonObject o = active[i].AsObject();
                ContractDefinition d = Find(o.GetString("id", string.Empty));
                if (d == null || FindActive(d.Id) != null) continue;
                var run = new ContractRun(d, o.GetInt("n", 0), o.GetDouble("a", d.Amount), o.GetLong("at", 0), o.GetLong("dl", 0), o.GetDouble("b", 0), o.GetDouble("f", 1))
                {
                    Delivered = Math.Max(0, o.GetDouble("d", 0)),
                    Progress = Math.Max(0, o.GetDouble("p", 0)),
                };
                _active.Add(run);
            }

            JsonArray measures = state.GetArray("measures", true);
            for (int i = 0; measures != null && i < measures.Count; i++)
            {
                JsonObject o = measures[i].AsObject();
                ContractDefinition d = Find(o.GetString("id", string.Empty));
                bool fail = o.GetBool("fail", false);
                if (d == null || FindMeasure(d, fail) != null || (fail ? d.FailEffects.Count : d.Effects.Count) == 0) continue;
                _measures.Add(new ContractMeasure(d, fail, o.GetLong("u", 0)));
            }

            JsonArray ready = state.GetArray("ready", true);
            for (int i = 0; ready != null && i < ready.Count; i++)
            {
                JsonObject o = ready[i].AsObject();
                string id = o.GetString("id", string.Empty);
                if (Find(id) != null) _ready[id] = o.GetLong("r", 0);
            }

            JsonArray book = state.GetArray("book", true);
            for (int i = 0; book != null && i < book.Count && _book.Count < MaxBook; i++)
            {
                JsonObject o = book[i].AsObject();
                ContractDefinition d = Find(o.GetString("id", string.Empty));
                if (d == null) continue;
                _book.Add(new ContractClosure
                {
                    Serial = o.GetInt("n", 0), Id = d.Id, Abbr = d.Abbr, Name = d.Name, End = (ContractEnd)Math.Max(0, Math.Min(2, o.GetInt("e", 0))),
                    Minute = o.GetLong("m", 0), Amount = o.GetDouble("a", 0), Progress = o.GetDouble("p", 0), CreditBefore = o.GetInt("cb", 0),
                    CreditAfter = o.GetInt("ca", 0), Received = o.GetString("r", string.Empty),
                });
            }

            JsonArray journal = state.GetArray("journal", true);
            for (int i = 0; journal != null && i < journal.Count && _journal.Count < MaxJournal; i++)
            {
                JsonObject o = journal[i].AsObject();
                _journal.Add(new KeyValuePair<long, string>(o.GetLong("m", 0), o.GetString("t", string.Empty)));
            }

            ApplyAll();
            Touch();
        }

        private void ClearSources()
        {
            if (_modifiers == null) return;
            for (int i = 0; i < _measures.Count; i++) _modifiers.ClearSource(_measures[i].Source);
        }

        private ContractDefinition Find(string id)
        {
            return id.Length > 0 && Catalog.Contracts.TryGet(id, out ContractDefinition d) && d.Kind == ContractKind.Contract ? d : null;
        }

        private static List<KeyValuePair<string, long>> Sorted(Dictionary<string, long> map)
        {
            var list = new List<KeyValuePair<string, long>>(map);
            list.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return list;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Started).Add(Now).Add(LastPliegoDay).Add(Credit).Add(Serial).Add(Pliegos).Add(TotalOffered).Add(TotalAccepted).Add(TotalRefused)
                .Add(TotalExpired).Add(TotalFulfilled).Add(TotalFailed).Add(TotalAbandoned).Add(PastFulfilled).Add(PastFailed).Add(PastCampaigns);
            hasher.Add(_offers.Count);
            for (int i = 0; i < _offers.Count; i++) hasher.Add(_offers[i].Id).Add(_offers[i].Amount).Add(_offers[i].IssuedAt).Add(_offers[i].ExpiresAt);
            hasher.Add(_active.Count);
            for (int i = 0; i < _active.Count; i++)
            {
                ContractRun r = _active[i];
                hasher.Add(r.Id).Add(r.Serial).Add(r.Amount).Add(r.AcceptedAt).Add(r.Deadline).Add(r.Baseline).Add(r.RewardFactor).Add(r.Delivered).Add(r.Progress);
            }

            hasher.Add(_measures.Count);
            for (int i = 0; i < _measures.Count; i++) hasher.Add(_measures[i].Definition.Id).Add(_measures[i].Fail).Add(_measures[i].Until);
            foreach (KeyValuePair<string, long> p in Sorted(_ready)) hasher.Add(p.Key).Add(p.Value);
            hasher.Add(_book.Count).Add(_journal.Count);
        }

        // ---------------------------------------------------------------- Legado del repliegue

        public JsonObject CaptureLegacy()
        {
            if (!Configured) return null;
            return new JsonObject().Set("credit", Credit).Set("fulfilled", PastFulfilled + TotalFulfilled).Set("failed", PastFailed + TotalFailed + TotalAbandoned)
                .Set("campaigns", PastCampaigns + (Started ? 1 : 0));
        }

        /// <summary>Recibe el crédito y los totales de las campañas anteriores; ofertas, contratos y medidas no pasan.</summary>
        public void ApplyLegacy(JsonObject legacy)
        {
            if (!Configured || legacy == null) return;
            Credit = Clamp(legacy.GetInt("credit", Office.StartCredit));
            PastFulfilled = Math.Max(0, legacy.GetInt("fulfilled", 0));
            PastFailed = Math.Max(0, legacy.GetInt("failed", 0));
            PastCampaigns = Math.Max(0, legacy.GetInt("campaigns", 0));
            Touch();
        }
    }
}
