using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Retaguardia.Core;
using Retaguardia.Core.Commands;
using Retaguardia.Data;
using Retaguardia.Data.Items;

namespace Retaguardia.Headless
{
    /// <summary>
    /// Generador de órdenes del mando por reflexión (0.0.89): reúne todas las órdenes concretas del juego y las construye con
    /// argumentos tomados del catálogo y del estado vivo de la partida (identificadores, números de serie, indicativos) o
    /// hostiles (vacíos, nulos, negativos, NaN, infinitos, desbordes, enumerados fuera de rango). Determinista con su semilla:
    /// dos partidas gemelas reciben exactamente la misma serie.
    /// </summary>
    internal sealed class CommandFuzzer
    {
        /// <summary>Probabilidad de un valor hostil frente a uno verosímil.</summary>
        public const double HostileShare = 0.3;

        private static readonly double[] HostileDoubles =
        {
            0, -1, -0.5, double.NaN, double.PositiveInfinity, double.NegativeInfinity, 1e300, -1e300, double.Epsilon, double.MaxValue, double.MinValue,
        };

        private static readonly double[] PlainDoubles = { 0.25, 0.5, 1, 2, 3, 5, 10, 25, 50, 100, 250, 1000 };

        private static readonly long[] HostileInts = { 0, -1, -2, int.MaxValue, int.MinValue, 999999, -999999 };

        private static readonly string[] HostileStrings = { null, string.Empty, "   ", "x.inexistente", "loc.base\0", "' OR 1=1", "Ñ\u202E\u200B" };

        private readonly Random _rng;
        private readonly List<ConstructorInfo> _orders;
        private readonly List<string> _ids = new List<string>();
        private readonly List<long> _numbers = new List<long>();
        private readonly Dictionary<Type, List<object>> _definitions = new Dictionary<Type, List<object>>();
        private readonly Dictionary<Type, List<object>> _byAssignable = new Dictionary<Type, List<object>>();
        private int _itemCount;

        public CommandFuzzer(int seed)
        {
            _rng = new Random(seed);
            _orders = Orders();
        }

        /// <summary>Tipos de orden concretos encontrados.</summary>
        public int OrderTypes => _orders.Select(c => c.DeclaringType).Distinct().Count();

        public int Constructors => _orders.Count;

        public int Built { get; private set; }

        /// <summary>Órdenes que su propio constructor rechazó (validación de argumentos).</summary>
        public int Rejected { get; private set; }

        public HashSet<string> Covered { get; } = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Todas las órdenes concretas con constructor público de los ensamblados del juego, en orden estable.</summary>
        public static List<ConstructorInfo> Orders()
        {
            var list = new List<ConstructorInfo>();
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies().Where(x => (x.GetName().Name ?? string.Empty).StartsWith("Retaguardia", StringComparison.Ordinal))
                .OrderBy(x => x.GetName().Name, StringComparer.Ordinal))
            {
                if (a.GetName().Name == "Retaguardia.Headless" || a.GetName().Name == "Retaguardia.Tests") continue;
                Type[] types;
                try
                {
                    types = a.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types.Where(t => t != null).ToArray();
                }

                foreach (Type t in types.Where(t => t.IsClass && !t.IsAbstract && typeof(ISimCommand).IsAssignableFrom(t)).OrderBy(t => t.FullName, StringComparer.Ordinal))
                {
                    list.AddRange(t.GetConstructors(BindingFlags.Public | BindingFlags.Instance).OrderBy(c => Signature(c), StringComparer.Ordinal));
                }
            }

            return list;
        }

