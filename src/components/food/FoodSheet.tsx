import { useState } from 'react';
import { Button } from '@/components/ui/Button';
import { Field } from '@/components/ui/Field';
import { Sheet } from '@/components/ui/Sheet';
import { parseDecimal } from '@/core/format/number';
import { addFood } from '@/state/days';

/** Registro rápido de calorías. */
export function FoodSheet({ open, onClose }: { open: boolean; onClose: () => void }) {
  return (
    <Sheet open={open} onClose={onClose} title="Registrar ingesta">
      {open && <FoodForm onDone={onClose} />}
    </Sheet>
  );
}

function FoodForm({ onDone }: { onDone: () => void }) {
  const [val, setVal] = useState('');
  const [err, setErr] = useState<string | null>(null);
  const n = parseDecimal(val);
  const save = (kcal: number | null) => {
    if (kcal === null || kcal <= 0 || kcal > 5000) return setErr('Entre 1 y 5000 kcal.');
    addFood({ kcal: Math.round(kcal) });
    onDone();
  };
  return (
    <div className="flex flex-col gap-4">
      <Field
        label="Calorías"
        big
        inputMode="numeric"
        autoFocus
        placeholder="0"
        suffix="KCAL"
        value={val}
        onChange={(e) => (setVal(e.target.value), setErr(null))}
        onKeyDown={(e) => e.key === 'Enter' && save(n)}
        error={err}
      />
      <div className="grid grid-cols-3 gap-2">
        {[100, 250, 500].map((k) => (
          <Button key={k} tone="ghost" onClick={() => setVal(String((n ?? 0) + k))}>
            +{k}
          </Button>
        ))}
      </div>
      <Button size="lg" onClick={() => save(n)}>
        Registrar
      </Button>
    </div>
  );
}
