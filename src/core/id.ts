/** Id corto, único en la práctica para datos locales. */
export const uid = () => `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 7)}`;
