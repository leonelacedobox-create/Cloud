import { useEffect, useLayoutEffect } from 'react';
import { BrowserRouter, Navigate, Route, Routes, useLocation } from 'react-router-dom';
import { BottomNav } from './components/BottomNav';
import { Notices } from './components/Notices';
import { useCountdownTicker } from './hooks/useCountdown';
import { CatalogPage } from './pages/CatalogPage';
import { HistoryPage } from './pages/HistoryPage';
import { RoutineEditorPage } from './pages/RoutineEditorPage';
import { RoutinesPage } from './pages/RoutinesPage';
import { SettingsPage } from './pages/SettingsPage';
import { WorkoutPage } from './pages/WorkoutPage';
import { useGymStore } from './store/gym';

export default function App() {
  return (
    <BrowserRouter>
      <Shell />
    </BrowserRouter>
  );
}

function Shell() {
  const { pathname } = useLocation();
  const ready = useGymStore((state) => state.ready);
  const training = useGymStore((state) => state.active !== null);
  useCountdownTicker();

  useEffect(() => {
    void useGymStore.getState().load();
    // Pide al navegador que no borre los datos si falta espacio.
    void navigator.storage?.persist?.();
  }, []);
  useLayoutEffect(() => {
    // Con llaves: scrollTo devuelve una promesa en Chrome y React la tomaría como limpieza.
    window.scrollTo(0, 0);
  }, [pathname]);

  // La lectura inicial es muy breve; sin esto se vería un instante la app vacía.
  if (!ready) return null;

  return (
    <>
      <Notices />
      <Routes>
        <Route path="/catalog" element={<CatalogPage />} />
        <Route path="/routines" element={<RoutinesPage />} />
        <Route path="/routines/:routineId" element={<RoutineEditorPage />} />
        <Route path="/workout" element={<WorkoutPage />} />
        <Route path="/history" element={<HistoryPage />} />
        <Route path="/settings" element={<SettingsPage />} />
        <Route path="*" element={<Navigate to="/catalog" replace />} />
      </Routes>
      {/* Durante el entrenamiento la pantalla queda libre para los botones grandes. */}
      {!(training && pathname === '/workout') && <BottomNav />}
    </>
  );
}
