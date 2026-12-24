import { useApp } from "../app-state";
import { Row, Segmented, Slider, Toggle } from "../components/controls";
import { ConfigPicker, Note, PageHeader } from "../components/shell";
import type { Crosshair } from "../types";

const colors = ["#00ff88", "#00e5ff", "#ffffff", "#ffee00", "#ff3355", "#ff5cf4"];

export function CrosshairArt({ crosshair: c, zoom }: { crosshair: Crosshair; zoom: number }) {
  const near = -Math.floor(c.thickness / 2);
  const far = near + c.thickness;
  const bars: [number, number, number, number][] = [];
  if (c.style === "cross" || c.style === "t") {
    bars.push([near - c.gap - c.size, near, c.size, c.thickness], [far + c.gap, near, c.size, c.thickness], [near, far + c.gap, c.thickness, c.size]);
    if (c.style === "cross") bars.push([near, near - c.gap - c.size, c.thickness, c.size]);
  }
  if (c.dot || c.style === "dot") bars.push([near, near, c.thickness, c.thickness]);
  return (
    <svg className="crosshair-art" width={400 * zoom} height={400 * zoom} viewBox="-200 -200 400 400" opacity={c.opacity / 100} role="img" aria-label="Crosshair preview">
      {c.style === "circle" && c.outline && <circle r={c.size + c.gap} fill="none" stroke="#000" strokeWidth={c.thickness + 2} />}
      {c.style === "circle" && <circle r={c.size + c.gap} fill="none" stroke={c.color} strokeWidth={c.thickness} />}
      {c.outline && bars.map(([x, y, w, h], index) => <rect key={`o${index}`} x={x - 1} y={y - 1} width={w + 2} height={h + 2} fill="#000" />)}
      {bars.map(([x, y, w, h], index) => <rect key={index} x={x} y={y} width={w} height={h} fill={c.color} />)}
    </svg>
  );
}

export function CrosshairPage() {
  const { state, editing, change } = useApp();
  const crosshair = editing.crosshair;
  const set = (patch: Partial<Crosshair>) => change({ ...editing, crosshair: { ...crosshair, ...patch } });
  const reach = crosshair.size + crosshair.gap + crosshair.thickness;
  const zoom = reach <= 50 ? 3 : reach <= 80 ? 2 : reach <= 130 ? 1 : 0.5;
  const pictured = state.games.find((game) => game.hasHero && state.assignments[game.id] === editing.id) ?? state.games.find((game) => game.hasHero);

  return (
    <>
      <PageHeader title="Crosshair" detail="A crosshair drawn over the middle of your screen while you play." />
      <div className="columns">
        <section className="panel crosshair-left">
          <div className="panel-bar"><ConfigPicker /><span className="muted">{crosshair.enabled ? "On" : "Off"}</span><Toggle on={crosshair.enabled} label="Show crosshair" onChange={(enabled) => set({ enabled })} /></div>
          <div className="range">
            {pictured && <img src={`https://art.gamut/hero/${encodeURIComponent(pictured.id)}`} alt="" draggable={false} />}
            <CrosshairArt crosshair={crosshair} zoom={zoom} />
            {zoom > 1 && <span className="range-actual"><CrosshairArt crosshair={crosshair} zoom={1} /></span>}
            <span className="range-label">{zoom > 1 ? `${zoom}× · actual size in the corner` : zoom === 1 ? "Actual size" : "Half size"}</span>
          </div>
          <Note><b>Use borderless or windowed.</b> It cannot draw over exclusive fullscreen. It is a normal window that never touches the game, but some leagues ban overlays, so check the rules first.</Note>
        </section>
        <section className="panel">
          <div className="panel-title"><h2>Shape</h2></div>
          <Segmented label="Shape" value={crosshair.style} options={[{ value: "cross", label: "Cross" }, { value: "t", label: "T" }, { value: "dot", label: "Dot" }, { value: "circle", label: "Circle" }]} onChange={(style) => set({ style })} />
          <div className="sliders sliders-gap">
            {crosshair.style !== "dot" && <Slider label="Length" value={crosshair.size} min={1} max={100} reset={8} format={(v) => `${v} px`} onChange={(size) => set({ size })} />}
            {crosshair.style !== "dot" && <Slider label="Gap" value={crosshair.gap} min={0} max={60} reset={4} format={(v) => `${v} px`} onChange={(gap) => set({ gap })} />}
            <Slider label="Thickness" value={crosshair.thickness} min={1} max={24} reset={2} format={(v) => `${v} px`} onChange={(thickness) => set({ thickness })} />
            <Slider label="Opacity" value={crosshair.opacity} min={10} max={100} reset={100} format={(v) => `${v}%`} onChange={(opacity) => set({ opacity })} />
          </div>
          <div className="field"><span>Color</span>
            <div className="swatches">
              {colors.map((color) => <button key={color} type="button" className="swatch" style={{ background: color }} aria-label={`Color ${color}`} aria-pressed={crosshair.color === color} onClick={() => set({ color })} />)}
              <label className="swatch swatch-any" title="Any color" aria-label="Any color" data-pressed={!colors.includes(crosshair.color)}><input type="color" value={crosshair.color} onChange={(event) => set({ color: event.target.value })} /></label>
            </div>
          </div>
          <Row title="Outline" detail="A black edge that keeps it readable on bright skies."><Toggle on={crosshair.outline} label="Outline" onChange={(outline) => set({ outline })} /></Row>
          {crosshair.style !== "dot" && <Row title="Center dot" detail="Adds a dot in the exact middle."><Toggle on={crosshair.dot} label="Center dot" onChange={(dot) => set({ dot })} /></Row>}
        </section>
      </div>
    </>
  );
}
