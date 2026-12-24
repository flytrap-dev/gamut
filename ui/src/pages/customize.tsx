import { useState, type KeyboardEvent } from "react";
import { useApp } from "../app-state";
import { Row, Segmented, Select } from "../components/controls";
import { pages, PageHeader } from "../components/shell";
import type { PageId } from "../types";

const accents = [["#ffffff", "White"], ["#7cc4ff", "Sky"], ["#8ce99a", "Mint"], ["#ffc56b", "Amber"], ["#ff8f8f", "Coral"], ["#c3a6ff", "Violet"]];

function HotkeyInput({ value, label, onChange }: { value: string; label: string; onChange(value: string): void }) {
  const [listening, setListening] = useState(false);
  const onKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    if (!listening) return;
    if (event.key === "Tab") return;
    event.preventDefault();
    if (event.key === "Escape") { setListening(false); return; }
    const key = /^Key[A-Z]$/.test(event.code) ? event.code.slice(3) : /^Digit\d$/.test(event.code) ? event.code.slice(5) : /^F\d{1,2}$/.test(event.code) ? event.code : null;
    if (!key || (!event.ctrlKey && !event.altKey && !key.startsWith("F")) || key === "F") return;
    setListening(false);
    onChange([event.ctrlKey && "Ctrl", event.altKey && "Alt", event.shiftKey && "Shift", key].filter(Boolean).join("+"));
  };
  return (
    <button type="button" className="hotkey" data-listening={listening} aria-label={`${label}: ${value}`} onClick={() => setListening(true)} onBlur={() => setListening(false)} onKeyDown={onKeyDown}>
      {listening ? "Press keys" : value.split("+").map((key) => <kbd key={key}>{key}</kbd>)}
    </button>
  );
}

export function CustomizePage() {
  const { state, saveSettings } = useApp();
  const { settings } = state;
  return (
    <>
      <PageHeader title="Customize" detail="How Gamut looks, moves and responds to your keyboard." />
      <div className="columns columns-even">
        <section className="panel">
          <div className="panel-title"><h2>Appearance</h2></div>
          <Row title="Accent" detail="Colors sliders, selections and the main button.">
            <div className="swatches">{accents.map(([color, name]) => <button key={color} type="button" className="swatch" style={{ background: color }} aria-label={name} title={name} aria-pressed={settings.accent === color} onClick={() => saveSettings({ accent: color })} />)}</div>
          </Row>
          <Row title="Opens on" detail="The page you see first.">
            <Select<PageId> label="Start page" width={150} value={settings.startPage} options={pages.map((page) => ({ value: page.id, label: page.label }))} onChange={(startPage) => saveSettings({ startPage })} />
          </Row>
          <div className="block">
            <div className="row-title">Animation</div>
            <p className="muted">Match Windows follows your system setting for animation effects.</p>
            <Segmented label="Animation" value={settings.motion} options={[{ value: "full", label: "Full" }, { value: "reduced", label: "Fades only" }, { value: "system", label: "Match Windows" }]} onChange={(motion) => saveSettings({ motion })} />
          </div>
        </section>
        <section className="panel">
          <div className="panel-title"><h2>Shortcuts</h2><span>These work inside games</span></div>
          <Row title="Pause color" detail="Flip between your look and the original screen."><HotkeyInput label="Pause color" value={settings.lookHotkey} onChange={(lookHotkey) => saveSettings({ lookHotkey })} /></Row>
          <Row title="Show crosshair" detail="Force the crosshair on, even outside a game."><HotkeyInput label="Show crosshair" value={settings.crosshairHotkey} onChange={(crosshairHotkey) => saveSettings({ crosshairHotkey })} /></Row>
        </section>
      </div>
    </>
  );
}
