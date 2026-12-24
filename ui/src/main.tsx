import { AnimatePresence, MotionConfig, motion } from "motion/react";
import { useEffect, useRef, type ComponentType } from "react";
import { createRoot } from "react-dom/client";
import { AppProvider, useApp } from "./app-state";
import { readableOn } from "./color";
import { Mark, pages, Sidebar, TitleBar, Toasts, TrialDialog } from "./components/shell";
import { CrosshairPage } from "./pages/crosshair";
import { CustomizePage } from "./pages/customize";
import { DisplayPage } from "./pages/display";
import { LibraryPage } from "./pages/library";
import { MonitorPage } from "./pages/monitor";
import { OptimizerPage } from "./pages/optimizer";
import { ProfilesPage } from "./pages/profiles";
import { ResolutionPage } from "./pages/resolution";
import { SettingsPage } from "./pages/settings";
import type { PageId } from "./types";
import "./styles.css";

const views: Record<PageId, ComponentType> = {
  display: DisplayPage, library: LibraryPage, resolution: ResolutionPage, monitor: MonitorPage, optimizer: OptimizerPage,
  crosshair: CrosshairPage, profiles: ProfilesPage, customize: CustomizePage, settings: SettingsPage,
};

function App() {
  const { page, state } = useApp();
  const { motion: motionSetting, accent } = state.settings;
  const position = pages.findIndex((item) => item.id === page);
  const last = useRef(position);
  const direction = position >= last.current ? 1 : -1;
  const View = views[page];

  useEffect(() => { last.current = position; }, [position]);
  useEffect(() => {
    const root = document.documentElement;
    root.dataset.motion = motionSetting;
    root.style.setProperty("--accent", accent);
    root.style.setProperty("--on-accent", readableOn(accent));
  }, [motionSetting, accent]);

  return (
    <MotionConfig reducedMotion={motionSetting === "full" ? "never" : motionSetting === "reduced" ? "always" : "user"}>
      <TitleBar />
      <div className="body">
        <Sidebar />
        <AnimatePresence mode="wait" initial={false}>
          <motion.main key={page} initial={{ opacity: 0, y: 10 * direction }} animate={{ opacity: 1, y: 0 }} exit={{ opacity: 0, transition: { duration: 0.07 } }} transition={{ duration: 0.2, ease: [0.2, 0, 0, 1] }}>
            <View />
          </motion.main>
        </AnimatePresence>
      </div>
      <Toasts />
      <TrialDialog />
    </MotionConfig>
  );
}

createRoot(document.getElementById("root")!).render(
  <AppProvider loading={<div className="loading"><Mark size={36} /></div>}><App /></AppProvider>,
);
