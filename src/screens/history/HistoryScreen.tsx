import { RunList } from '@/components/history/RunList';
import { Screen } from '@/components/layout/Screen';
import { useStore } from '@/core/storage/persisted';
import { runsStore } from '@/state/runs';

export function HistoryScreen() {
  const runs = useStore(runsStore);
  return (
    <Screen title="Historial">
      <RunList runs={runs} />
    </Screen>
  );
}
