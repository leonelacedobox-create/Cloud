using System.Collections.Generic;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Papel del sector dentro del perímetro (0.0.41).</summary>
    public enum SectorRole
    {
        /// <summary>Paso obligado sobre el río.</summary>
        Bridge = 0,

        /// <summary>Playa de vías y muelles de carga ferroviaria.</summary>
        RailYard = 1,

        /// <summary>Hospital y puesto de clasificación de bajas.</summary>
        Hospital = 2,

        /// <summary>Naves y talleres industriales.</summary>
        Industry = 3,

        /// <summary>Pista, hangares y zona de toma de helicópteros.</summary>
        Airfield = 4,

        /// <summary>Línea de contención frente a la zona infectada.</summary>
        Containment = 5,
    }

    /// <summary>Clase de acceso al perímetro de un sector (0.0.41).</summary>
    public enum ApproachKind
    {
        Road = 0,
        Bridge = 1,
        Riverbank = 2,
        Rail = 3,
        Street = 4,
        Building = 5,
        Sewer = 6,
        Open = 7,
        Runway = 8,
        Fence = 9,
    }

    /// <summary>Clase de posición de fortificación (0.0.41).</summary>
    public enum FieldPositionKind
    {
        /// <summary>Trinchera con pozos de tirador (posición de fuego).</summary>
        Trench = 0,

        /// <summary>Parapeto de sacos terreros (posición de fuego).</summary>
        Sandbags = 1,

        /// <summary>Búnker o nido de hormigón (posición de fuego).</summary>
        Bunker = 2,

        /// <summary>Alambrada de espino (obstáculo).</summary>
        Wire = 3,

        /// <summary>Barricada de vehículos, chatarra o escombro (obstáculo).</summary>
        Barricade = 4,

        /// <summary>Muro o valla de contención (obstáculo).</summary>
        Wall = 5,

        /// <summary>Torre o puesto de observación (vigilancia).</summary>
        Tower = 6,

        /// <summary>Proyector de iluminación (vigilancia nocturna).</summary>
        Searchlight = 7,
    }

    /// <summary>Función táctica de una posición según su clase.</summary>
    public enum FieldPositionRole
    {
        Fire = 0,
        Obstacle = 1,
        Watch = 2,
    }

    /// <summary>Acceso al perímetro de un sector: por dónde llega la presión.</summary>
    public sealed class ApproachDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public ApproachKind Kind { get; internal set; }

        /// <summary>Anchura del acceso en metros.</summary>
        public double WidthM { get; internal set; }

        /// <summary>Ocultación que ofrece al enemigo (0–1): reduce la vigilancia.</summary>
        public double Cover { get; internal set; }

        /// <summary>Fracción de la presión del sector que entra por este acceso (la suma del sector es 1).</summary>
        public double Exposure { get; internal set; }

        /// <summary>Lado del sector que da a un flanco: -1 izquierdo, 1 derecho, 0 frente.</summary>
        public int Flank { get; internal set; }

        public int Index { get; internal set; }
    }

    /// <summary>Posición de fortificación de un sector sobre uno de sus accesos.</summary>
    public sealed class FieldPositionDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public FieldPositionKind Kind { get; internal set; }

        public ApproachDefinition Approach { get; internal set; }

        /// <summary>Integridad máxima (puntos).</summary>
        public double Integrity { get; internal set; }

        /// <summary>Valor táctico (0–0.95): protección, retención u observación según la clase.</summary>
        public double Rating { get; internal set; }

        /// <summary>Construida al inicio de la campaña.</summary>
        public bool Built { get; internal set; }

        /// <summary>Material de construcción, desde Base Central (vacío en las construidas).</summary>
        public ItemBundle Cost { get; internal set; }

        /// <summary>Horas de una sección de zapadores para construirla.</summary>
        public double BuildHours { get; internal set; }

        /// <summary>Autorización exigida para construirla (vacía: ninguna).</summary>
        public string Unlock { get; internal set; }

        public string Description { get; internal set; }

        public int Index { get; internal set; }

        public FieldPositionRole Role => RoleOf(Kind);

        public static FieldPositionRole RoleOf(FieldPositionKind kind)
        {
            switch (kind)
            {
                case FieldPositionKind.Wire:
                case FieldPositionKind.Barricade:
                case FieldPositionKind.Wall:
                    return FieldPositionRole.Obstacle;
                case FieldPositionKind.Tower:
                case FieldPositionKind.Searchlight:
                    return FieldPositionRole.Watch;
                default:
                    return FieldPositionRole.Fire;
            }
        }
    }

    /// <summary>
    /// Estructura del perímetro de un sector (perimeter.json, 0.0.41): papel, frente en metros,
    /// sectores de flanco, plazas de guarnición, secciones de zapadores, accesos y posiciones de
    /// fortificación.
    /// </summary>
    public sealed class PerimeterDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name => Sector != null ? Sector.Name : Id;

        public SectorDefinition Sector { get; internal set; }

        public SectorRole Role { get; internal set; }

        /// <summary>Descripción del papel del sector ("PASO DEL RÍO").</summary>
        public string RoleText { get; internal set; }

        /// <summary>Frente defendido en metros.</summary>
        public double FrontageM { get; internal set; }

        /// <summary>Sector de flanco izquierdo y derecho (anillo del perímetro).</summary>
        public SectorDefinition Left { get; internal set; }

        public SectorDefinition Right { get; internal set; }

        /// <summary>Plazas de escuadra de la guarnición del sector.</summary>
        public int GarrisonSlots { get; internal set; }

        /// <summary>Secciones de zapadores destacadas en el sector.</summary>
        public int Engineers { get; internal set; }

        public IReadOnlyList<ApproachDefinition> Approaches { get; internal set; }

        public IReadOnlyList<FieldPositionDefinition> Positions { get; internal set; }

        /// <summary>Guarnición inicial: escuadras y su puesto (0.0.42).</summary>
        public IReadOnlyList<GarrisonPostDefinition> Garrison { get; internal set; } = new GarrisonPostDefinition[0];

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public int Index { get; internal set; }
    }
}
