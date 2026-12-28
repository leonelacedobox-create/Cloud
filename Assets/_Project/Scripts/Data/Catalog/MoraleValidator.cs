using System.Collections.Generic;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Validación de morale.json (0.0.58):
    /// <list type="bullet">
    /// <item>Los cinco niveles de moral, uno por clase. El peor rige desde 0, los umbrales suben y los
    /// márgenes no llevan la pérdida del nivel por debajo del umbral del anterior.</item>
    /// <item>El nivel FIRME es neutro. Los efectos mejoran al subir la moral: fuego, rendimiento y
    /// aprendizaje no bajan; bajas y accidentes no suben.</item>
    /// <item>Una entrada del frente y una de la retaguardia con moral inicial y base dentro de la escala,
    /// ritmos de subida y bajada positivos y la vida media de golpes y alivios.</item>
    /// <item>Tantos puntos por fatiga como niveles de fatiga, tres por munición, cuatro por estado de ración
    /// y uno por orden de racionamiento.</item>
    /// <item>Un rancho caliente con raciones por hombre, hora del día, horas de efecto y puntos.</item>
    /// </list>
    /// </summary>
    internal static class MoraleValidator
    {
        public const int LevelCount = 5;

        public const int AmmoCount = 3;

        public const int RationStateCount = 4;

        public static void Validate(CatalogReader r, List<MoraleDefinition> morale, List<RationingDefinition> rationing, List<FatigueLevelDefinition> fatigue)
        {
            if (morale.Count == 0) return;
            var levels = new MoraleDefinition[LevelCount];
            MoraleDefinition front = null, rear = null, mess = null;
            foreach (MoraleDefinition d in morale)
            {
                switch (d.Kind)
                {
                    case MoraleKind.Level:
                        int i = (int)d.Level;
                        if (i < 0 || i >= LevelCount) r.Error("morale.json [" + d.Id + "]: nivel de moral fuera de escala.");
                        else if (levels[i] != null) r.Error("morale.json [" + d.Id + "]: nivel repetido " + d.Level + ".");
                        else levels[i] = d;
                        break;
                    case MoraleKind.Front:
                        if (front != null) r.Error("morale.json [" + d.Id + "]: moral del frente repetida.");
                        front = d;
                        break;
                    case MoraleKind.Rear:
                        if (rear != null) r.Error("morale.json [" + d.Id + "]: moral de la retaguardia repetida.");
                        rear = d;
                        break;
                    case MoraleKind.Mess:
                        if (mess != null) r.Error("morale.json [" + d.Id + "]: rancho caliente repetido.");
                        mess = d;
                        break;
                }
            }

            for (int i = 0; i < LevelCount; i++)
            {
                MoraleDefinition l = levels[i];
                if (l == null)
                {
                    r.Error("morale.json: falta el nivel " + (MoraleLevel)i + ".");
                    continue;
                }

                if (i == 0 && l.From > 0) r.Error("morale.json [" + l.Id + "]: el peor nivel rige desde 0.");
                if (i == (int)MoraleLevel.Steady && (l.Fire != 1 || l.Risk != 1 || l.Efficiency != 1 || l.Accidents != 1 || l.Learning != 1))
                    r.Error("morale.json [" + l.Id + "]: la moral firme no tiene efecto.");
                MoraleDefinition p = i > 0 ? levels[i - 1] : null;
                if (p == null) continue;
                if (l.From <= p.From) r.Error("morale.json [" + l.Id + "]: los umbrales suben al mejorar la moral.");
                if (l.From - l.Margin < p.From) r.Error("morale.json [" + l.Id + "]: el margen lleva la pérdida del nivel por debajo del umbral del anterior.");
                if (l.Fire < p.Fire) r.Error("morale.json [" + l.Id + "]: el fuego no puede bajar al mejorar la moral.");
                if (l.Risk > p.Risk) r.Error("morale.json [" + l.Id + "]: las bajas no pueden subir al mejorar la moral.");
                if (l.Efficiency < p.Efficiency) r.Error("morale.json [" + l.Id + "]: el rendimiento no puede bajar al mejorar la moral.");
                if (l.Accidents > p.Accidents) r.Error("morale.json [" + l.Id + "]: los accidentes no pueden subir al mejorar la moral.");
                if (l.Learning < p.Learning) r.Error("morale.json [" + l.Id + "]: el aprendizaje no puede bajar al mejorar la moral.");
            }

            if (front == null) r.Error("morale.json: falta la moral de las escuadras (kind Front).");
            else
            {
                Dynamics(r, front);
                int fatigueCount = fatigue != null && fatigue.Count > 0 ? fatigue.Count : 5;
                if (front.Fatigue.Count != fatigueCount) r.Error("morale.json [" + front.Id + "]: hacen falta " + fatigueCount + " puntos por nivel de fatiga.");
                if (front.Ammo.Count != AmmoCount) r.Error("morale.json [" + front.Id + "]: hacen falta " + AmmoCount + " puntos por estado de la munición.");
                if (front.CriticalDays > front.SupplyDays) r.Error("morale.json [" + front.Id + "]: la autonomía crítica no puede ser mayor que la de aviso.");
                if (front.Critical > front.Supply) r.Error("morale.json [" + front.Id + "]: la autonomía crítica no puede pesar menos que la de aviso.");
                if (front.Leaderless > front.Acting) r.Error("morale.json [" + front.Id + "]: sin mando no puede pesar menos que el mando accidental.");
                for (int i = 1; i < front.Fatigue.Count; i++)
                    if (front.Fatigue[i] > front.Fatigue[i - 1]) r.Error("morale.json [" + front.Id + "]: la fatiga no puede pesar menos al empeorar.");
                for (int i = 1; i < front.Ammo.Count; i++)
                    if (front.Ammo[i] > front.Ammo[i - 1]) r.Error("morale.json [" + front.Id + "]: la munición no puede pesar menos al empeorar.");
            }

            if (rear == null) r.Error("morale.json: falta la moral de la retaguardia (kind Rear).");
            else
            {
                Dynamics(r, rear);
                if (rear.Ration.Count != RationStateCount) r.Error("morale.json [" + rear.Id + "]: hacen falta " + RationStateCount + " puntos por estado de ración.");
                for (int i = 1; i < rear.Ration.Count; i++)
                    if (rear.Ration[i] > rear.Ration[i - 1]) r.Error("morale.json [" + rear.Id + "]: el hambre no puede pesar menos al empeorar el estado de ración.");
                int orders = 0;
                if (rationing != null)
                    foreach (RationingDefinition d in rationing)
                        if (d.Kind == RationingKind.Order) orders = System.Math.Max(orders, d.Level + 1);
                if (rear.Orders.Count < orders) r.Error("morale.json [" + rear.Id + "]: hacen falta " + orders + " puntos por orden de racionamiento.");
                if (rear.UnderstaffedCap > rear.Understaffed) r.Error("morale.json [" + rear.Id + "]: el tope de la plantilla incompleta no puede pesar menos que un efectivo.");
            }

            if (mess == null) r.Error("morale.json: falta el rancho caliente (kind Mess).");
            else
            {
                if (mess.Share <= 0) r.Error("morale.json [" + mess.Id + "]: el rancho caliente gasta raciones por hombre.");
                if (mess.Hours <= 0) r.Error("morale.json [" + mess.Id + "]: el rancho caliente dura alguna hora.");
                if (mess.Bonus <= 0) r.Error("morale.json [" + mess.Id + "]: el rancho caliente sube la moral.");
            }
        }

        private static void Dynamics(CatalogReader r, MoraleDefinition d)
        {
            if (d.Rise <= 0 || d.Fall <= 0) r.Error("morale.json [" + d.Id + "]: la moral sube y baja a ritmos positivos.");
            if (d.HalfLife <= 0) r.Error("morale.json [" + d.Id + "]: golpes y alivios necesitan vida media.");
            if (d.Base <= 0) r.Error("morale.json [" + d.Id + "]: base de moral no válida.");
        }
    }
}
