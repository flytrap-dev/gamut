import { Check, ChevronDown } from "lucide-react";
import { AnimatePresence, motion } from "motion/react";
import { useEffect, useId, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";

export const spring = { type: "spring", stiffness: 520, damping: 40, mass: 0.8 } as const;

type SliderProps = {
  label: string; value: number; min: number; max: number; step?: number; origin?: number; reset?: number;
  format?(value: number): string; hint?: string; track?: string; onChange(value: number): void;
};

export function Slider({ label, value, min, max, step = 1, origin = min, reset, format = String, hint, track, onChange }: SliderProps) {
  const rail = useRef<HTMLDivElement>(null);
  const [dragging, setDragging] = useState(false);
  const share = (point: number) => (point - min) / (max - min);
  const place = share(value);
  const start = share(origin);

  const commit = (next: number) => {
    const rounded = Number((Math.round((next - min) / step) * step + min).toFixed(4));
    const clamped = Math.min(max, Math.max(min, rounded));
    if (clamped !== value) onChange(clamped);
  };
  const fromPointer = (event: PointerEvent) => {
    const box = rail.current!.getBoundingClientRect();
    commit(min + ((event.clientX - box.left) / box.width) * (max - min));
  };
  const onKeyDown = (event: KeyboardEvent) => {
    const jump = event.shiftKey ? 10 : 1;
    const moves: Record<string, number> = {
      ArrowRight: value + step * jump, ArrowUp: value + step * jump, ArrowLeft: value - step * jump, ArrowDown: value - step * jump, Home: min, End: max,
    };
    if (!(event.key in moves)) return;
    event.preventDefault();
    commit(moves[event.key]);
  };
  const style = {
    "--place": place, "--from": Math.min(place, start), "--span": Math.abs(place - start), ...(track ? { "--track": track } : {}),
  } as CSSProperties;

  return (
    <div className="slider" data-dragging={dragging} style={style}>
      <div className="slider-top">
        <span className="slider-label">{label}</span>
        {hint && <span className="slider-hint">{hint}</span>}
        <span className="slider-value">{format(value)}</span>
      </div>
      <div
        className="slider-hit" role="slider" tabIndex={0} aria-label={label} aria-valuemin={min} aria-valuemax={max} aria-valuenow={value} aria-valuetext={format(value)}
        title={reset === undefined ? undefined : "Double-click to reset"}
        onKeyDown={onKeyDown}
        onDoubleClick={() => reset !== undefined && onChange(reset)}
        onPointerDown={(event) => { event.currentTarget.setPointerCapture(event.pointerId); setDragging(true); fromPointer(event); }}
        onPointerMove={(event) => { if (dragging) fromPointer(event); }}
        onPointerUp={() => setDragging(false)} onPointerCancel={() => setDragging(false)}
      >
        <div className="slider-rail" ref={rail} data-colored={Boolean(track)}>
          {!track && <div className="slider-fill" />}
          {origin !== min && <div className="slider-origin" style={{ left: `${start * 100}%` }} />}
          <div className="slider-carrier"><div className="slider-thumb" /></div>
        </div>
      </div>
    </div>
  );
}

export function Toggle({ on, label, disabled, onChange }: { on: boolean; label: string; disabled?: boolean; onChange(on: boolean): void }) {
  return (
    <button type="button" className="toggle" role="switch" aria-checked={on} aria-label={label} disabled={disabled} onClick={() => onChange(!on)}>
      <span className="toggle-knob" />
    </button>
  );
}

type Option<T> = { value: T; label: string; note?: string };

export function Segmented<T extends string | number>({ label, value, options, columns, onChange }: {
  label: string; value: T | null; options: Option<T>[]; columns?: number; onChange(value: T): void;
}) {
  const group = useId();
  return (
    <div className="segmented" role="radiogroup" aria-label={label} style={{ gridTemplateColumns: `repeat(${columns ?? options.length}, minmax(0, 1fr))` }}>
      {options.map((option) => {
        const selected = option.value === value;
        return (
          <button key={option.value} type="button" role="radio" aria-checked={selected} className="segment" onClick={() => { if (!selected) onChange(option.value); }}>
            {selected && <motion.span className="segment-fill" layoutId={group} layoutDependency={value} transition={spring} />}
            <span className="segment-text">{option.label}{option.note && <small>{option.note}</small>}</span>
          </button>
        );
      })}
    </div>
  );
}

export function Select<T extends string>({ label, value, options, width, onChange }: {
  label: string; value: T; options: Option<T>[]; width?: number; onChange(value: T): void;
}) {
  const [open, setOpen] = useState(false);
  const [cursor, setCursor] = useState(0);
  const root = useRef<HTMLDivElement>(null);
  const list = useRef<HTMLDivElement>(null);
  const current = options.find((option) => option.value === value);

  useEffect(() => {
    if (!open) return;
    const close = (event: globalThis.PointerEvent) => { if (!root.current?.contains(event.target as Node)) setOpen(false); };
    window.addEventListener("pointerdown", close);
    return () => window.removeEventListener("pointerdown", close);
  }, [open]);

  useEffect(() => { list.current?.children[cursor]?.scrollIntoView({ block: "nearest" }); }, [cursor, open]);

  const show = () => { setCursor(Math.max(0, options.findIndex((option) => option.value === value))); setOpen(true); };
  const choose = (option: Option<T>) => { setOpen(false); if (option.value !== value) onChange(option.value); };
  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key === "Escape" && open) { event.stopPropagation(); setOpen(false); }
    if (event.key === "ArrowDown" || event.key === "ArrowUp") {
      event.preventDefault();
      if (!open) show();
      else setCursor((at) => (at + (event.key === "ArrowDown" ? 1 : -1) + options.length) % options.length);
    }
    if ((event.key === "Enter" || event.key === " ") && open) { event.preventDefault(); choose(options[cursor]); }
    if (event.key === "Tab") setOpen(false);
  };

  return (
    <div className="select" ref={root} style={{ width }} onKeyDown={onKeyDown}>
      <button type="button" className="select-button" aria-haspopup="listbox" aria-expanded={open} aria-label={label} onClick={() => (open ? setOpen(false) : show())}>
        <span>{current?.label ?? "Choose"}</span><ChevronDown size={14} data-open={open} />
      </button>
      <AnimatePresence>
        {open && (
          <motion.div
            className="select-list" role="listbox" aria-label={label} ref={list}
            initial={{ opacity: 0, y: -4, scale: 0.98 }} animate={{ opacity: 1, y: 0, scale: 1 }} exit={{ opacity: 0, transition: { duration: 0.08 } }} transition={{ duration: 0.14, ease: [0.2, 0, 0, 1] }}
          >
            {options.map((option, index) => (
              <div key={option.value} role="option" aria-selected={option.value === value} data-cursor={index === cursor} className="select-option"
                onPointerEnter={() => setCursor(index)} onClick={() => choose(option)}>
                <span>{option.label}</span>{option.note && <small>{option.note}</small>}{option.value === value && <Check size={14} />}
              </div>
            ))}
          </motion.div>
        )}
      </AnimatePresence>
    </div>
  );
}

export function Row({ title, detail, tags, children }: { title: string; detail: string; tags?: string[]; children: ReactNode }) {
  return (
    <div className="row">
      <div className="row-text">
        <div className="row-title">{title}{tags?.map((tag) => <span key={tag} className="tag">{tag}</span>)}</div>
        <p>{detail}</p>
      </div>
      {children}
    </div>
  );
}
