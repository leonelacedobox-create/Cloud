import { Screen } from '@/components/layout/Screen';
import type { BootRecord } from '@/core/storage/bootRecord';
import { BackupPanel } from './BackupPanel';
import { ProfilePanel } from './ProfilePanel';
import { SystemDiagnostics } from './SystemDiagnostics';

export function SettingsScreen({ boot }: { boot: BootRecord | null }) {
  return (
    <Screen title="Ajustes">
      <ProfilePanel />
      <BackupPanel />
      <SystemDiagnostics boot={boot} />
    </Screen>
  );
}
