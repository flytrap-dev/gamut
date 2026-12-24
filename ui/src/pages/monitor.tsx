import { useEffect, useRef, useState } from "react";
import { useApp } from "../app-state";
import { Segmented, Slider } from "../components/controls";
import { PageHeader } from "../components/shell";
import { call, listen } from "../host";
import type { Hardware, Sample } from "../types";

const history = 60;

function Meter({ name, value, detail, series }: { name: string; value: number | null; detail: string; series: (number | null)[] }) {
  const offset = history - series.length;
  const points = series.map((point, index) => `${((index + offset) / (history - 1)) * 100},${40 - ((point ?? 0) / 100) * 38}`);
  return (
    <section className="panel meter">
      <div className="panel-title"><h2>{name}</h2><span>{detail}</span></div>
      <div className="meter-value">{value === null ? "No reading" : <>{Math.round(value)}<small>%</small></>}</div>
      <svg viewBox="0 0 100 40" preserveAspectRatio="none" role="img" aria-label={`${name} over the last minute`}>
        <path d="M0 2H100M0 21H100M0 40H100" className="meter-grid" />
        {points.length > 1 && value !== null && <><polygon points={`${((offset) / (history - 1)) * 100},40 ${points.join(" ")} 100,40`} className="meter-area" /><polyline points={points.join(" ")} className="meter-line" /></>}
      </svg>
    </section>
  );
}

export function MonitorPage() {
  const { state, display, saveSettings, toast } = useApp();
  const [samples, setSamples] = useState<Sample[]>([]);
  const [hardware, setHardware] = useState<Hardware | null>(null);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const now = samples.at(-1);

  useEffect(() => listen<Sample>("sample", (sample) => setSamples((list) => [...list.slice(1 - history), sample])), []);
  useEffect(() => {
    let current = true;
    setHardware(null);
    call<Hardware>("hardware").then((next) => { if (current) setHardware(next); }).catch(() => { if (current) setHardware({ brightness: null, contrast: null }); });
    return () => { current = false; };
  }, [state.target]);

  const setControl = (control: "brightness" | "contrast", value: number) => {
    setHardware((old) => old && { ...old, [control]: { ...old[control]!, value } });
    clearTimeout(timer.current);
    timer.current = setTimeout(() => {
      call<boolean>("hardware.set", { control, value }).then((ok) => { if (!ok) toast("The monitor did not accept that change.", true); }).catch((error: Error) => toast(error.message, true));
    }, 120);
  };
  const gb = (value: number | null | undefined) => (value ?? 0).toFixed(1);

  return (
    <>
      <PageHeader title="Monitor" detail="How hard your PC is working, and the screen Gamut controls." />
      <div className="columns columns-wide">
        <div className="meters">
          <Meter name="Graphics" value={now?.gpu ?? null} detail={now?.gpuTemp ? [`${now.gpuTemp} °C`, now.gpuWatts && `${now.gpuWatts} W`, now.gpuClock && `${now.gpuClock} MHz`].filter(Boolean).join(" · ") : state.gpu} series={samples.map((s) => s.gpu)} />
          <Meter name="Processor" value={now?.cpu ?? null} detail="All cores" series={samples.map((s) => s.cpu)} />
          <Meter name="Video memory" value={now?.vram ?? null} detail={now?.vram != null ? `${gb(now.vramUsedGb)} of ${gb(now.vramTotalGb)} GB` : "Needs an NVIDIA card"} series={samples.map((s) => s.vram)} />
          <Meter name="Memory" value={now?.ram ?? null} detail={`${gb(now?.ramUsedGb)} of ${gb(now?.ramTotalGb)} GB`} series={samples.map((s) => s.ram)} />
        </div>
        <section className="panel">
          <div className="panel-title"><h2>Display to control</h2></div>
          <Segmented label="Display" value={state.target} options={state.displays.map((item) => ({ value: item.device, label: item.label, note: item.primary && state.displays.length > 1 ? "main" : undefined }))} onChange={(device) => saveSettings({ display: device })} />
          <dl className="facts facts-gap">
            <div><dt>Model</dt><dd>{display.name}</dd></div>
            <div><dt>Native size</dt><dd>{display.nativeWidth} × {display.nativeHeight}</dd></div>
            <div><dt>Running at</dt><dd>{display.width} × {display.height}, {display.hz} Hz</dd></div>
            <div><dt>Fastest here</dt><dd>{display.modes.find((mode) => mode.width === display.width && mode.height === display.height)?.rates[0] ?? display.hz} Hz</dd></div>
            <div><dt>HDR</dt><dd>{display.hdr ? "On" : display.hdrSupported ? "Off" : "Not supported"}</dd></div>
          </dl>
          <hr />
          <div className="panel-title"><h2>Backlight</h2><span>The monitor's own settings</span></div>
          {hardware === null ? <p className="muted">Asking the monitor…</p> : (
            <div className="sliders">
              {hardware.brightness && <Slider label="Brightness" value={hardware.brightness.value} min={0} max={hardware.brightness.max} onChange={(value) => setControl("brightness", value)} />}
              {hardware.contrast && <Slider label="Contrast" value={hardware.contrast.value} min={0} max={hardware.contrast.max} onChange={(value) => setControl("contrast", value)} />}
              {!hardware.brightness && !hardware.contrast && <p className="muted">This monitor does not answer over its cable. Turn on DDC/CI in the monitor's own menu, then come back.</p>}
            </div>
          )}
        </section>
      </div>
    </>
  );
}
