import { useCallback, useState } from 'react';
import { RunDetail } from '@/components/history/RunDetail';
import { RunList } from '@/components/history/RunList';
import { Screen } from '@/components/layout/Screen';
import { useBackClose } from '@/core/device/useBackClose';
import { useStore } from '@/core/storage/persisted';
import { runsStore } from '@/state/runs';

export function HistoryScreen() {
  const runs = useStore(runsStore);
  const [openId, setOpenId] = useState<string | null>(null);
  const close = useCallback(() => setOpenId(null), []);
  const open = openId ? runs.find((r) => r.id === openId) ?? null : null;
  useBackClose(!!open, close);

  if (open) return <RunDetail run={open} onClose={close} />;
  return (
    <Screen title="Historial">
      <RunList runs={runs} onOpen={setOpenId} />
    </Screen>
  );
}
