import { Check, X } from "lucide-react";
import { motion } from "motion/react";
import { useEffect, useState } from "react";
import { useApp } from "../app-state";
import { Segmented, Select, spring, Toggle } from "../components/controls";
import { Note, PageHeader } from "../components/shell";
import type { Fit, ModeSize } from "../types";

const names: [number, string][] = [[16 / 9, "16:9"], [16 / 10, "16:10"], [4 / 3, "4:3"], [5 / 4, "5:4"], [21 / 9, "21:9"], [32 / 9, "32:9"]];
const ratio = (width: number, height: number) => names.find(([value]) => Math.abs(value - width / height) < 0.02)?.[1] ?? (width / height).toFixed(2);
const key = (mode: { width: number; height: number }) => `${mode.width}x${mode.height}`;
const popular = ["1920x1080", "1680x1050", "1600x900", "1440x1080", "1280x1024", "1280x960", "1024x768", "1280x720", "1440x900", "1152x864"];

function shortList(modes: ModeSize[], native: string, current: string): ModeSize[] {
  const order = [native, current, ...popular];
  const picked = [...new Set(order)].map((id) => modes.find((mode) => key(mode) === id)).filter((mode) => mode !== undefined).slice(0, 8);
  return modes.filter((mode) => picked.includes(mode));
}

