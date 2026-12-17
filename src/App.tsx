import { AppShell } from '@/components/layout/AppShell';
import { StatusBar } from '@/components/hud/StatusBar';
import type { BootRecord } from '@/core/storage/bootRecord';
import { BootScreen } from '@/screens/BootScreen';

interface Props {
  boot: BootRecord | null;
}

export function App({ boot }: Props) {
  return (
    <AppShell top={<StatusBar />}>
      <BootScreen boot={boot} />
    </AppShell>
  );
}
