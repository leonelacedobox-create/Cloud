import { Screen } from '@/components/layout/Screen';
import type { BootRecord } from '@/core/storage/bootRecord';
import { BackupPanel } from './BackupPanel';
import { FeedbackPanel } from './FeedbackPanel';
import { InstallPanel } from './InstallPanel';
import { ProfilePanel } from './ProfilePanel';
import { ThemePanel } from './ThemePanel';
import { SystemDiagnostics } from './SystemDiagnostics';

export function SettingsScreen({ boot }: { boot: BootRecord | null }) {
  return (
    <Screen title="Ajustes">
      <ProfilePanel />
      <InstallPanel />
      <ThemePanel />
      <FeedbackPanel />
      <BackupPanel />
      <SystemDiagnostics boot={boot} />
    </Screen>
  );
}
