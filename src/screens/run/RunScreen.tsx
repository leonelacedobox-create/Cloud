import { useEffect, useState } from 'react';
import { Screen } from '@/components/layout/Screen';
import { GpsSignal } from '@/components/run/GpsSignal';
import { Button } from '@/components/ui/Button';
import { acquireGps } from '@/state/gps';

export function RunScreen() {
  const [on, setOn] = useState(false);
  useEffect(() => (on ? acquireGps() : undefined), [on]);

  return (
    <Screen title="Correr">
      <GpsSignal />
      <Button size="lg" tone={on ? 'ghost' : 'active'} onClick={() => setOn(!on)}>
        {on ? 'Apagar GPS' : 'Activar GPS'}
      </Button>
    </Screen>
  );
}
