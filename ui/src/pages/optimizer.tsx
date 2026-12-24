import { Image, RotateCcw, Zap } from "lucide-react";
import { useEffect, useState } from "react";
import { useApp } from "../app-state";
import { Row, Segmented, Select, Slider, Toggle } from "../components/controls";
import { Note, PageHeader } from "../components/shell";
import { call } from "../host";
import type { Driver, Tweak } from "../types";

const tweakText: Record<string, { title: string; detail: string }> = {
  gameMode: { title: "Game Mode", detail: "Windows holds back updates and background work while you play." },
  captures: { title: "Stop background recording", detail: "Turns off Xbox clip capture, which uses the GPU while you play." },
  mouse: { title: "Raw mouse movement", detail: "Turns off pointer acceleration, so the same flick always travels the same distance." },
  windowed: { title: "Faster borderless games", detail: "Lets older DirectX games skip a frame of delay in a window." },
  vrr: { title: "Smoother windowed games", detail: "Lets G-SYNC and FreeSync monitors match the frame rate in older windowed games." },
  shortcuts: { title: "No Sticky Keys popups", detail: "Tapping or holding Shift in a game no longer opens a Windows prompt." },
  shaderCache: { title: "Bigger shader cache", detail: "Keeps up to 10 GB of compiled effects on your drive, so games rebuild them less and stutter less." },
  suggestions: { title: "No Windows suggestions", detail: "Stops Windows from installing suggested apps and showing tips in the background." },
  sharing: { title: "Stop sharing updates", detail: "Windows stops uploading updates to other PCs, which can raise your ping." },
  hags: { title: "GPU scheduling", detail: "The graphics card manages its own memory queue. DLSS frame generation needs it." },
  colorRange: { title: "Full color range", detail: "Removes the limit Windows puts on strong brightness and gamma changes." },
  transparency: { title: "Plain window backgrounds", detail: "Turns off blur in the taskbar and Start. A small saving on weaker GPUs." },
};
const order = Object.keys(tweakText);
const recommended = ["gameMode", "captures", "mouse", "windowed", "shortcuts", "shaderCache", "suggestions"];
const bestPicture: Driver = { filtering: "quality", anisotropic: 16, lowLatency: "default", vsync: "default", maxPower: true, fpsCap: 0 };
const bestSpeed: Driver = { filtering: "performance", anisotropic: 0, lowLatency: "ultra", vsync: "off", maxPower: true, fpsCap: 0 };
const matches = (a: Driver, b: Driver) => (Object.keys(b) as (keyof Driver)[]).every((name) => a[name] === b[name]);

