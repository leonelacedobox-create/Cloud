using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Cadre;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.FireSupport;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Honours;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Operations;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recon;
using Retaguardia.Combat.Recovery;
using Retaguardia.Combat.Strategic;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Economy;
using Retaguardia.Economy.Costing;

namespace Retaguardia.Combat
{
    /// <summary>
    /// Combate del frente: estructura del perímetro con sus seis sectores, accesos, posiciones de
    /// fortificación, obras de los zapadores, postura de las guarniciones y contactos en los accesos
    /// (0.0.41); guarniciones de escuadras con sus hombres, bajas, heridos y reemplazos (0.0.42);
    /// filiación, empleos, experiencia, ascensos en campaña y relación de bajas (0.0.43); motor de
    /// amenaza con fases, clases de infectados, picos de actividad, hordas nocturnas en oleadas y plan
    /// de alerta (0.0.44); munición por arma y ráfaga, con reposición desde los depósitos de los puestos
    /// (0.0.45); integridad y estado de cada sector (verde, ámbar, rojo, caído), control del interior y
    /// caída del sector (0.0.46); infestación de los sectores caídos, operaciones de recaptura con
    /// reguarnición, consolidación del interior y reapertura del puesto (0.0.47); tiempo restante de
    /// combate de cada sector (0.0.48); apoyo de fuegos de las secciones de morteros con la presión de
    /// cada sector, misiones de fuego y plan de fuegos automático (0.0.49); fatiga de las escuadras con
    /// sus efectos en el fuego, la munición y las bajas, descanso, relevo en el puesto y rotación
    /// automática por sector (0.0.50); bonificaciones estratégicas de los sectores sostenidos por grado de
    /// sostenimiento, estado y explotación, con la producción de los sectores a Base Central (0.0.51); oficial de
    /// guardia con alertas críticas, acuse de recibo y prioridad de radio (0.0.53); evacuación parcial o total de
    /// los sectores, con la saca del depósito, el repliegue por escalones y la cesión del sector (0.0.54); Jefatura de
    /// Operaciones con la tensión de cada sector y la valoración del frente, medidas delegadas, propuestas al mando y
    /// parte diario de operaciones (0.0.55); cuadro de veteranos de la guarnición y maestros de retaguardia que pasan
    /// con el repliegue estratégico y relevan en el sitio a la dotación inicial de la campaña siguiente (0.0.63); Junta
    /// de Recompensas con condecoraciones individuales que dan moral e hitos del mando que ingresan expedientes de
    /// doctrina (0.0.64); Sección de Reconocimiento con patrullas, observatorios y vuelos que mantienen la información de cada
    /// sector, adelantan el preaviso de horda y mejoran la vigilancia de los accesos (0.0.67). No depende de Logística: lee el abastecimiento de los sectores por el contrato
    /// <see cref="Economy.ISectorSupply"/>, publica la postura como intensidad de consumo y el gasto de
    /// munición medido por <see cref="ISectorExpenditure"/>.
    /// </summary>
    public sealed class CombatModule : IGameModule
    {
        public const string ModuleName = "COMBATE";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            var perimeter = new PerimeterState(catalog, game.Context.Modifiers);
            game.Context.Services.Register(perimeter);
            GarrisonState garrison = game.Context.Services.Register(new GarrisonState(catalog, perimeter, game.Context.Modifiers, game.Context.GetRandomStream(GarrisonState.PersonnelStream)));
            ThreatState threat = game.Context.Services.Register(new ThreatState(catalog, perimeter, game.Context.Modifiers));
            game.RegisterSystem(new ThreatSystem());
            game.RegisterSystem(new PerimeterSystem());
            game.RegisterSystem(new GarrisonSystem());
            AmmunitionState ammo = game.Context.Services.Register(new AmmunitionState(catalog, perimeter, garrison, game.Context.Modifiers));
            // Tasación de armamento (0.0.91): rendimiento y empleo de cada escuadra pesada, del catálogo.
            ProductionCost cost;
            game.Context.Services.Register(new ArmamentAppraisal(catalog, game.Context.Services.TryGet(out cost) ? cost : null));
            game.Context.Services.Alias<ISectorExpenditure>(ammo);
            game.RegisterSystem(new AmmunitionSystem());
            SectorIntegrityState integrity = game.Context.Services.Register(new SectorIntegrityState(catalog, perimeter));
            game.RegisterSystem(new SectorIntegritySystem());
            game.Context.Services.Register(new RecoveryState(catalog, perimeter, garrison, integrity));
            game.RegisterSystem(new RecoverySystem());
            EvacuationState evacuation = game.Context.Services.Register(new EvacuationState(catalog, perimeter, garrison, integrity));
            game.Context.Services.Alias<ISectorEvacuation>(evacuation);
            game.RegisterSystem(new EvacuationSystem());
            EnduranceState endurance = game.Context.Services.Register(new EnduranceState(catalog, perimeter, ammo));
            game.Context.Services.Alias<ISectorEndurance>(endurance);
            game.RegisterSystem(new EnduranceSystem());
            game.Context.Services.Register(new FireSupportState(catalog, perimeter, garrison, ammo, threat, endurance));
            game.RegisterSystem(new FireSupportSystem());
            FatigueState fatigue = game.Context.Services.Register(new FatigueState(catalog, perimeter, garrison, threat));
            game.RegisterSystem(new FatigueSystem());
            MoraleState morale = game.Context.Services.Register(new MoraleState(catalog, perimeter, garrison, threat, game.Context.Modifiers));
            game.RegisterSystem(new MoraleSystem());
            game.Context.Services.Register(new StrategicState(catalog, perimeter, garrison, game.Context.Modifiers));
            game.RegisterSystem(new StrategicSystem());
            FrontAlertState alerts = game.Context.Services.Register(new FrontAlertState(catalog, perimeter));
            game.RegisterSystem(new FrontAlertSystem());
            game.Context.Services.Register(new FrontOperationsState(catalog, perimeter, garrison, integrity, ammo, endurance, threat, fatigue, alerts, evacuation));
            game.RegisterSystem(new FrontOperationsSystem());
            Economy.Personnel.RearPersonnelState rear;
            game.Context.Services.TryGet(out rear);
            CadreState cadre = game.Context.Services.Register(new CadreState(catalog, garrison, rear, game.Context.Modifiers));
            game.RegisterSystem(new CadreSystem());
            EconomyState economy;
            game.Context.Services.TryGet(out economy);
            game.Context.Services.Register(new ReconState(catalog, perimeter, threat, economy, game.Context.Modifiers));
            game.RegisterSystem(new ReconSystem());
            game.Context.Services.Register(new HonoursState(catalog, garrison, threat, perimeter, morale, rear, cadre, economy, game.Context.Modifiers, game.Context.Counters));
            game.RegisterSystem(new HonoursSystem());

            // Indicadores del frente para el registrador de tendencias (0.0.74).
            CombatGauges.Register(game.Context.Gauges, integrity, endurance, garrison, morale);
            CombatGauges.RegisterSupply(game.Context.Gauges, ammo, alerts);
        }
    }
}
