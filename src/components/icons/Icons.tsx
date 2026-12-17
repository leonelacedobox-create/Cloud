import type { SVGProps } from 'react';

type P = SVGProps<SVGSVGElement>;

function Base({ children, ...p }: P) {
  return (
    <svg
      viewBox="0 0 24 24"
      width="22"
      height="22"
      fill="none"
      stroke="currentColor"
      strokeWidth={1.6}
      strokeLinecap="square"
      strokeLinejoin="miter"
      aria-hidden
      {...p}
    >
      {children}
    </svg>
  );
}

export const IconHud = (p: P) => (
  <Base {...p}>
    <path d="M4 8V4h4M16 4h4v4M20 16v4h-4M8 20H4v-4" />
    <path d="M12 8v2M12 14v2M8 12h2M14 12h2" />
  </Base>
);

export const IconRun = (p: P) => (
  <Base {...p}>
    <path d="M3 20l5-7 4 3 5-9" />
    <path d="M17 7h4v4" />
  </Base>
);

export const IconWeight = (p: P) => (
  <Base {...p}>
    <path d="M4 8h16l-2 12H6z" />
    <path d="M9 8a3 3 0 0 1 6 0" />
    <path d="M12 13v3" />
  </Base>
);

export const IconHistory = (p: P) => (
  <Base {...p}>
    <path d="M4 5h16M4 10h16M4 15h10M4 20h6" />
  </Base>
);

export const IconSettings = (p: P) => (
  <Base {...p}>
    <path d="M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12M20 18h0" />
    <path d="M14 4v4M8 10v4M16 16v4" />
  </Base>
);

export const IconPlus = (p: P) => (
  <Base {...p}>
    <path d="M12 5v14M5 12h14" />
  </Base>
);

export const IconClose = (p: P) => (
  <Base {...p}>
    <path d="M6 6l12 12M18 6L6 18" />
  </Base>
);

export const IconArrowDown = (p: P) => (
  <Base {...p}>
    <path d="M12 4v15M6 13l6 6 6-6" />
  </Base>
);

export const IconArrowUp = (p: P) => (
  <Base {...p}>
    <path d="M12 20V5M6 11l6-6 6 6" />
  </Base>
);

export const IconFlat = (p: P) => (
  <Base {...p}>
    <path d="M4 12h15M13 6l6 6-6 6" />
  </Base>
);

export const IconBell = (p: P) => (
  <Base {...p}>
    <path d="M6 17V11a6 6 0 0 1 12 0v6l1.5 2h-15L6 17z" />
    <path d="M10 21h4" />
  </Base>
);

export const IconEye = (p: P) => (
  <Base {...p}>
    <path d="M2.5 12S6 5.5 12 5.5 21.5 12 21.5 12 18 18.5 12 18.5 2.5 12 2.5 12z" />
    <circle cx="12" cy="12" r="3" />
  </Base>
);

export const IconEyeOff = (p: P) => (
  <Base {...p}>
    <path d="M2.5 12S6 5.5 12 5.5 21.5 12 21.5 12 18 18.5 12 18.5 2.5 12 2.5 12z" />
    <path d="M4 20L20 4" />
  </Base>
);