        public static string Signature(ConstructorInfo c) => c.DeclaringType.Name + "(" + string.Join(", ", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";

        /// <summary>Recoge del catálogo y del estado vivo los valores verosímiles (identificadores, números, definiciones).</summary>
        public void Harvest(GameManager game)
        {
            _ids.Clear();
            _numbers.Clear();
            _definitions.Clear();
            _byAssignable.Clear();
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var seenNumbers = new HashSet<long>();
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            _itemCount = catalog.Items.Count;
            for (int i = 0; i < catalog.Items.Count; i++) AddId(catalog.Items[i].Id, seenIds);
            foreach (PropertyInfo p in catalog.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                if (p.GetIndexParameters().Length > 0 || p.PropertyType == typeof(string) || !typeof(IEnumerable).IsAssignableFrom(p.PropertyType)) continue;
                object value = Safe(() => p.GetValue(catalog));
                if (!(value is IEnumerable e)) continue;
                foreach (object o in e)
                {
                    if (o == null) continue;
                    Type t = o.GetType();
                    if (!_definitions.TryGetValue(t, out List<object> list)) _definitions[t] = list = new List<object>();
                    if (!list.Contains(o)) list.Add(o);
                    if (t.GetProperty("Id")?.GetValue(o) is string id) AddId(id, seenIds);
                }
            }

            IReadOnlyList<object> services = game.Context.Services.All;
            for (int s = 0; s < services.Count; s++)
            {
                object service = services[s];
                foreach (PropertyInfo p in service.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    if (p.GetIndexParameters().Length > 0 || p.PropertyType == typeof(string) || !p.PropertyType.IsGenericType) continue;
                    if (!typeof(IEnumerable).IsAssignableFrom(p.PropertyType)) continue;
                    object value = Safe(() => p.GetValue(service));
                    if (!(value is IEnumerable e)) continue;
                    int n = 0;
                    foreach (object o in e)
                    {
                        if (o == null || ++n > 200) break;
                        if (o is string text)
                        {
                            AddId(text, seenIds);
                            continue;
                        }

                        Type t = o.GetType();
                        if (t.IsPrimitive) continue;
                        foreach (string name in new[] { "Id", "Callsign", "LocationId", "Key", "Label" })
                        {
                            object v = Safe(() => t.GetProperty(name)?.GetValue(o));
                            if (v is string id) AddId(id, seenIds);
                            else if (v is int k && seenNumbers.Add(k)) _numbers.Add(k);
                        }

                        foreach (string name in new[] { "Number", "Serial", "Ticket", "Index" })
                        {
                            object v = Safe(() => t.GetProperty(name)?.GetValue(o));
                            if (v is int k && seenNumbers.Add(k)) _numbers.Add(k);
                            else if (v is long l && seenNumbers.Add(l)) _numbers.Add(l);
                        }
                    }
                }
            }

            for (int k = 1; k <= 12; k++)
            {
                if (seenNumbers.Add(k)) _numbers.Add(k);
            }
        }

        /// <summary>La próxima orden de la serie: una por constructor en rotación barajada; null si el constructor la rechaza.</summary>
        public ISimCommand Next(out string description)
        {
            ConstructorInfo c = _orders[_rng.Next(_orders.Count)];
            ParameterInfo[] ps = c.GetParameters();
            var args = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++) args[i] = Make(ps[i].ParameterType, ps[i].Name, 0);
            description = c.DeclaringType.Name + "(" + string.Join(", ", args.Select(Describe)) + ")";
            try
            {
                var command = (ISimCommand)c.Invoke(args);
                Built++;
                Covered.Add(c.DeclaringType.Name);
                return command;
            }
            catch (TargetInvocationException)
            {
                Rejected++;
                return null;
            }
        }

        private void AddId(string id, HashSet<string> seen)
        {
            if (!string.IsNullOrWhiteSpace(id) && seen.Add(id)) _ids.Add(id);
        }

        private bool Hostile() => _rng.NextDouble() < HostileShare;

        private object Make(Type t, string name, int depth)
        {
            Type nullable = Nullable.GetUnderlyingType(t);
            if (nullable != null) return _rng.Next(4) == 0 ? null : Make(nullable, name, depth);
            if (t == typeof(string)) return Hostile() || _ids.Count == 0 ? HostileStrings[_rng.Next(HostileStrings.Length)] : _ids[_rng.Next(_ids.Count)];
            if (t == typeof(bool)) return _rng.Next(2) == 0;
            if (t == typeof(double) || t == typeof(float))
            {
                double v = Hostile() ? HostileDoubles[_rng.Next(HostileDoubles.Length)] : PlainDoubles[_rng.Next(PlainDoubles.Length)];
                return t == typeof(float) ? (object)(float)v : v;
            }

            if (t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(byte))
            {
                long v = Hostile() || _numbers.Count == 0 ? HostileInts[_rng.Next(HostileInts.Length)] : _numbers[_rng.Next(_numbers.Count)];
                if (t == typeof(long)) return v;
                if (t == typeof(int)) return unchecked((int)v);
                if (t == typeof(short)) return unchecked((short)v);
                return unchecked((byte)v);
            }

            if (t.IsEnum)
            {
                Array values = Enum.GetValues(t);
                if (Hostile() || values.Length == 0) return Enum.ToObject(t, _rng.Next(2) == 0 ? 999 : -1);
                return values.GetValue(_rng.Next(values.Length));
            }

