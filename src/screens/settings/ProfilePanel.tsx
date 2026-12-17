import { HudFrame } from '@/components/hud/HudFrame';
import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { KV } from '@/components/ui/KV';
import { useStore } from '@/core/storage/persisted';
import { wipeAll } from '@/state/backup';
import { notify } from '@/state/notify';
import { profileStore, resetProfile } from '@/state/profile';
import { dec } from '@/core/format/number';

export function ProfilePanel() {
  const profile = useStore(profileStore);
  const wipe = () =>
    void wipeAll().then((ok) => ok || notify({ tone: 'alert', title: 'Carrera en curso', body: 'Terminá la carrera antes de borrar los datos.' }));

  return (
    <HudFrame label="Perfil de misión" accent={profile ? 'active' : 'line'}>
      {profile ? (
        <dl className="mb-4">
          <KV k="Peso inicial" v={`${dec(profile.startWeight)} KG`} />
          <KV k="Objetivo" v={`${dec(profile.targetWeight)} KG`} tone="text-ok" />
          <KV k="Fecha límite" v={profile.deadline.split('-').reverse().join('/')} />
        </dl>
      ) : (
        <p className="mb-4 text-xs uppercase tracking-[0.2em] text-dim">Sin perfil guardado.</p>
      )}
      <div className="flex flex-col gap-3">
        {profile && <ConfirmButton onConfirm={resetProfile}>Resetear perfil</ConfirmButton>}
        <ConfirmButton onConfirm={wipe} armedLabel="Se borra TODO, copias incluidas. Tocá para confirmar">
          Borrar todos los datos
        </ConfirmButton>
      </div>
    </HudFrame>
  );
}
