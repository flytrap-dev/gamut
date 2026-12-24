import type { Look, Profile } from "./types";

export const neutral: Look = {
  saturation: 50, brightness: 50, contrast: 50, gamma: 1, shadows: 0, temperature: 0, hue: 0, red: 100, green: 100, blue: 100,
};

export const looks: { name: string; detail: string; look: Look }[] = [
  { name: "Neutral", detail: "No color changes", look: neutral },
  { name: "Vivid", detail: "Rich color, clean contrast", look: { ...neutral, saturation: 74, contrast: 54 } },
  { name: "Competitive", detail: "Players stand out, dark corners open up", look: { ...neutral, saturation: 80, contrast: 52, gamma: 1.08, shadows: 42 } },
  { name: "Night vision", detail: "For dark maps and night raids", look: { ...neutral, saturation: 62, brightness: 52, gamma: 1.22, shadows: 75 } },
  { name: "Cinematic", detail: "Deep blacks, a little warmth", look: { ...neutral, saturation: 60, contrast: 57, gamma: 0.95, temperature: 14 } },
  { name: "Crisp", detail: "Cooler whites, sharper steps", look: { ...neutral, saturation: 64, contrast: 56, temperature: -18 } },
];

export const sameLook = (a: Look, b: Look) => (Object.keys(neutral) as (keyof Look)[]).every((key) => a[key] === b[key]);

export function curve(x: number, look: Look): number {
  let value = (x - 0.5) * (1 + (look.contrast - 50) / 50) + 0.5 + (look.brightness - 50) / 100;
  value = Math.min(1, Math.max(0, value)) ** (1 / look.gamma);
  value += (look.shadows / 100) * 1.6 * value * (1 - value) ** 3;
  return Math.min(1, Math.max(0, value));
}

export function describeLook(look: Look): string {
  const preset = looks.find((item) => sameLook(item.look, look));
  if (preset) return `${preset.name} look`;
  return "Custom look";
}

export const describeMode = (profile: Profile) =>
  profile.mode.enabled ? `${profile.mode.width} × ${profile.mode.height}, ${profile.mode.hz} Hz` : "Keeps your resolution";

export function readableOn(hex: string): string {
  const [r, g, b] = [1, 3, 5].map((start) => parseInt(hex.slice(start, start + 2), 16) / 255);
  return 0.2126 * r + 0.7152 * g + 0.0722 * b > 0.45 ? "#111111" : "#ffffff";
}
