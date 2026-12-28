namespace Retaguardia.Data.Items
{
    /// <summary>
    /// Claves de artículos referenciados directamente por la lógica. Sus definiciones (nombre,
    /// masa, capacidades) viven en items.json; el cargador falla si alguna falta.
    /// </summary>
    public static class ItemKeys
    {
        public const string Scrap = "res.scrap";
        public const string Chemicals = "res.chemicals";
        public const string Brass = "res.brass";
        public const string Powder = "res.powder";
        public const string Explosive = "res.explosive";
        public const string Fuel = "res.fuel";

        /// <summary>Crudo de recuperación, materia prima de la refinería de diésel (0.0.22).</summary>
        public const string Crude = "res.crude";
        public const string SpareParts = "res.parts";
        public const string Dossiers = "res.dossiers";

        /// <summary>Raciones de campaña del personal de retaguardia (0.0.56).</summary>
        public const string Rations = "res.rations";

        public const string CasingLight = "cmp.casing.light";
        public const string CasingRifle = "cmp.casing.rifle";
        public const string CasingHeavy = "cmp.casing.heavy";
        public const string SpentLight = "res.spent.light";
        public const string SpentRifle = "res.spent.rifle";
        public const string SpentHeavy = "res.spent.heavy";
        public const string BulletLight = "cmp.bullet.light";
        public const string BulletRifle = "cmp.bullet.rifle";
        public const string BulletHeavy = "cmp.bullet.heavy";
        public const string Primer = "cmp.primer";
        public const string Warhead = "cmp.warhead";
        public const string RocketMotor = "cmp.rocket.motor";
        public const string MortarBody = "cmp.mortar.body";
        public const string EmptyCrate = "cmp.crate";
        public const string BeltLinks = "cmp.link";
        public const string EmptyPallet = "cmp.pallet";

        /// <summary>Rodamientos del taller de fabricación (0.0.23): revisiones de grupos y vehículos.</summary>
        public const string Bearings = "cmp.bearing";

        /// <summary>Kits de filtros del taller de fabricación (0.0.23).</summary>
        public const string Filters = "cmp.filter";

        public const string Ammo9 = "ammo.9mm";
        public const string Ammo556 = "ammo.556";
        public const string Ammo762 = "ammo.762";
        public const string Ammo127 = "ammo.127";
        public const string AmmoAT = "ammo.at";
        public const string AmmoMortar = "ammo.mortar";

        public const string Box9 = "box.9mm";
        public const string Box556 = "box.556";
        public const string Box762 = "box.762";
        public const string Box127 = "box.127";
        public const string BoxAT = "box.at";
        public const string BoxMortar = "box.mortar";

        public const string Pallet9 = "plt.9mm";
        public const string Pallet556 = "plt.556";
        public const string Pallet762 = "plt.762";
        public const string Pallet127 = "plt.127";
        public const string PalletAT = "plt.at";
        public const string PalletMortar = "plt.mortar";

        /// <summary>Claves que la lógica exige al catálogo.</summary>
        public static readonly string[] Required =
        {
            Scrap, Chemicals, Brass, Powder, Explosive, Fuel, SpareParts, Dossiers,
        };
    }
}
