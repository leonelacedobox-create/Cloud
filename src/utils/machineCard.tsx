import { flushSync } from 'react-dom';
import { createRoot } from 'react-dom/client';
import { MachineIllustration } from '../components/MachineIllustrations';
import type { Machine, WeightUnit } from '../types/gym';
import { saveFile } from './file';
import { loadImage } from './image';
import { formatWeight } from './units';

const WIDTH = 960;
const IMAGE_HEIGHT = 720;
const MARGIN = 48;

function illustrationDataUrl(machineId: string): string {
  const host = document.createElement('div');
  const root = createRoot(host);
  flushSync(() => root.render(<MachineIllustration machineId={machineId} />));
  const svg = host.querySelector('svg')!;
  svg.setAttribute('width', String(WIDTH));
  svg.setAttribute('height', String(IMAGE_HEIGHT));
  const markup = new XMLSerializer().serializeToString(svg);
  root.unmount();
  return `data:image/svg+xml;charset=utf-8,${encodeURIComponent(markup)}`;
}

async function loadMachineImage(machine: Machine): Promise<HTMLImageElement> {
  if (machine.isCustomImage && machine.imageUrl) {
    try {
      return await loadImage(machine.imageUrl, true);
    } catch {
      // Imagen externa sin conexión o sin permiso de lectura: se usa la ilustración.
    }
  }
  return loadImage(illustrationDataUrl(machine.id));
}

function wrapText(context: CanvasRenderingContext2D, text: string, maxWidth: number): string[] {
  const lines: string[] = [];
  let line = '';
  for (const word of text.split(/\s+/)) {
    const candidate = line ? `${line} ${word}` : word;
    if (line && context.measureText(candidate).width > maxWidth) {
      lines.push(line);
      line = word;
    } else {
      line = candidate;
    }
  }
  return line ? [...lines, line] : lines;
}

/** Exporta la ficha de la máquina como imagen PNG. */
export async function downloadMachineCard(machine: Machine, unit: WeightUnit): Promise<void> {
  const image = await loadMachineImage(machine);
  const canvas = document.createElement('canvas');
  canvas.width = WIDTH;
  const context = canvas.getContext('2d')!;
  const titleFont = 'bold 52px system-ui, sans-serif';
  const bodyFont = '32px system-ui, sans-serif';
  const textWidth = WIDTH - MARGIN * 2;

  context.font = titleFont;
  const title = wrapText(context, machine.name, textWidth);
  context.font = bodyFont;
  const description = wrapText(context, machine.description, textWidth);
  const isCardio = machine.muscleGroup === 'Cardio';
  const facts = [
    ...(isCardio ? [] : [['Peso', formatWeight(machine.defaultWeight, unit)]]),
    ['Series', String(machine.defaultSets)],
    [isCardio ? 'Minutos' : 'Reps', String(machine.defaultReps)],
    ['Descanso', `${machine.defaultRestSeconds} s`],
  ] as const;

  // Cambiar el alto reinicia el contexto: las fuentes se asignan de nuevo abajo.
  canvas.height = IMAGE_HEIGHT + 90 + title.length * 62 + description.length * 44 + 190;
  context.fillStyle = '#0f172a';
  context.fillRect(0, 0, WIDTH, canvas.height);

  const scale = Math.max(WIDTH / image.width, IMAGE_HEIGHT / image.height);
  context.save();
  context.beginPath();
  context.rect(0, 0, WIDTH, IMAGE_HEIGHT);
  context.clip();
  context.drawImage(
    image,
    (WIDTH - image.width * scale) / 2,
    (IMAGE_HEIGHT - image.height * scale) / 2,
    image.width * scale,
    image.height * scale,
  );
  context.restore();

  let y = IMAGE_HEIGHT + 56;
  context.fillStyle = '#22d3ee';
  context.font = 'bold 28px system-ui, sans-serif';
  context.fillText(machine.muscleGroup.toUpperCase(), MARGIN, y);
  context.fillStyle = '#f8fafc';
  context.font = titleFont;
  for (const line of title) context.fillText(line, MARGIN, (y += 62));
  context.fillStyle = '#cbd5e1';
  context.font = bodyFont;
  y += 10;
  for (const line of description) context.fillText(line, MARGIN, (y += 44));

  y += 70;
  facts.forEach(([label, value], index) => {
    const x = MARGIN + (textWidth / facts.length) * index;
    context.fillStyle = '#94a3b8';
    context.font = '26px system-ui, sans-serif';
    context.fillText(label!, x, y);
    context.fillStyle = '#f8fafc';
    context.font = 'bold 42px system-ui, sans-serif';
    context.fillText(value!, x, y + 48);
  });

  const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/png'));
  if (!blob) throw new Error('No se pudo crear la ficha.');
  const slug = machine.name
    .normalize('NFD')
    .replace(/\p{Diacritic}/gu, '')
    .replace(/[^a-z0-9]+/gi, '-')
    .toLowerCase();
  await saveFile(blob, `ficha-${slug}.png`);
}
