import { Screen } from '@/components/layout/Screen';
import type { BootRecord } from '@/core/storage/bootRecord';
import { BackupPanel } from './BackupPanel';
import { FeedbackPanel } from './FeedbackPanel';
import { VoicePanel } from './VoicePanel';
import { FocusPanel } from './FocusPanel';
import { HapticsPanel } from './HapticsPanel';
import { HudTilesPanel } from './HudTilesPanel';
import { BannerPanel } from './BannerPanel';
import { HudLayoutPanel } from './HudLayoutPanel';
import { HudShortcutsPanel } from './HudShortcutsPanel';
import { InstallPanel } from './InstallPanel';
import { PhrasesPanel } from './PhrasesPanel';
import { ProfilePanel } from './ProfilePanel';
import { ThemePanel } from './ThemePanel';
import { WeighPanel } from './WeighPanel';
import { DisciplinePanel } from './DisciplinePanel';
import { AuditPanel } from './AuditPanel';
import { StoragePanel } from './StoragePanel';
import { SystemDiagnostics } from './SystemDiagnostics';
import { ChangesPanel } from './ChangesPanel';
import { SimPanel } from './SimPanel';

export function SettingsScreen({ boot }: { boot: BootRecord | null }) {
  return (
    <Screen title="Ajustes">
      <ProfilePanel />
      <WeighPanel />
      <DisciplinePanel />
      <FocusPanel />
      <InstallPanel />
      <ThemePanel />
      <HudShortcutsPanel />
      <BannerPanel />
      <HudTilesPanel />
      <HudLayoutPanel />
      <PhrasesPanel />
      <FeedbackPanel />
      <HapticsPanel />
      <VoicePanel />
      <BackupPanel />
      <AuditPanel />
      <StoragePanel />
      <SimPanel />
      <ChangesPanel />
      <SystemDiagnostics boot={boot} />
    </Screen>
  );
}
