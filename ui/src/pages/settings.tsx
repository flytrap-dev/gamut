import { Download, RefreshCw } from "lucide-react";
import { useApp } from "../app-state";
import { Row, Segmented, Select, Toggle } from "../components/controls";
import { Note, PageHeader } from "../components/shell";
import { call } from "../host";
import type { Update } from "../types";

const updateTitle = (update: Update, version: string) => ({
  idle: `Version ${version}`, checking: "Checking for updates", current: `Version ${version} is the newest`, available: `Version ${update.version} is ready`,
  downloading: `Downloading version ${update.version}`, installing: `Installing version ${update.version}`, failed: `Version ${version}`,
})[update.phase];

const noteLines = (notes: string | null) => (notes ?? "").split(/\r?\n/).filter((line) => !line.startsWith("#")).map((line) => line.replace(/^\s*[-*]\s+/, "").replaceAll("**", "").trim()).filter(Boolean).slice(0, 5);

function UpdateBlock({ update, version }: { update: Update; version: string }) {
  const ready = update.phase === "available";
  const busy = update.phase === "checking" || update.phase === "downloading" || update.phase === "installing";
  const lines = ready ? noteLines(update.notes) : [];
  return (
    <div className="update" aria-live="polite">
      <div className="update-top">
        <div className="row-text">
          <div className="row-title">{updateTitle(update, version)}</div>
          <p className={update.error ? "update-error" : undefined}>{update.error ?? (ready ? "Gamut closes, updates and opens again. Your configs stay." : "Updates come from Gamut's page on GitHub.")}</p>
        </div>
        <button type="button" className={`button small${ready ? " primary" : ""}`} disabled={busy} onClick={() => void call("update")}>
          {ready ? <Download size={14} /> : <RefreshCw size={14} className={update.phase === "checking" ? "spin" : ""} />}{ready ? "Update now" : "Check for updates"}
        </button>
      </div>
      {update.phase === "downloading" && <div className="update-bar" role="progressbar" aria-label="Download" aria-valuenow={Math.round(update.share * 100)} aria-valuemin={0} aria-valuemax={100}><span style={{ transform: `scaleX(${update.share})` }} /></div>}
      {lines.length > 0 && <ul className="update-notes">{lines.map((line) => <li key={line}>{line}</li>)}</ul>}
    </div>
  );
}

export function SettingsPage() {
  const { state, loaded, display, saveSettings, run } = useApp();
  const { settings } = state;
  return (
    <>
      <PageHeader title="Settings" detail="When Gamut runs and what it does on its own." />
      <div className="columns columns-even">
        <section className="panel">
          <div className="panel-title"><h2>Starting and closing</h2></div>
          <Row title="Start with Windows" detail="Puts your loaded config on when you sign in, and waits in the tray without opening the window."><Toggle on={state.autostart} label="Start with Windows" onChange={(on) => void run("autostart", { on }, on ? "Gamut will start with Windows" : "Gamut will not start with Windows")} /></Row>
          <Row title="Loaded config" detail="Used on your desktop and in games without their own.">
            <Select label="Loaded config" width={150} value={loaded.id} options={state.profiles.map((profile) => ({ value: profile.id, label: profile.name }))} onChange={(loadedProfile) => saveSettings({ loadedProfile })} />
          </Row>
          <Row title="Switch configs by game" detail="Color follows the game in front. Resolution changes when it opens and closes."><Toggle on={settings.autoSwitch} label="Switch configs by game" onChange={(autoSwitch) => saveSettings({ autoSwitch })} /></Row>
          <div className="block block-end">
            <div className="row-title">When I close the window</div>
            <p className="muted">{settings.closeToTray ? "Your configs keep working from the tray. The window is unloaded to free memory." : "Gamut stops, puts your display back to normal, and stops switching configs."}</p>
            <Segmented label="When I close the window" value={settings.closeToTray ? "tray" : "quit"} options={[{ value: "tray", label: "Stay in tray" }, { value: "quit", label: "Close fully" }]} onChange={(choice) => saveSettings({ closeToTray: choice === "tray" })} />
          </div>
          <Row title="Hidden games" detail={state.hiddenCount === 0 ? "You have not hidden any games." : `${state.hiddenCount} hidden from your library.`}><button type="button" className="button small" disabled={state.hiddenCount === 0} onClick={() => void run("games.unhide", {}, "Hidden games are back")}>Show again</button></Row>
        </section>
        <section className="panel">
          <div className="panel-title"><h2>This PC</h2></div>
          <dl className="facts">
            <div><dt>Graphics</dt><dd>{state.gpu}</dd></div>
            <div><dt>Processor</dt><dd>{state.cpu}</dd></div>
            <div><dt>Display</dt><dd>{display.name}</dd></div>
            <div><dt>Saturation runs on</dt><dd>{display.nvidia ? "NVIDIA driver" : "Windows Magnifier"}</dd></div>
          </dl>
          <hr />
          <div className="panel-title"><h2>Updates</h2></div>
          <UpdateBlock update={state.update} version={state.version} />
          <Row title="Check once a day" detail="Tells you when a new version is out. It never installs by itself, and waits while you play."><Toggle on={settings.checkUpdates} label="Check for updates once a day" onChange={(checkUpdates) => saveSettings({ checkUpdates })} /></Row>
          <Note><b>Quitting puts everything back.</b> Right-click the tray icon for quick controls, a restart, or to quit and return your screen to how it was.</Note>
        </section>
      </div>
    </>
  );
}
