import { Offline } from '@/components/hud/Offline';
import { Screen } from '@/components/layout/Screen';

export function WeightScreen() {
  return (
    <Screen title="Peso / Meta">
      <Offline name="Registro de peso" />
    </Screen>
  );
}
