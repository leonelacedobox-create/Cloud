import { Offline } from '@/components/hud/Offline';
import { Screen } from '@/components/layout/Screen';

export function HistoryScreen() {
  return (
    <Screen title="Historial">
      <Offline name="Registro de operaciones" />
    </Screen>
  );
}