export function OptimizerPage() {
  const { state, toast, saveSettings, selectedGame, selectGame } = useApp();
  const [tweaks, setTweaks] = useState<Tweak[] | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [saved, setSaved] = useState<Driver | null>(null);
  const [draft, setDraft] = useState<Driver | null>(null);
  const game = state.games.find((item) => item.id === selectedGame) ?? state.games[0];
  const gameId = game?.id;

  useEffect(() => { call<Tweak[]>("tweaks").then(setTweaks).catch((error: Error) => toast(error.message, true)); }, [toast]);
  useEffect(() => {
    if (!gameId || !state.nvidia) return;
    let current = true;
    call<Driver>("driver", { gameId }).then((next) => { if (current) { setSaved(next); setDraft(next); } }).catch((error: Error) => toast(error.message, true));
    return () => { current = false; };
  }, [gameId, state.nvidia, toast]);

  const setTweak = async (id: string, on: boolean) => {
    setBusy(id);
    try { setTweaks(await call<Tweak[]>("tweaks.set", { id, on })); }
    catch (error) { toast((error as Error).message, true); }
    setBusy(null);
  };
  const missing = recommended.filter((id) => tweaks?.find((tweak) => tweak.id === id)?.on === false);
  const useRecommended = async () => { for (const id of missing) await setTweak(id, true); toast("Recommended settings are on"); };
  const applyDriver = async (values: Driver | null) => {
    setBusy("driver");
    try {
      const next = await call<Driver>(values ? "driver.set" : "driver.reset", { gameId, values });
      setSaved(next);
      setDraft(next);
      toast(values ? `Saved for ${game!.name}. Restart the game to see it.` : `${game!.name} is back to driver defaults`);
    } catch (error) { toast((error as Error).message, true); }
    setBusy(null);
  };
  const patch = (values: Partial<Driver>) => draft && setDraft({ ...draft, ...values });
  const changed = saved && draft && !matches(saved, draft);
  const restart = tweaks?.some((tweak) => tweak.pendingRestart);

  return (
    <>
      <PageHeader title="Optimizer" detail="Windows and GPU settings that make a real difference. Every one can be undone." />
      <div className="columns columns-even">
        <section className="panel scroll">
          <div className="panel-title"><h2>Windows</h2>
            {tweaks && (missing.length > 0
              ? <button type="button" className="button small" disabled={busy !== null} onClick={() => void useRecommended()}>Turn on {missing.length} recommended</button>
              : <span>Recommended settings are on</span>)}
          </div>
          <Row title="High performance while gaming" detail="Switches the power plan when a game opens and puts it back when it closes.">
            <Toggle on={state.settings.boostPower} label="High performance while gaming" onChange={(boostPower) => saveSettings({ boostPower })} />
          </Row>
          <Row title="Quiet background apps" detail="Browsers, launchers and cloud sync give way to your game when the processor is busy.">
            <Toggle on={state.settings.quietApps} label="Quiet background apps" onChange={(quietApps) => saveSettings({ quietApps })} />
          </Row>
          {tweaks && order.map((id) => {
            const tweak = tweaks.find((item) => item.id === id);
            if (!tweak) return null;
            const tags = [tweak.needsAdmin && "Admin", tweak.needsRestart && "Restart"].filter((tag) => tag !== false);
            return <Row key={id} title={tweakText[id].title} detail={tweakText[id].detail} tags={tags}><Toggle on={tweak.on} label={tweakText[id].title} disabled={busy !== null} onChange={(on) => void setTweak(id, on)} /></Row>;
          })}
          {restart && <Note><b>Restart your PC</b> to finish the change you just made.</Note>}
        </section>
        <section className="panel">
          <div className="panel-title"><h2>GPU settings per game</h2><span>{state.gpu}</span></div>
          {!state.nvidia ? <p className="muted">These settings live in the NVIDIA driver, and this PC has no NVIDIA card. Color, resolution and crosshair still work.</p>
            : !game ? <p className="muted">Add a game in Library first.</p>
            : draft && (
              <>
                <Select label="Game" value={game.id} options={state.games.map((item) => ({ value: item.id, label: item.name }))} onChange={selectGame} />
                <div className="looks looks-two">
                  <button type="button" className="look" aria-pressed={matches(draft, bestPicture)} onClick={() => setDraft(bestPicture)}><b><Image size={15} />Best picture</b><span>Sharper textures at a distance</span></button>
                  <button type="button" className="look" aria-pressed={matches(draft, bestSpeed)} onClick={() => setDraft(bestSpeed)}><b><Zap size={15} />Fastest</b><span>Less delay, more frames</span></button>
                </div>
                <div className="driver">
                  <span>Texture detail</span>
                  <Segmented label="Texture detail" value={draft.filtering} options={[{ value: "default", label: "Default" }, { value: "quality", label: "High" }, { value: "performance", label: "Fast" }]} onChange={(filtering) => patch({ filtering })} />
                  <span>Angled surfaces</span>
                  <Segmented label="Anisotropic filtering" value={draft.anisotropic} options={[{ value: 0, label: "Game" }, { value: 4, label: "4×" }, { value: 8, label: "8×" }, { value: 16, label: "16×" }]} onChange={(anisotropic) => patch({ anisotropic })} />
                  <span>Low latency</span>
                  <Segmented label="Low latency" value={draft.lowLatency} options={[{ value: "default", label: "Default" }, { value: "on", label: "On" }, { value: "ultra", label: "Ultra" }]} onChange={(lowLatency) => patch({ lowLatency })} />
                  <span>V-Sync</span>
                  <Segmented label="V-Sync" value={draft.vsync} options={[{ value: "default", label: "Game" }, { value: "off", label: "Off" }, { value: "on", label: "On" }]} onChange={(vsync) => patch({ vsync })} />
                  <span>Full GPU speed</span>
                  <Toggle on={draft.maxPower} label="Keep the GPU at full speed" onChange={(maxPower) => patch({ maxPower })} />
                </div>
                <Slider label="Frame limit" value={draft.fpsCap === 0 ? 20 : draft.fpsCap} min={20} max={1000} step={5} reset={20} format={(value) => (value <= 20 ? "None" : `${value} fps`)} onChange={(value) => patch({ fpsCap: value <= 20 ? 0 : value })} />
                <div className="panel-end">
                  <button type="button" className="button" disabled={busy !== null} onClick={() => void applyDriver(null)}><RotateCcw size={15} />Driver defaults</button>
                  <button type="button" className="button primary" disabled={!changed || busy !== null} onClick={() => void applyDriver(draft)}>Save for {game.name}</button>
                </div>
              </>
            )}
        </section>
      </div>
    </>
  );
}
