import { CircleAlert, CircleCheck, CirclePause, Contrast, Crosshair, Fullscreen, Gamepad2, Gauge, Info, Layers, Minus, MonitorDot, Palette, Plus, Settings, X } from "lucide-react";
import { AnimatePresence, motion } from "motion/react";
import { memo, useEffect, useRef, useState, type ReactNode } from "react";
import { useApp } from "../app-state";
import { call } from "../host";
import type { Game, PageId } from "../types";
import { Select, spring } from "./controls";

export const pages: { id: PageId; label: string; icon: typeof Layers }[] = [
  { id: "display", label: "Display", icon: Contrast },
  { id: "library", label: "Library", icon: Layers },
  { id: "resolution", label: "Resolution", icon: Fullscreen },
  { id: "monitor", label: "Monitor", icon: MonitorDot },
  { id: "optimizer", label: "Optimizer", icon: Gauge },
  { id: "crosshair", label: "Crosshair", icon: Crosshair },
  { id: "profiles", label: "Profiles", icon: Gamepad2 },
  { id: "customize", label: "Customize", icon: Palette },
  { id: "settings", label: "Settings", icon: Settings },
];

export function Mark({ size = 20 }: { size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 32 32" aria-hidden="true">
      <path d="M16 5 28 26H4Z" fill="none" stroke="currentColor" strokeWidth="3" strokeLinejoin="round" />
      <circle cx="16" cy="18.6" r="3.2" fill="currentColor" />
    </svg>
  );
}

export function TitleBar() {
  return (
    <header className="titlebar">
      <div className="brand"><Mark /><span>Gamut</span></div>
      <button type="button" className="window-button" aria-label="Minimize" onClick={() => void call("window.minimize")}><Minus size={16} /></button>
      <button type="button" className="window-button window-close" aria-label="Close" onClick={() => void call("window.close")}><X size={16} /></button>
    </header>
  );
}

export function Sidebar() {
  const { page, go, state } = useApp();
  return <Navigation page={page} go={go} version={state.version} update={state.update.phase === "available" ? state.update.version : null} />;
}

const Navigation = memo(function Navigation({ page, go, version, update }: { page: PageId; go(page: PageId): void; version: string; update: string | null }) {
  return (
    <nav className="sidebar" aria-label="Pages">
      {pages.map(({ id, label, icon: Icon }) => (
        <button key={id} type="button" className="nav-item" data-id={id} aria-current={page === id ? "page" : undefined} onClick={() => go(id)}>
          {page === id && <motion.span className="nav-active" layoutId="nav" layoutDependency={page} transition={spring} />}
          <Icon size={19} strokeWidth={1.8} /><span>{label}</span>
        </button>
      ))}
      {update ? <button type="button" className="version version-new" title={`Version ${update} is ready`} onClick={() => go("settings")}>Update</button> : <span className="version">{version}</span>}
    </nav>
  );
});

export function PageHeader({ title, detail, children }: { title: string; detail: string; children?: ReactNode }) {
  const { state, display, run } = useApp();
  const active = state.profiles.find((profile) => profile.id === state.activeProfile);
  const game = state.games.find((item) => item.id === state.foreground);
  return (
    <div className="page-header">
      <div><h1>{title}</h1><p>{detail}</p></div>
      {children ?? (state.lookPaused
        ? <button type="button" className="status status-button" onClick={() => void run("look.toggle")}><CirclePause size={16} className="warn" /><b>Paused</b> Click to turn color back on</button>
        : <div className="status"><CircleCheck size={16} className="good" /><b>Live</b> {game ? `${game.name} · ${active?.name}` : `${display.label} · ${display.width} × ${display.height}, ${display.hz} Hz`}</div>)}
    </div>
  );
}

export function Note({ children }: { children: ReactNode }) {
  return <div className="note"><Info size={16} /><p>{children}</p></div>;
}

