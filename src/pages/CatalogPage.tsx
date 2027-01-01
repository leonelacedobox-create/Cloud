import { Plus } from 'lucide-react';
import { useState } from 'react';
import { InstallCard } from '../components/InstallCard';
import { MachineBrowser } from '../components/MachineBrowser';
import { MachineModal } from '../components/MachineModal';
import { Page } from '../components/Page';
import type { Machine } from '../types/gym';

export function CatalogPage() {
  const [open, setOpen] = useState<Machine | 'new' | null>(null);
  return (
    <Page
      title="Catálogo"
      action={
        <button type="button" className="btn-primary" onClick={() => setOpen('new')}>
          <Plus size={20} /> Nueva máquina
        </button>
      }
    >
      <InstallCard className="mb-4" />
      <MachineBrowser onSelect={setOpen} />
      {open && (
        <MachineModal machine={open === 'new' ? null : open} onClose={() => setOpen(null)} />
      )}
    </Page>
  );
}
