export type Look = {
  saturation: number; brightness: number; contrast: number; gamma: number; shadows: number;
  temperature: number; hue: number; red: number; green: number; blue: number;
};
export type Fit = "stretch" | "center" | "default";
export type ScreenMode = { enabled: boolean; width: number; height: number; hz: number; fit: Fit };
export type CrosshairStyle = "cross" | "t" | "dot" | "circle";
export type Crosshair = {
  enabled: boolean; style: CrosshairStyle; size: number; gap: number; thickness: number;
  dot: boolean; outline: boolean; color: string; opacity: number;
};
export type Profile = { id: string; name: string; look: Look; mode: ScreenMode; crosshair: Crosshair };
export type ModeSize = { width: number; height: number; rates: number[] };
export type Display = {
  device: string; label: string; name: string; primary: boolean; width: number; height: number; hz: number;
  nativeWidth: number; nativeHeight: number; hdr: boolean; hdrSupported: boolean; nvidia: boolean; modes: ModeSize[]; custom: [number, number][];
};
export type Game = {
  id: string; name: string; source: string; folder: string; exe: string; hasCover: boolean; hasHero: boolean; running: boolean;
};
export type PageId = "display" | "library" | "resolution" | "monitor" | "optimizer" | "crosshair" | "profiles" | "customize" | "settings";
export type Settings = {
  display: string | null; loadedProfile: string; autoSwitch: boolean; boostPower: boolean; quietApps: boolean; checkUpdates: boolean; closeToTray: boolean;
  motion: "full" | "reduced" | "system"; accent: string; startPage: PageId; lookHotkey: string; crosshairHotkey: string;
};
export type Update = {
  phase: "idle" | "checking" | "current" | "available" | "downloading" | "installing" | "failed";
  version: string | null; notes: string | null; share: number; error: string | null;
};
export type AppState = {
  update: Update;
  version: string; displays: Display[]; target: string; windowDisplay: string; games: Game[]; profiles: Profile[];
  assignments: Record<string, string>; settings: Settings; hiddenCount: number; resumePage: PageId | null; resumeProfile: string | null; autostart: boolean; activeProfile: string;
  foreground: string | null; lookPaused: boolean; crosshairForced: boolean; limited: boolean; nvidia: boolean; gpu: string; cpu: string;
};
export type Sample = {
  cpu: number; ram: number; ramUsedGb: number; ramTotalGb: number; gpu: number | null; vram: number | null;
  vramUsedGb: number | null; vramTotalGb: number | null; gpuTemp: number | null; gpuWatts: number | null; gpuClock: number | null;
};
export type Tweak = { id: string; on: boolean; needsAdmin: boolean; needsRestart: boolean; pendingRestart: boolean };
export type Driver = {
  filtering: "default" | "quality" | "performance"; anisotropic: number; lowLatency: "default" | "on" | "ultra";
  vsync: "default" | "on" | "off"; maxPower: boolean; fpsCap: number;
};
export type Hardware = { brightness: { value: number; max: number } | null; contrast: { value: number; max: number } | null };
