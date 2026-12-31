/** crypto.randomUUID no existe al abrir la app por http en la red local; esto funciona siempre. */
export const createId = (): string =>
  `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
