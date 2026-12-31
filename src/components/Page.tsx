import type { ReactNode } from 'react';

interface PageProps {
  title: string;
  action?: ReactNode;
  children: ReactNode;
}

export function Page({ title, action, children }: PageProps) {
  return (
    <main className="mx-auto max-w-2xl px-4 pt-[calc(1rem+env(safe-area-inset-top))] pb-[calc(6rem+env(safe-area-inset-bottom))]">
      <header className="mb-4 flex min-h-12 items-center justify-between gap-3">
        <h1 className="text-2xl font-bold">{title}</h1>
        {action}
      </header>
      {children}
    </main>
  );
}
