import { HudFrame } from '@/components/hud/HudFrame';
import { Toggle } from '@/components/ui/Toggle';
import { SHIELD_CUT, SHIELD_PENALTY_X } from '@/core/discipline/weekendShield';
import { useStore } from '@/core/storage/persisted';
import { dayKey, fmtDay } from '@/core/time/dates';
import { setAutoAdjust, setSetting, setWeekendShield, settingsStore } from '@/state/settings';
import { ADJUST_MAX, ADJUST_WINDOW } from '@/core/mission/autoAdjust';
import { pct } from '@/core/format/number';

/** Reglas de disciplina que endurecen el juicio de los días. */
export function DisciplinePanel() {
  const st = useStore(settingsStore);
  return (
    <HudFrame label="Reglas de disciplina" accent={st.noMercy ? 'alert' : st.weekendShield ? 'active' : 'line'}>
      <Toggle
        label="Escudo de fin de semana"
        hint={`Vie a dom: límite −${pct(SHIELD_CUT * 100)} y castigo ×${SHIELD_PENALTY_X}${st.weekendShield && st.shieldFrom ? ` · rige desde ${fmtDay(st.shieldFrom)}` : ''}`}
        on={st.weekendShield}
        onChange={(v) => setWeekendShield(v, dayKey())}
      />
      <Toggle
        label="Ajuste automático del límite"
        hint={`El exceso neto de los últimos ${ADJUST_WINDOW} días se descuenta del límite (máx. ${ADJUST_MAX} kcal/día, nunca bajo el piso)${st.autoAdjust && st.adjustFrom ? ` · rige desde ${fmtDay(st.adjustFrom)}` : ''}`}
        on={st.autoAdjust}
        onChange={(v) => setAutoAdjust(v, dayKey())}
      />
      <Toggle label="Modo sin piedad" hint="El HUD sólo con números crudos y órdenes cortas. Sin frases, sin gráficos." on={st.noMercy} onChange={(v) => setSetting('noMercy', v)} />
    </HudFrame>
  );
}