export function GameIcon({ game, size = 32 }: { game: Game; size?: number }) {
  const [failed, setFailed] = useState(false);
  return failed
    ? <span className="game-icon game-icon-blank" style={{ width: size, height: size }}><Gamepad2 size={size * 0.55} /></span>
    : <img className="game-icon" style={{ width: size, height: size }} src={`https://art.gamut/icon/${encodeURIComponent(game.id)}`} alt="" loading="lazy" decoding="async" onError={() => setFailed(true)} />;
}

export function ConfigPicker() {
  const { state, editing, edit, createProfile, toast } = useApp();
  const add = async () => {
    const id = await createProfile(`Config ${state.profiles.length}`, editing.id);
    if (id) toast("New config made. Rename it in Profiles.");
  };
  return (
    <div className="picker">
      <span>Editing</span>
      <Select label="Config to edit" width={190} value={editing.id} options={state.profiles.map((profile) => ({ value: profile.id, label: profile.name }))} onChange={edit} />
      <button type="button" className="icon-button" title="New config" aria-label="New config" onClick={() => void add()}><Plus size={16} /></button>
    </div>
  );
}

export function Toasts() {
  const { toasts } = useApp();
  return (
    <div className="toasts" aria-live="polite">
      <AnimatePresence>
        {toasts.map((toast) => (
          <motion.div key={toast.id} layout layoutDependency={toasts} className="toast" initial={{ opacity: 0, y: 14 }} animate={{ opacity: 1, y: 0 }} exit={{ opacity: 0, transition: { duration: 0.12 } }} transition={spring}>
            {toast.bad ? <CircleAlert size={16} className="warn" /> : <CircleCheck size={16} className="good" />}{toast.text}
          </motion.div>
        ))}
      </AnimatePresence>
    </div>
  );
}

const trialSeconds = 15;

export function TrialDialog() {
  const { trial, endTrial, display } = useApp();
  const [left, setLeft] = useState(trialSeconds);
  const keep = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    if (!trial) return;
    const deadline = Date.now() + trialSeconds * 1000;
    setLeft(trialSeconds);
    keep.current?.focus();
    const timer = setInterval(() => {
      const seconds = Math.ceil((deadline - Date.now()) / 1000);
      setLeft(Math.max(0, seconds));
      if (seconds <= 0) { clearInterval(timer); void endTrial(false); }
    }, 200);
    const onKey = (event: KeyboardEvent) => { if (event.key === "Escape") void endTrial(false); };
    window.addEventListener("keydown", onKey);
    return () => { clearInterval(timer); window.removeEventListener("keydown", onKey); };
  }, [trial, endTrial]);

  return (
    <AnimatePresence>
      {trial && (
        <motion.div className="scrim" initial={{ opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0, transition: { duration: 0.12 } }} transition={{ duration: 0.16 }}>
          <motion.div className="dialog" role="alertdialog" aria-modal="true" aria-labelledby="trial-title" initial={{ y: 12, scale: 0.98 }} animate={{ y: 0, scale: 1 }} transition={spring}>
            <div className="ring">
              <svg viewBox="0 0 48 48"><circle cx="24" cy="24" r="21" /><circle className="ring-left" cx="24" cy="24" r="21" pathLength={1} style={{ strokeDashoffset: 1 - left / trialSeconds }} /></svg>
              <span>{left}</span>
            </div>
            <h2 id="trial-title">Keep {display.width} × {display.height} at {display.hz} Hz?</h2>
            <p>If you do nothing, your previous resolution comes back in {left} {left === 1 ? "second" : "seconds"}.</p>
            <div className="dialog-actions">
              <button type="button" className="button" onClick={() => void endTrial(false)}>Go back</button>
              <button type="button" className="button primary" ref={keep} onClick={() => void endTrial(true)}>Keep it</button>
            </div>
          </motion.div>
        </motion.div>
      )}
    </AnimatePresence>
  );
}
