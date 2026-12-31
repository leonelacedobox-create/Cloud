using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Timing;
using Retaguardia.Core.Trends;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Simulation.Weather
{
    /// <summary>Tramo de tiempo ya cumplido o en curso: estado, minuto de comienzo y de fin.</summary>
    public readonly struct WeatherSpell
    {
        public WeatherSpell(WeatherDefinition definition, long from, long to)
        {
            Definition = definition;
            From = from;
            To = to;
        }

        public WeatherDefinition Definition { get; }

        /// <summary>Minuto de campaña en que empezó.</summary>
        public long From { get; }

        /// <summary>Minuto de campaña en que terminó.</summary>
        public long To { get; }

        public long Minutes => Math.Max(0, To - From);
    }

    /// <summary>
    /// Tiempo en el teatro de operaciones (0.0.81). Un solo estado a la vez, con su duración sorteada al empezar y el estado
    /// siguiente ya decidido entre los pasos del catálogo que pueden empezar en la fase del día del cambio: la previsión
    /// del parte meteorológico es la que se cumple. Sus efectos van al registro de modificadores como la fuente
    /// <see cref="Source"/>; los subsistemas los leen como cualquier otro modificador.
    /// </summary>
    public sealed class WeatherState : ISaveParticipant, IStateHashContributor
    {
        public const string Key = "sim.weather";

        /// <summary>Fuente de modificadores del tiempo.</summary>
        public const string Source = "sim.weather";

        public const string RandomStream = "sim.weather";

        /// <summary>Gravedad del estado en curso (0 a 3).</summary>
        public const string SeverityGauge = "sim.weather.severity";

        /// <summary>Horas hasta el próximo cambio previsto.</summary>
        public const string HoursGauge = "sim.weather.hours";

        /// <summary>Minutos de preaviso de un estado serio o grave.</summary>
        public const int WarningMinutes = 60;

        /// <summary>Gravedad desde la que se da aviso previo.</summary>
        public const int WarningSeverity = 2;

        /// <summary>Tramos cumplidos que se conservan (los más recientes primero).</summary>
        public const int HistorySpells = 24;

        private readonly List<WeatherSpell> _history = new List<WeatherSpell>();
        private readonly ModifierRegistry _modifiers;
        private readonly long[] _minutesIn;
        private readonly int[] _spellsOf;
        private readonly StatModifier[] _grounded = { new StatModifier(StatKeys.AirGrounded, ModifierKind.Add, 1) };
        private readonly List<StatModifier> _scratch = new List<StatModifier>();

        public WeatherState(WeatherCatalog catalog, ModifierRegistry modifiers, bool dynamic)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _modifiers = modifiers;
            Dynamic = dynamic;
            Current = catalog.Initial;
            Next = catalog.Initial;
            _minutesIn = new long[catalog.Count];
            _spellsOf = new int[catalog.Count];
        }

        public WeatherCatalog Catalog { get; }

        /// <summary>
        /// El tiempo cambia; sin ello se queda en el estado inicial. Lo fija la configuración al abrir la campaña y viaja con
        /// la partida: una campaña cargada conserva su régimen sea cual sea la configuración de la carga.
        /// </summary>
        public bool Dynamic { get; private set; }

        /// <summary>El tiempo empezó a contar (primer ciclo de la partida o de la carga de una partida sin tiempo).</summary>
        public bool Started { get; private set; }

        public WeatherDefinition Current { get; private set; }

        /// <summary>Minuto de campaña en que empezó el estado en curso.</summary>
        public long Since { get; private set; }

        /// <summary>Minuto de campaña del cambio previsto (sin cambios: <see cref="long.MaxValue"/>).</summary>
        public long Until { get; private set; } = long.MaxValue;

        /// <summary>Estado que sigue al en curso, ya decidido.</summary>
        public WeatherDefinition Next { get; private set; }

        /// <summary>Ya se dio el aviso previo del estado siguiente.</summary>
        public bool Warned { get; private set; }

        /// <summary>Último minuto de campaña medido.</summary>
        public long Minute { get; private set; }

        /// <summary>Cambios de tiempo desde el comienzo.</summary>
        public int Changes { get; private set; }

        /// <summary>Avisos previos emitidos.</summary>
        public int Warnings { get; private set; }

        /// <summary>Partes meteorológicos emitidos (comienzo y cambios).</summary>
        public int Reports { get; private set; }

        /// <summary>Cambia con cada cambio de estado o aviso.</summary>
        public int Revision { get; private set; }

        public string LastReport { get; private set; } = string.Empty;

        /// <summary>Tramos cumplidos, el más reciente primero.</summary>
        public IReadOnlyList<WeatherSpell> History => _history;

        /// <summary>Los despegues del puente aéreo están suspendidos.</summary>
        public bool Grounded => Started && Current != null && Current.Grounded;

        public bool HasForecast => Started && Dynamic && Until != long.MaxValue;

        /// <summary>Minutos que lleva medidos el estado indicado (con el tramo en curso).</summary>
        public long MinutesIn(WeatherDefinition d) => d != null && d.Index < _minutesIn.Length ? _minutesIn[d.Index] : 0;

        /// <summary>Tramos que ha tenido el estado indicado (con el en curso).</summary>
        public int SpellsOf(WeatherDefinition d) => d != null && d.Index < _spellsOf.Length ? _spellsOf[d.Index] : 0;

        public double HoursLeft(long minute) => !HasForecast ? 0 : Math.Max(0, Until - minute) / 60.0;

        /// <summary>Registra los indicadores del tiempo.</summary>
        public void RegisterGauges(GaugeRegistry gauges)
        {
            if (gauges == null) return;
            gauges.Register(SeverityGauge, () => Started && Current != null ? Current.Severity : 0);
            gauges.Register(HoursGauge, () => HoursLeft(Minute));
        }

        /// <summary>
        /// Un minuto de campaña. Devuelve el parte del minuto (comienzo, cambio o aviso) o vacío. <paramref name="phaseAt"/>
        /// da la fase del día de un minuto de campaña, para elegir el estado siguiente.
        /// </summary>
        public string Advance(long minute, DayPhase phase, DeterministicRandom rng, Func<long, DayPhase> phaseAt)
        {
            Minute = minute;
            if (!Started)
            {
                Started = true;
                Since = minute;
                Current = Catalog.Initial;
                _spellsOf[Current.Index]++;
                Apply();
                Revision++;
                _minutesIn[Current.Index]++;
                if (!Dynamic) return string.Empty;

                // Sin tiempo cambiante no hay parte: el estado inicial rige sin novedad.
                Plan(minute, rng, phaseAt);
                Reports++;
                LastReport = Bulletin(true);
                return LastReport;
            }

            string text = string.Empty;
            if (Dynamic && minute >= Until)
            {
                WeatherDefinition before = Current;
                _history.Insert(0, new WeatherSpell(Current, Since, Until));
                if (_history.Count > HistorySpells) _history.RemoveAt(_history.Count - 1);
                Current = Next ?? Catalog.Initial;
                Since = Until;
                _spellsOf[Current.Index]++;
                Changes++;
                Warned = false;
                Plan(Since, rng, phaseAt);
                Apply();
                Revision++;
                Reports++;
                text = LastReport = Bulletin(false, before);
            }
            else if (Dynamic && !Warned && Next != null && Next.Severity >= WarningSeverity && Until - minute <= WarningMinutes)
            {
                Warned = true;
                Warnings++;
                Revision++;
                text = Warning(minute);
            }

            _minutesIn[Current.Index]++;
            return text;
        }

        /// <summary>Sortea la duración del estado en curso y decide el siguiente para la fase del día del cambio.</summary>
        private void Plan(long from, DeterministicRandom rng, Func<long, DayPhase> phaseAt)
        {
            double hours = Current.MinHours + (Current.MaxHours - Current.MinHours) * rng.NextDouble();
            Until = from + Math.Max(30, (long)Math.Round(hours * 60));
            Next = Pick(Current, phaseAt(Until), rng.NextDouble()) ?? Catalog.Initial;
        }

        /// <summary>Paso elegido con la tirada [0, 1) entre los que pueden empezar en la fase; nulo si ninguno.</summary>
        public static WeatherDefinition Pick(WeatherDefinition from, DayPhase phase, double roll)
        {
            if (from == null) return null;
            double total = 0;
            for (int i = 0; i < from.Next.Count; i++)
            {
                WeatherTransition t = from.Next[i];
                if (t.Target != null && t.Target.AllowsOnset(phase)) total += t.Weight;
            }

            if (total <= 0) return null;
            double at = roll * total;
            WeatherDefinition last = null;
            for (int i = 0; i < from.Next.Count; i++)
            {
                WeatherTransition t = from.Next[i];
                if (t.Target == null || !t.Target.AllowsOnset(phase)) continue;
                last = t.Target;
                if (at < t.Weight) return t.Target;
                at -= t.Weight;
            }

            return last;
        }

        /// <summary>Pone en vigor los efectos del estado en curso (sin empezar, ninguno).</summary>
        public void Apply()
        {
            if (_modifiers == null) return;
            if (!Started || Current == null)
            {
                _modifiers.ClearSource(Source);
                return;
            }

            _scratch.Clear();
            for (int i = 0; i < Current.Effects.Count; i++) _scratch.Add(Current.Effects[i]);
            if (Current.Grounded) _scratch.Add(_grounded[0]);
            if (_scratch.Count == 0) _modifiers.ClearSource(Source);
            else _modifiers.SetSource(Source, _scratch);
        }

        // ------------------------------------------------------------ Textos

        public static string Clock(long minute)
        {
            long m = ((minute % 1440) + 1440) % 1440;
            return (m / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (m % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>"D+2 14:40" a partir del minuto de campaña.</summary>
        public static string Stamp(long minute) => "D+" + (minute / 1440).ToString(CultureInfo.InvariantCulture) + " " + Clock(minute);

        /// <summary>Duración legible: "3 H 20 MIN", "45 MIN".</summary>
        public static string Span(long minutes)
        {
            minutes = Math.Max(0, minutes);
            long h = minutes / 60, m = minutes % 60;
            if (h == 0) return m.ToString(CultureInfo.InvariantCulture) + " MIN";
            return h.ToString(CultureInfo.InvariantCulture) + " H" + (m > 0 ? " " + m.ToString(CultureInfo.InvariantCulture) + " MIN" : string.Empty);
        }

        /// <summary>El mismo texto que <see cref="Clock"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.89).</summary>
        public static Core.Text.TextComposer AddClock(Core.Text.TextComposer into, long minute)
        {
            long m = ((minute % 1440) + 1440) % 1440;
            return into.Add(m / 60, "00").Add(':').Add(m % 60, "00");
        }

        /// <summary>El mismo texto que <see cref="Stamp"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.89).</summary>
        public static Core.Text.TextComposer AddStamp(Core.Text.TextComposer into, long minute) => AddClock(into.Add("D+").Add(minute / 1440, "0").Add(' '), minute);

        /// <summary>El mismo texto que <see cref="Span"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.89).</summary>
        public static Core.Text.TextComposer AddSpan(Core.Text.TextComposer into, long minutes)
        {
            minutes = Math.Max(0, minutes);
            long h = minutes / 60, m = minutes % 60;
            if (h == 0) return into.Add(m, "0").Add(" MIN");
            into.Add(h, "0").Add(" H");
            return m > 0 ? into.Add(' ').Add(m, "0").Add(" MIN") : into;
        }

        private string Bulletin(bool opening, WeatherDefinition before = null)
        {
            var sb = new StringBuilder("PARTE METEOROLÓGICO: ");
            sb.Append(Current.Name).Append(opening ? " EN EL TEATRO DE OPERACIONES" : string.Empty).Append(". ").Append(Current.Summary);
            string effects = WeatherEffects.Text(Current);
            sb.Append(effects.Length > 0 ? ": " + effects : string.Empty).Append('.');
            if (Current.Grounded) sb.Append(" SE SUSPENDEN LOS DESPEGUES DEL PUENTE AÉREO.");
            else if (before != null && before.Grounded) sb.Append(" SE REANUDAN LOS DESPEGUES DEL PUENTE AÉREO.");
            if (HasForecast) sb.Append(" PREVISTO HASTA LAS ").Append(Clock(Until)).Append("; DESPUÉS, ").Append(Next.Name).Append('.');
            else sb.Append(" SIN CAMBIOS PREVISTOS.");
            return sb.ToString();
        }

        private string Warning(long minute)
        {
            var sb = new StringBuilder("AVISO METEOROLÓGICO: ");
            sb.Append(Next.Name).Append(" PREVISTO HACIA LAS ").Append(Clock(Until)).Append(" (EN ").Append(Span(Until - minute)).Append("). ").Append(Next.Summary);
            string effects = WeatherEffects.Text(Next);
            sb.Append(effects.Length > 0 ? ": " + effects : string.Empty).Append('.');
            if (Next.Grounded) sb.Append(" LOS VUELOS QUE NO DESPEGUEN ANTES QUEDARÁN EN TIERRA.");
            return sb.ToString();
        }

        // ------------------------------------------------------------ Guardado

        public string SaveKey => Key;

        public JsonObject CaptureState()
        {
            var minutes = new JsonObject();
            var spells = new JsonObject();
            for (int i = 0; i < Catalog.Count; i++)
            {
                if (_minutesIn[i] > 0) minutes.Set(Catalog.All[i].Id, _minutesIn[i]);
                if (_spellsOf[i] > 0) spells.Set(Catalog.All[i].Id, _spellsOf[i]);
            }

            var history = new JsonArray();
            for (int i = 0; i < _history.Count; i++)
            {
                history.Add(new JsonObject().Set("id", _history[i].Definition.Id).Set("from", _history[i].From).Set("to", _history[i].To));
            }

            return new JsonObject()
                .Set("dynamic", Dynamic).Set("started", Started).Set("current", Current.Id).Set("since", Since).Set("until", Until).Set("next", Next != null ? Next.Id : null)
                .Set("warned", Warned).Set("minute", Minute).Set("changes", Changes).Set("warnings", Warnings).Set("reports", Reports).Set("last", LastReport)
                .Set("minutes", minutes).Set("spells", spells).Set("history", history);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Dynamic = state.GetBool("dynamic", Dynamic);
            Started = state.GetBool("started", false);
            WeatherDefinition current = Catalog.Get(state.GetString("current", string.Empty));
            if (current == null)
            {
                if (Started) context?.Warn("PARTE METEOROLÓGICO: ESTADO DEL TIEMPO '" + state.GetString("current", "?") + "' RETIRADO DEL CATÁLOGO: SE REANUDA CON " + Catalog.Initial.Name);
                current = Catalog.Initial;
            }

            Current = current;
            Since = state.GetLong("since", 0);
            Until = state.GetLong("until", long.MaxValue);
            Next = Catalog.Get(state.GetString("next", string.Empty));
            if (Next == null)
            {
                if (Started && Dynamic) context?.Warn("PARTE METEOROLÓGICO: ESTADO PREVISTO '" + state.GetString("next", "?") + "' RETIRADO DEL CATÁLOGO: SE SUSTITUYE POR " + Catalog.Initial.Name);
                Next = Catalog.Initial;
            }

            if (!Dynamic)
            {
                Until = long.MaxValue;
                Next = Current;
            }
            else if (Started && Until == long.MaxValue)
            {
                // Cambio previsto ilegible: el estado en curso dura su máximo desde el último minuto medido.
                Until = state.GetLong("minute", Since) + Math.Max(30, (long)Math.Round(Current.MaxHours * 60));
                Next = Pick(Current, DayPhase.Day, 0) ?? Catalog.Initial;
            }

            Warned = state.GetBool("warned", false);
            Minute = state.GetLong("minute", 0);
            Changes = state.GetInt("changes", 0);
            Warnings = state.GetInt("warnings", 0);
            Reports = state.GetInt("reports", 0);
            LastReport = state.GetString("last", string.Empty);
            Array.Clear(_minutesIn, 0, _minutesIn.Length);
            Array.Clear(_spellsOf, 0, _spellsOf.Length);
            JsonObject minutes = Object(state, "minutes");
            JsonObject spells = Object(state, "spells");
            for (int i = 0; i < Catalog.Count; i++)
            {
                string id = Catalog.All[i].Id;
                if (minutes != null) _minutesIn[i] = Math.Max(0, minutes.GetLong(id, 0));
                if (spells != null) _spellsOf[i] = Math.Max(0, spells.GetInt(id, 0));
            }

            _history.Clear();
            JsonArray history = state.GetArray("history", true);
            int dropped = 0;
            for (int i = 0; history != null && i < history.Count; i++)
            {
                JsonObject o = history[i].AsObject();
                WeatherDefinition d = Catalog.Get(o.GetString("id", string.Empty));
                if (d == null)
                {
                    dropped++;
                    continue;
                }

                if (_history.Count < HistorySpells) _history.Add(new WeatherSpell(d, o.GetLong("from", 0), o.GetLong("to", 0)));
            }

            if (dropped > 0) context?.Warn("PARTE METEOROLÓGICO: " + dropped + " TRAMOS DEL HISTORIAL CON ESTADOS RETIRADOS: DESCARTADOS");
            Apply();
            Revision++;
        }

        private static JsonObject Object(JsonObject state, string key)
        {
            JsonValue v;
            return state.TryGet(key, out v) && v.Type == JsonType.Object ? (JsonObject)v : null;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Key).Add(Dynamic).Add(Started).Add(Current.Id).Add(Since).Add(Until).Add(Next != null ? Next.Id : string.Empty).Add(Warned).Add(Minute)
                .Add(Changes).Add(Warnings).Add(Reports);
            for (int i = 0; i < _minutesIn.Length; i++) hasher.Add(_minutesIn[i]).Add(_spellsOf[i]);
            hasher.Add(_history.Count);
            for (int i = 0; i < _history.Count; i++) hasher.Add(_history[i].Definition.Id).Add(_history[i].From).Add(_history[i].To);
        }
    }
}
