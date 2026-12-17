import { HudFrame } from '@/components/hud/HudFrame';
import { ConfirmButton } from '@/components/ui/ConfirmButton';
import { KV } from '@/components/ui/KV';
import { resetAllStores, useStore } from '@/core/storage/persisted';
import { profileStore, resetProfile } from '@/state/profile';
import { dec } from '@/core/format/number';

export function ProfilePanel() {
  const profile = useStore(profileStore);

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
        <ConfirmButton onConfirm={resetAllStores} armedLabel="Se borra TODO. Tocá para confirmar">
          Borrar todos los datos
        </ConfirmButton>
      </div>
    </HudFrame>
  );
}