export function ResolutionPage() {
  const { state, loaded, display, run, tryMode, change, createProfile, selectedGame } = useApp();
  const [fit, setFit] = useState<Fit>("stretch");
  const [showAll, setShowAll] = useState(false);
  const [custom, setCustom] = useState({ width: "1568", height: String(display.nativeHeight), hz: String(display.hz) });
  const [gameId, setGameId] = useState(selectedGame ?? state.games[0]?.id ?? "");

  useEffect(() => { if (!gameId && state.games[0]) setGameId(state.games[0].id); }, [gameId, state.games]);

  const native = `${display.nativeWidth}x${display.nativeHeight}`;
  const current = key(display);
  const modes = showAll ? display.modes : shortList(display.modes, native, current);
  const rates = display.modes.find((mode) => key(mode) === current)?.rates ?? [display.hz];
  const isNative = current === native;
  const best = (mode: ModeSize) => (mode.rates.includes(display.hz) ? display.hz : mode.rates[0]);
  const use = (mode: ModeSize) => void tryMode({ width: mode.width, height: mode.height, hz: best(mode), fit });

  const find = (width: number, height: number) => display.modes.find((mode) => mode.width === width && mode.height === height);
  const presets = [
    { name: "Native", mode: find(display.nativeWidth, display.nativeHeight), text: "Sharpest picture and the full field of view. Nothing is stretched or cropped." },
    { name: "Stretched 4:3", mode: find(1440, 1080), text: "Player models come out wider and it runs faster than native. You lose some view at the left and right." },
    { name: "Low 4:3", mode: find(1280, 960), text: "The most frames per second. The softest picture of the three." },
  ].filter((preset) => preset.mode !== undefined);

  const game = state.games.find((item) => item.id === gameId);
  const profile = state.profiles.find((item) => item.id === state.assignments[gameId]);
  const rule = profile?.mode;
  const fallback = presets[1]?.mode ?? display.modes[0];
  const ruleSize = rule && rule.width > 0 ? rule : { width: fallback.width, height: fallback.height, hz: best(fallback), fit: "stretch" as Fit };

  const setRule = async (enabled: boolean, size: { width: number; height: number; hz: number; fit: Fit } = ruleSize) => {
    const mode = { width: size.width, height: size.height, hz: size.hz, fit: size.fit, enabled };
    if (profile) { change({ ...profile, mode }); return; }
    if (!game) return;
    const id = await createProfile(game.name, loaded.id, game.id);
    if (id) change({ ...loaded, id, name: game.name, mode });
  };

  const width = Number(custom.width), height = Number(custom.height), hz = Number(custom.hz);
  const customValid = width >= 640 && height >= 480 && hz >= 24;
  const scale = isNative || fit === "stretch" ? { width: 1, height: 1 } : { width: display.width / display.nativeWidth, height: display.height / display.nativeHeight };

  return (
    <>
      <PageHeader title="Resolution" detail="Change resolution and refresh rate without leaving Gamut." />
      <div className="columns columns-wide">
        <div className="stack">
          <section className="panel">
            <div className="now">
              <div>
                <span className="muted">Now on {display.label}</span>
                <motion.div key={current} className="now-size" initial={{ opacity: 0.2, y: 6 }} animate={{ opacity: 1, y: 0 }} transition={spring}>{display.width} × {display.height}</motion.div>
                <span className="now-detail">{display.hz} Hz · {ratio(display.width, display.height)}{isNative && " · native"}</span>
              </div>
              <figure className="frame">
                <div className="frame-panel" style={{ aspectRatio: `${display.nativeWidth} / ${display.nativeHeight}` }}>
                  <motion.div className="frame-picture" initial={false} animate={{ scaleX: scale.width, scaleY: scale.height }} transition={spring} />
                  <span className="frame-ratio">{ratio(display.width, display.height)}</span>
                  <b>{((display.width * display.height) / 1e6).toFixed(2)} MP</b>
                </div>
                <figcaption>{isNative ? "fills the panel" : fit === "stretch" ? "stretched to fill the panel" : fit === "center" ? "centered with black bars" : "scaled by your driver"}</figcaption>
              </figure>
            </div>
            <hr />
            <div className="panel-title"><h2>Resolution</h2>
              <button type="button" className="text-button" aria-expanded={showAll} onClick={() => setShowAll(!showAll)}>{showAll ? "Show fewer" : `All ${display.modes.length} sizes this display supports`}</button>
            </div>
            <Segmented label="Resolution" columns={4} value={current} options={modes.map((mode) => ({ value: key(mode), label: `${mode.width} × ${mode.height}`, note: ratio(mode.width, mode.height) === "4:3" ? "4:3" : undefined }))}
              onChange={(id) => { const mode = display.modes.find((item) => key(item) === id); if (mode) use(mode); }} />
            <div className="split">
              <div>
                <div className="panel-title"><h2>Refresh rate</h2></div>
                <Segmented label="Refresh rate" columns={Math.min(5, Math.max(3, rates.length))} value={display.hz} options={rates.slice(0, 5).map((rate) => ({ value: rate, label: `${rate} Hz` }))}
                  onChange={(rate) => void tryMode({ width: display.width, height: display.height, hz: rate, fit })} />
              </div>
              <div>
                <div className="panel-title"><h2>Fit</h2></div>
                <Segmented label="How smaller sizes fill the screen" value={fit} options={[{ value: "stretch", label: "Stretch" }, { value: "center", label: "Center" }, { value: "default", label: "Driver" }]}
                  onChange={(next) => { setFit(next); if (!isNative) void tryMode({ width: display.width, height: display.height, hz: display.hz, fit: next }); }} />
              </div>
            </div>
          </section>
          <form className="panel custom" onSubmit={(event) => { event.preventDefault(); if (customValid) void tryMode({ width, height, hz, fit }); }}>
            <h2>Custom</h2>
            <input className="input" inputMode="numeric" aria-label="Width" value={custom.width} onChange={(event) => setCustom({ ...custom, width: event.target.value.replace(/\D/g, "").slice(0, 4) })} />
            <span>×</span>
            <input className="input" inputMode="numeric" aria-label="Height" value={custom.height} onChange={(event) => setCustom({ ...custom, height: event.target.value.replace(/\D/g, "").slice(0, 4) })} />
            <span>at</span>
            <label className="input input-unit"><input inputMode="numeric" aria-label="Refresh rate in hertz" value={custom.hz} onChange={(event) => setCustom({ ...custom, hz: event.target.value.replace(/\D/g, "").slice(0, 3) })} />Hz</label>
            <button type="submit" className="button" disabled={!customValid}>Try it</button>
          </form>
          {display.custom.length > 0 && (
            <div className="saved-sizes"><span>Your custom sizes</span>
              {display.custom.map(([w, h]) => (
                <span key={`${w}x${h}`} className="chip">{w} × {h}<button type="button" aria-label={`Remove ${w} by ${h}`} title="Remove" onClick={() => void run("mode.forget", { width: w, height: h }, `${w} × ${h} removed`)}><X size={14} /></button></span>
              ))}
            </div>
          )}
        </div>
        <section className="panel presets">
          <div className="panel-title"><h2>PvP presets</h2><span>Tap one to try it</span></div>
          {presets.map(({ name, mode, text }) => (
            <div className="preset" key={name}>
              <div className="preset-top"><b>{name}</b><span>{mode!.width} × {mode!.height}</span>
                {key(mode!) === current ? <span className="in-use"><Check size={14} />In use</span> : <button type="button" className="button small" aria-label={`Use ${name}`} onClick={() => use(mode!)}>Use</button>}
              </div>
              <p>{text}</p>
            </div>
          ))}
          <div className="preset rule">
            <div className="preset-top"><b>Per-game rules</b><Toggle on={rule?.enabled ?? false} label="Use this rule" disabled={!game} onChange={(on) => void setRule(on)} /></div>
            {game ? (
              <>
                <div className="rule-picks">
                  <Select label="Game" value={gameId} options={state.games.map((item) => ({ value: item.id, label: item.name }))} onChange={setGameId} />
                  <Select label="Resolution for this game" value={key(ruleSize)} options={display.modes.map((mode) => ({ value: key(mode), label: `${mode.width} × ${mode.height}` }))}
                    onChange={(id) => { const mode = display.modes.find((item) => key(item) === id)!; void setRule(rule?.enabled ?? true, { ...ruleSize, width: mode.width, height: mode.height, hz: best(mode) }); }} />
                </div>
                <p>{rule?.enabled ? `${game.name} starts in ${ruleSize.width} × ${ruleSize.height} and goes back to normal when it closes.` : `${game.name} starts in whatever resolution you are using.`}</p>
              </>
            ) : <p>Add a game in Library to give it its own resolution.</p>}
          </div>
          <Note><b>Note</b> · HDR is {display.hdr ? "on" : "off"} on this display. A changed mode asks before it stays.</Note>
        </section>
      </div>
    </>
  );
}
