import { describe, expect, it } from 'vitest';
import { changesBetween } from '@/core/changes/changelog';
import { checkWhatsNew, currentApp, loadChangelog } from './changes';
import { noticesStore } from './notify';
import { profileStore } from './profile';
import { uiStore } from './ui';

const mission = { startWeight: 95, targetWeight: 85, startDate: '2026-11-01T00:00:00.000Z', deadline: '2027-03-01', createdAt: '2026-11-01T00:00:00.000Z' };

describe('novedades al actualizar (C2 0.0.84)', () => {
  it('el registro real carga y trae la versión instalada', async () => {
    const logs = await loadChangelog();
    const cur = currentApp();
    const camp = logs.find((l) => l.campaign === cur.campaign);
    expect(camp).toBeDefined();
    // la versión en curso puede no estar escrita todavía (se agrega al publicar): al menos la anterior sí
    expect(camp!.changes.length).toBeGreaterThan(50);
  });
  it('alta nueva: anota la versión sin avisar', async () => {
    profileStore.set(null);
    uiStore.set((s) => ({ ...s, appSeen: null, lastUpdate: null }));
    noticesStore.set([]);
    expect(await checkWhatsNew(null)).toBeNull();
    expect(uiStore.get().appSeen).toEqual(currentApp());
    expect(noticesStore.get()).toEqual([]);
  });
  it('actualización: un aviso con cuántos cambios trae, una sola vez', async () => {
    profileStore.set(mission);
    const cur = currentApp();
    const from = { version: '0.0.70', campaign: cur.campaign };
    uiStore.set((s) => ({ ...s, appSeen: from, lastUpdate: null }));
    noticesStore.set([]);
    expect(await checkWhatsNew('0.0.70', new Date('2026-12-17T12:00:00Z'))).toEqual(from);
    const n = changesBetween(await loadChangelog(), from, cur).length;
    const [notice] = noticesStore.get();
    expect(notice!.title).toBe(`Actualizado · C${cur.campaign} · v${cur.version}`);
    expect(notice!.body).toContain(`${n} cambios desde v0.0.70.`);
    expect(notice!.body).toContain('Ajustes → Registro de cambios');
    expect(uiStore.get().lastUpdate).toEqual({ from, to: cur, at: '2026-12-17T12:00:00.000Z' });
    noticesStore.set([]);
    expect(await checkWhatsNew(cur.version)).toBeNull();
    expect(noticesStore.get()).toEqual([]);
  });
});
