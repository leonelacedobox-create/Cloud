using Retaguardia.Core.Timing;

namespace Retaguardia.Combat.Garrison
{
    /// <summary>
    /// Asiento de la relación de bajas de la guarnición (0.0.43): filiación, empleo y nombre del
    /// hombre, plaza, escuadra, sector, lugar, grupo fecha-hora, desenlace, veteranía y, para los
    /// heridos leves, si ya recibió el alta.
    /// </summary>
    public sealed class CasualtyRecord
    {
        internal CasualtyRecord(int serial, string name, string role, string squad, string sector, string place, long time, CasualtyKind kind, Veterancy veterancy)
        {
            Serial = serial;
            Name = name;
            Role = role;
            Squad = squad;
            Sector = sector;
            Place = place;
            Time = time;
            Kind = kind;
            Veterancy = veterancy;
        }

        public int Serial { get; }

        /// <summary>Empleo y nombre en el momento de la baja.</summary>
        public string Name { get; }

        public string Role { get; }

        public string Squad { get; }

        public string Sector { get; }

        /// <summary>Acceso del contacto o "INTERIOR DEL SECTOR" en una infiltración.</summary>
        public string Place { get; }

        /// <summary>Segundos de campaña de la baja.</summary>
        public long Time { get; }

        public CampaignTime When => new CampaignTime(Time);

        public CasualtyKind Kind { get; }

        public Veterancy Veterancy { get; }

        /// <summary>Herido leve que ya recibió el alta en el puesto de socorro.</summary>
        public bool Returned { get; internal set; }
    }
}
