import { Offline } from '@/components/hud/Offline';
import { Screen } from '@/components/layout/Screen';

export function RunScreen() {
  return (
    <Screen title="Correr">
      <Offline name="Motor GPS" />
    </Screen>
  );
}
