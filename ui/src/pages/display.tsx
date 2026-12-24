import { Eye, RotateCcw } from "lucide-react";
import { useApp } from "../app-state";
import { curve, looks, neutral, sameLook } from "../color";
import { Slider } from "../components/controls";
import { ConfigPicker, Note, PageHeader } from "../components/shell";
import { call } from "../host";
import type { Look } from "../types";

const signed = (value: number) => (value > 0 ? `+${value}` : String(value));
const steps = Array.from({ length: 16 }, (_, index) => Math.round((index < 6 ? index * 6 : 30 + (index - 5) * 22.5)));

function ToneCurve({ look }: { look: Look }) {
  const points = Array.from({ length: 41 }, (_, index) => `${index * 2.5},${100 - curve(index / 40, look) * 100}`).join(" ");
  return (
    <figure className="curve">
      <svg viewBox="0 0 100 100" role="img" aria-label="Tone curve: how dark and bright areas change">
        <path d="M25 0V100M50 0V100M75 0V100M0 25H100M0 50H100M0 75H100" className="curve-grid" />
        <path d="M0 100 100 0" className="curve-base" />
        <polyline points={points} className="curve-line" />
      </svg>
      <figcaption><span>Shadows</span><span>Highlights</span></figcaption>
    </figure>
  );
}

export function DisplayPage() {
  const { state, display, editing, change } = useApp();
  const look = editing.look;
  const set = (patch: Partial<Look>) => change({ ...editing, look: { ...look, ...patch } });
  const assigned = state.games.filter((game) => state.assignments[game.id] === editing.id);
  const pictured = assigned.find((game) => game.hasHero) ?? state.games.find((game) => game.hasHero);
  const elsewhere = state.windowDisplay !== state.target;
  const compare = (on: boolean) => void call("compare", { on });

  return (
    <>
      <PageHeader title="Display" detail="Make games look how you want. Changes show on your screen right away." />
      <div className="columns">
        <section className="panel display-left">
          <div className="panel-bar">
            <ConfigPicker />
            <button type="button" className="button" onPointerDown={() => compare(true)} onPointerUp={() => compare(false)} onPointerLeave={(event) => { if (event.buttons) compare(false); }}
              onKeyDown={(event) => { if (event.key === " " && !event.repeat) compare(true); }} onKeyUp={(event) => { if (event.key === " ") compare(false); }}>
              <Eye size={15} />Hold to compare
            </button>
          </div>
          <div className="scene">
            {pictured ? <img src={`https://art.gamut/hero/${encodeURIComponent(pictured.id)}`} alt={`${pictured.name} artwork`} draggable={false} /> : <div className="scene-blank" />}
            <ToneCurve look={look} />
          </div>
          <div className="steps" aria-hidden="true">{steps.map((level) => <span key={level} style={{ background: `rgb(${level} ${level} ${level})` }} />)}</div>
          <p className="steps-note">Raise Shadow boost until you can tell the first few squares apart.</p>
          <hr />
          <div className="panel-title"><h2>Looks</h2><span>A starting point you can tune</span></div>
          <div className="looks">
            {looks.map((item) => (
              <button key={item.name} type="button" className="look" aria-pressed={sameLook(item.look, look)} onClick={() => set(item.look)}>
                <b>{item.name}</b><span>{item.detail}</span>
              </button>
            ))}
          </div>
        </section>
        <section className="panel display-right">
          <div className="panel-title"><h2>Picture</h2>
            <button type="button" className="text-button" disabled={sameLook(look, neutral)} onClick={() => set(neutral)}><RotateCcw size={13} />Reset all</button>
          </div>
          <div className="sliders">
            <Slider label="Saturation" value={look.saturation} min={0} max={200} origin={50} reset={50} format={(v) => signed((v - 50) * 2)} onChange={(saturation) => set({ saturation })} />
            <Slider label="Brightness" value={look.brightness} min={20} max={100} origin={50} reset={50} format={(v) => signed(v - 50)} onChange={(brightness) => set({ brightness })} />
            <Slider label="Contrast" value={look.contrast} min={20} max={150} origin={50} reset={50} format={(v) => signed(v - 50)} onChange={(contrast) => set({ contrast })} />
            <Slider label="Gamma" value={look.gamma} min={0.4} max={3} step={0.02} origin={1} reset={1} format={(v) => v.toFixed(2)} onChange={(gamma) => set({ gamma })} />
            <Slider label="Shadow boost" value={look.shadows} min={0} max={200} reset={0} onChange={(shadows) => set({ shadows })} />
            <Slider label="Temperature" value={look.temperature} min={-200} max={200} origin={0} reset={0} track="linear-gradient(90deg, #6fa8ff, #d8d8d8 50%, #ffae57)" format={(v) => (v === 0 ? "Neutral" : v > 0 ? `Warm ${v}` : `Cool ${-v}`)} onChange={(temperature) => set({ temperature })} />
            {display.nvidia && <Slider label="Hue" value={look.hue} min={0} max={359} reset={0} track="linear-gradient(90deg, #ff5a5a, #ffd65a, #5aff7a, #5ad8ff, #7a5aff, #ff5ad0, #ff5a5a)" format={(v) => `${v}°`} onChange={(hue) => set({ hue })} />}
          </div>
          <div className="channels">
            <Slider label="Red" value={look.red} min={50} max={150} origin={100} reset={100} onChange={(red) => set({ red })} />
            <Slider label="Green" value={look.green} min={50} max={150} origin={100} reset={100} onChange={(green) => set({ green })} />
            <Slider label="Blue" value={look.blue} min={50} max={150} origin={100} reset={100} onChange={(blue) => set({ blue })} />
          </div>
          {state.limited ? <Note><b>Windows capped this look.</b> Turn on Full color range in Optimizer to go further.</Note>
            : elsewhere ? <Note><b>Wrong screen.</b> This window is on another display. Color is changing on {display.label}.</Note>
            : display.hdr ? <Note><b>HDR is on.</b> Windows ignores brightness, contrast and gamma changes in HDR.</Note> : look.saturation > 100 && display.nvidia ? <Note><b>Extra saturation is on.</b> Past +100, Windows adds the rest. It covers every screen, needs borderless or windowed, and can add a little input delay.</Note> : null}
        </section>
      </div>
    </>
  );
}
