import { useEffect, useMemo } from 'react';
import { newPatches, patches, type PatchInput, type PatchState } from '@/core/mission/patches';
import { useStore } from '@/core/storage/persisted';
import { dayKey, fmtDay } from '@/core/time/dates';
import { testHistory } from '@/core/training/fitnessTest';
import { galleryStore } from './gallery';
import { ledgerStore } from './ledger';
import { notify } from './notify';
import { photosStore } from './photos';
import { profileStore } from './profile';
import { runsStore } from './runs';
import { strengthStore } from './strength';
import { uiStore } from './ui';
import { weightsStore } from './weights';

/** Arma la entrada de los parches con lo que hay en los stores. */
export function patchInput(today: string = dayKey()): PatchInput | null {
  const p = profileStore.get();
  if (!p) return null;
  const ph = photosStore.get();
  const photos = new Set([...galleryStore.get().map((g) => g.date), ...[ph.day1?.date, ph.current?.date].filter((d): d is string => !!d)]);
  const runs = runsStore.get();
  return {
    today,
    startKg: p.startWeight,
    targetKg: p.targetWeight,
    weights: weightsStore.get(),
    runs,
    ledger: ledgerStore.get(),
    strength: strengthStore.get(),
    tests: testHistory(runs).map((t) => t.date),
    photos: [...photos],
  };
}

/** Estado de todos los parches (se recalcula cuando cambia algún registro). */
export function usePatches(today: string = dayKey()): PatchState[] {
  const deps = [useStore(profileStore), useStore(weightsStore), useStore(runsStore), useStore(ledgerStore), useStore(strengthStore), useStore(galleryStore), useStore(photosStore)];
  return useMemo(() => {
    const i = patchInput(today);
    return i ? patches(i) : [];
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [today, ...deps]);
}

/**
 * Anuncia cada parche nuevo una sola vez (aviso + bitácora). La primera vez que corre, los que ya estaban
 * ganados se marcan sin una catarata de avisos: va uno solo con el total.
 */
export function checkPatches(today: string = dayKey()): string[] {
  const i = patchInput(today);
  if (!i) return [];
  const list = patches(i);
  const seen = uiStore.get().patchesSeen;
  const fresh = newPatches(list, seen ?? []);
  if (!fresh.length) {
    if (seen === null) uiStore.set((s) => ({ ...s, patchesSeen: [] }));
    return [];
  }
  uiStore.set((s) => ({ ...s, patchesSeen: [...(s.patchesSeen ?? []), ...fresh.map((p) => p.def.id)] }));
  if (seen === null) {
    notify({ tone: 'ok', title: `${fresh.length} ${fresh.length === 1 ? 'parche ganado' : 'parches ganados'}`, body: 'Ya los tenías. Miralos en el HUD → Parches tácticos.', log: true });
  } else {
    for (const p of fresh) notify({ tone: 'ok', title: `Parche ganado: ${p.def.name}`, body: `${p.def.how} Ganado el ${fmtDay(p.earned!)}.`, log: true });
  }
  return fresh.map((p) => p.def.id);
}

/** Revisa los parches un rato después de cada cambio (el ledger se cierra antes). */
export function usePatchWatcher(today: string) {
  const deps = [useStore(profileStore), useStore(weightsStore), useStore(runsStore), useStore(ledgerStore), useStore(strengthStore), useStore(galleryStore), useStore(photosStore)];
  useEffect(() => {
    const t = setTimeout(() => checkPatches(today), 1500);
    return () => clearTimeout(t);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [today, ...deps]);
}
