using System;
using System.Collections.Generic;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;

namespace Retaguardia.SaveSystem
{
    /// <summary>Migración de un esquema al siguiente. Opera sobre el árbol JSON completo.</summary>
    public interface ISaveMigration
    {
        int FromSchema { get; }

        string Description { get; }

        void Migrate(JsonObject document);
    }

    /// <summary>Migración definida por delegado (para migraciones simples y pruebas).</summary>
    public sealed class DelegateMigration : ISaveMigration
    {
        private readonly Action<JsonObject> _migrate;

        public DelegateMigration(int fromSchema, string description, Action<JsonObject> migrate)
        {
            FromSchema = fromSchema;
            Description = description ?? string.Empty;
            _migrate = migrate ?? throw new ArgumentNullException(nameof(migrate));
        }

        public int FromSchema { get; }

        public string Description { get; }

        public void Migrate(JsonObject document) => _migrate(document);
    }

    /// <summary>
    /// Encadena migraciones desde el esquema del archivo hasta el actual. Una partida de un
    /// esquema posterior al soportado se rechaza (no se degrada nunca).
    /// </summary>
    public sealed class SaveMigrator
    {
        private readonly SortedDictionary<int, ISaveMigration> _steps = new SortedDictionary<int, ISaveMigration>();

        public SaveMigrator(int currentSchema = SaveDocument.CurrentSchema)
        {
            CurrentSchema = currentSchema;
            foreach (ISaveMigration m in BuiltInMigrations.All())
            {
                if (m.FromSchema < currentSchema) Register(m);
            }
        }

        public int CurrentSchema { get; }

        public SaveMigrator Register(ISaveMigration migration)
        {
            if (migration == null) throw new ArgumentNullException(nameof(migration));
            if (migration.FromSchema < 0 || migration.FromSchema >= CurrentSchema)
            {
                throw new ArgumentOutOfRangeException(nameof(migration), "Esquema de origen fuera de rango.");
            }

            _steps[migration.FromSchema] = migration;
            return this;
        }

        /// <summary>Aplica las migraciones necesarias; devuelve la descripción de cada paso.</summary>
        public List<string> Migrate(JsonObject document)
        {
            var applied = new List<string>();
            int schema = document.GetInt("schema");
            if (schema > CurrentSchema)
            {
                throw new SaveDataException("Partida de esquema " + schema + ", posterior al soportado (" + CurrentSchema + "). Actualice el juego.");
            }

            while (schema < CurrentSchema)
            {
                ISaveMigration step;
                if (!_steps.TryGetValue(schema, out step))
                {
                    throw new SaveDataException("No existe migración desde el esquema " + schema + ".");
                }

                try
                {
                    step.Migrate(document);
                }
                catch (JsonException ex)
                {
                    throw new SaveDataException("Migración " + schema + "→" + (schema + 1) + " fallida: " + ex.Message, ex);
                }

                schema++;
                document.Set("schema", schema);
                applied.Add("ESQUEMA " + (schema - 1) + "→" + schema + ": " + step.Description);
            }

            return applied;
        }
    }

    /// <summary>Migraciones del juego, una por cada cambio de esquema publicado.</summary>
    internal static class BuiltInMigrations
    {
        public static IEnumerable<ISaveMigration> All()
        {
            // Esquema 1 es el primero publicado (0.0.4): todavía no hay migraciones.
            yield break;
        }
    }
}
