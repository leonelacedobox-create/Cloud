import { HudFrame } from '@/components/hud/HudFrame';
import { Toggle } from '@/components/ui/Toggle';
import { SHIELD_CUT, SHIELD_PENALTY_X } from '@/core/discipline/weekendShield';
import { useStore } from '@/core/storage/persisted';
import { dayKey, fmtDay } from '@/core/time/dates';
import { setSetting, setWeekendShield, settingsStore } from '@/state/settings';

/** Reglas de disciplina que endurecen el juicio de los días. */
export function DisciplinePanel() {
  const st = useStore(settingsStore);
  return (
    <HudFrame label="Reglas de disciplina" accent={st.noMercy ? 'alert' : st.weekendShield ? 'active' : 'line'}>
      <Toggle
        label="Escudo de fin de semana"
        hint={`Vie a dom: límite −${Math.round(SHIELD_CUT * 100)} % y castigo ×${SHIELD_PENALTY_X}${st.weekendShield && st.shieldFrom ? ` · rige desde ${fmtDay(st.shieldFrom)}` : ''}`}
        on={st.weekendShield}
        onChange={(v) => setWeekendShield(v, dayKey())}
      />
      <Toggle label="Modo sin piedad" hint="El HUD sólo con números crudos y órdenes cortas. Sin frases, sin gráficos." on={st.noMercy} onChange={(v) => setSetting('noMercy', v)} />
    </HudFrame>
  );
}
