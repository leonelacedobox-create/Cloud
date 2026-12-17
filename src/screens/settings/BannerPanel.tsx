import { HudFrame } from '@/components/hud/HudFrame';
import { BannerView } from '@/components/hud/MissionBanner';
import { Field } from '@/components/ui/Field';
import { PhotoPicker } from '@/components/ui/PhotoPicker';
import { Slider } from '@/components/ui/Slider';
import { Toggle } from '@/components/ui/Toggle';
import { BANNER_MOTTO_MAX, BANNER_OPTS, BANNER_TINTS, BANNER_TITLE_MAX, cleanBannerText, type BannerTint } from '@/core/hud/banner';
import { useStore } from '@/core/storage/persisted';
import { useMission } from '@/state/mission';
import { photosStore, setBannerImage } from '@/state/photos';
import { setSetting, settingsStore } from '@/state/settings';

const SWATCH: Record<BannerTint, string> = {
  mono: 'linear-gradient(135deg, #888, #222)',
  alert: 'var(--color-alert)',
  active: 'var(--color-active)',
  ok: 'var(--color-ok)',
  color: 'linear-gradient(135deg, #1e8bff, #00ff66 50%, #ffb800)',
};

/** Banner de misión: imagen propia, nombre de la operación y lema, arriba de todo en el HUD. */
export function BannerPanel() {
  const st = useStore(settingsStore);
  const { banner } = useStore(photosStore);
  const m = useMission();
  if (!m) return null;
  const any = !!banner || !!st.bannerTitle.trim();
  return (
    <HudFrame label="Banner de misión" accent="line">
      <p className="text-xs uppercase leading-relaxed tracking-[0.12em] text-dim">Tu imagen y tu porqué, arriba de todo en el HUD. Lo primero que ves cada vez que abrís.</p>
      <div className="mt-3" data-banner-preview>
        {any ? (
          <BannerView m={m} v={{ image: banner, title: st.bannerTitle.trim(), motto: st.bannerMotto.trim(), posY: st.bannerPosY, tint: st.bannerTint }} />
        ) : (
          <div className="flex aspect-[5/2] items-center justify-center border border-dashed border-line text-[0.625rem] uppercase tracking-[0.2em] text-dim">[ Sin banner ]</div>
        )}
      </div>
      <div className="mt-3 grid grid-cols-2 gap-2">
        <PhotoPicker options={BANNER_OPTS} tone={banner ? 'ghost' : 'active'} onPicked={(u) => setBannerImage(u)}>
          {banner ? 'Cambiar imagen' : 'Elegir imagen'}
        </PhotoPicker>
        <button type="button" disabled={!banner} onClick={() => setBannerImage(null)} className="h-12 border border-line text-xs font-bold uppercase tracking-[0.2em] text-dim disabled:opacity-30">
          Quitar imagen
        </button>
      </div>
      <div className="mt-3 flex flex-col gap-3">
        <Field label="Nombre de la operación" value={st.bannerTitle} maxLength={BANNER_TITLE_MAX} placeholder="Operación verano" onChange={(e) => setSetting('bannerTitle', cleanBannerText(e.target.value, BANNER_TITLE_MAX))} />
        <Field label="Lema" value={st.bannerMotto} maxLength={BANNER_MOTTO_MAX} placeholder="Nadie viene a salvarte" onChange={(e) => setSetting('bannerMotto', cleanBannerText(e.target.value, BANNER_MOTTO_MAX))} />
      </div>
      {banner && (
        <>
          <Slider label="Encuadre" value={st.bannerPosY} min={0} max={100} step={5} onChange={(v) => setSetting('bannerPosY', v)} display={st.bannerPosY <= 20 ? 'Arriba' : st.bannerPosY >= 80 ? 'Abajo' : 'Centro'} />
          <div className="mt-1">
            <p className="mb-1.5 text-[0.625rem] font-semibold uppercase tracking-[0.15em] text-dim">Tinte</p>
            <div role="radiogroup" aria-label="Tinte del banner" className="grid grid-cols-5 gap-1.5">
              {BANNER_TINTS.map((t) => {
                const on = st.bannerTint === t.value;
                return (
                  <button
                    key={t.value}
                    type="button"
                    role="radio"
                    aria-checked={on}
                    onClick={() => setSetting('bannerTint', t.value)}
                    className={`flex min-h-14 min-w-0 flex-col items-center justify-center gap-1 border ${on ? 'border-brand' : 'border-line'} bg-void`}
                  >
                    <span className="size-4 border border-line" style={{ background: SWATCH[t.value] }} aria-hidden="true" />
                    <span className={`text-[0.5625rem] font-bold uppercase tracking-[0.06em] ${on ? 'text-ink' : 'text-dim'}`}>{t.label}</span>
                  </button>
                );
              })}
            </div>
          </div>
        </>
      )}
      <div className="mt-2">
        <Toggle label="Mostrar en el HUD" hint={any ? undefined : 'Cargá una imagen o un nombre primero'} on={st.bannerShow} onChange={(v) => setSetting('bannerShow', v)} />
      </div>
    </HudFrame>
  );
}