            if (t == typeof(ItemId))
            {
                if (Hostile()) return _rng.Next(2) == 0 ? ItemId.None : new ItemId(_itemCount + 7);
                return new ItemId(_rng.Next(Math.Max(1, _itemCount)));
            }

            if (t.IsArray)
            {
                Type e = t.GetElementType();
                int n = _rng.Next(4);
                Array a = Array.CreateInstance(e, n);
                for (int i = 0; i < n; i++) a.SetValue(Make(e, name, depth + 1), i);
                return a;
            }

            if (t.IsGenericType)
            {
                Type g = t.GetGenericTypeDefinition();
                Type[] args = t.GetGenericArguments();
                if (args.Length == 1 && (g == typeof(IEnumerable<>) || g == typeof(IReadOnlyList<>) || g == typeof(IList<>) || g == typeof(List<>)
                    || g == typeof(ICollection<>) || g == typeof(IReadOnlyCollection<>)))
                {
                    var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(args[0]));
                    int n = _rng.Next(4);
                    for (int i = 0; i < n; i++) list.Add(Make(args[0], name, depth + 1));
                    return list;
                }

                if (args.Length == 2 && (g == typeof(IReadOnlyDictionary<,>) || g == typeof(IDictionary<,>) || g == typeof(Dictionary<,>)))
                {
                    var map = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(args));
                    int n = _rng.Next(3);
                    for (int i = 0; i < n; i++)
                    {
                        object key = Make(args[0], name, depth + 1);
                        if (key != null && !map.Contains(key)) map[key] = Make(args[1], name, depth + 1);
                    }

                    return map;
                }
            }

            List<object> pool = Assignable(t);
            if (pool.Count > 0) return _rng.Next(10) == 0 ? null : pool[_rng.Next(pool.Count)];
            if (depth < 3 && !t.IsInterface && !t.IsAbstract && !typeof(Delegate).IsAssignableFrom(t))
            {
                ConstructorInfo[] ctors = t.GetConstructors(BindingFlags.Public | BindingFlags.Instance).OrderBy(c => c.GetParameters().Length).ToArray();
                if (ctors.Length > 0)
                {
                    ConstructorInfo c = ctors[_rng.Next(ctors.Length)];
                    ParameterInfo[] ps = c.GetParameters();
                    var args = new object[ps.Length];
                    for (int i = 0; i < ps.Length; i++) args[i] = Make(ps[i].ParameterType, ps[i].Name, depth + 1);
                    try
                    {
                        return c.Invoke(args);
                    }
                    catch (TargetInvocationException)
                    {
                        return t.IsValueType ? Activator.CreateInstance(t) : null;
                    }
                }
            }

            return t.IsValueType ? Activator.CreateInstance(t) : null;
        }

        private List<object> Assignable(Type t)
        {
            if (_byAssignable.TryGetValue(t, out List<object> list)) return list;
            list = new List<object>();
            foreach (KeyValuePair<Type, List<object>> pair in _definitions.OrderBy(p => p.Key.FullName, StringComparer.Ordinal))
            {
                if (t.IsAssignableFrom(pair.Key)) list.AddRange(pair.Value);
            }

            _byAssignable[t] = list;
            return list;
        }

        private static object Safe(Func<object> read)
        {
            try
            {
                return read();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Los caracteres de control de una cadena hostil se escriben como \uXXXX para que el informe siga siendo texto.</summary>
        private static string Visible(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char ch in s)
            {
                if (char.IsControl(ch)) sb.Append("\\u").Append(((int)ch).ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
                else sb.Append(ch);
            }

            return sb.ToString();
        }

        private static string Describe(object value)
        {
            switch (value)
            {
                case null: return "null";
                case string s: return "\"" + Visible(s.Length > 24 ? s.Substring(0, 24) + "…" : s) + "\"";
                case double d: return d.ToString("R", CultureInfo.InvariantCulture);
                case float f: return f.ToString("R", CultureInfo.InvariantCulture);
                case IList l: return "[" + l.Count + "]";
                case IDictionary m: return "{" + m.Count + "}";
                default:
                    Type t = value.GetType();
                    if (t.IsPrimitive || t.IsEnum) return Convert.ToString(value, CultureInfo.InvariantCulture);
                    object id = t.GetProperty("Id")?.GetValue(value);
                    return t.Name + (id != null ? ":" + id : string.Empty);
            }
        }
    }
}
