import { Screen } from '@/components/layout/Screen';
import type { BootRecord } from '@/core/storage/bootRecord';
import { SystemDiagnostics } from './SystemDiagnostics';

export function SettingsScreen({ boot }: { boot: BootRecord | null }) {
  return (
    <Screen title="Ajustes">
      <SystemDiagnostics boot={boot} />
    </Screen>
  );
}
