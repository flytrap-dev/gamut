import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { call, listen } from "./host";
import type { AppState, Display, PageId, Profile, Settings, Update } from "./types";

export type Toast = { id: number; text: string; bad: boolean };
type Actions = {
  state: AppState;
  display: Display;
  page: PageId;
  go(page: PageId): void;
  editing: Profile;
  loaded: Profile;
  edit(id: string): void;
  selectedGame: string | null;
  selectGame(id: string): void;
  change(profile: Profile): void;
  run(method: string, params?: object, done?: string): Promise<boolean>;
  createProfile(name: string, from: string, gameId?: string): Promise<string | null>;
  importProfile(): Promise<void>;
  saveSettings(patch: Partial<Settings>): void;
  toast(text: string, bad?: boolean): void;
  toasts: Toast[];
  trial: boolean;
  tryMode(mode: { width: number; height: number; hz: number; fit: string }): Promise<void>;
  endTrial(keep: boolean): Promise<void>;
};

const Context = createContext<Actions | null>(null);

export function useApp(): Actions {
  const value = useContext(Context);
  if (!value) throw new Error("useApp needs AppProvider");
  return value;
}

export function AppProvider({ children, loading }: { children: ReactNode; loading: ReactNode }) {
  const [state, setState] = useState<AppState | null>(null);
  const [page, go] = useState<PageId>("display");
  const [editingId, edit] = useState("global");
  const [selectedGame, selectGame] = useState<string | null>(null);
  const [toasts, setToasts] = useState<Toast[]>([]);
  const [trial, setTrial] = useState(false);
  const unsaved = useRef(new Map<string, Profile>());
  const sending = useRef(false);
  const toastId = useRef(0);

  const toast = useCallback((text: string, bad = false) => {
    const id = ++toastId.current;
    setToasts((list) => [...list.slice(-2), { id, text, bad }]);
    setTimeout(() => setToasts((list) => list.filter((item) => item.id !== id)), bad ? 6000 : 2600);
  }, []);

  const receive = useCallback((next: AppState) => {
    setState({ ...next, profiles: next.profiles.map((profile) => unsaved.current.get(profile.id) ?? profile) });
  }, []);

  useEffect(() => {
    const stops = [listen<AppState>("state", receive), listen<string>("notice", (text) => toast(text, true)),
      listen<PageId>("open", go), listen<Update>("update", (update) => setState((current) => current && { ...current, update }))];
    call<AppState>("state").then((first) => {
      receive(first);
      edit(first.resumeProfile ?? first.settings.loadedProfile);
      go(first.resumePage ?? first.settings.startPage);
    }).catch((error: Error) => toast(error.message, true));
    return () => stops.forEach((stop) => stop());
  }, [receive, toast]);

  const editing = state?.profiles.find((profile) => profile.id === editingId) ?? state?.profiles[0];
  const ready = state !== null;

  useEffect(() => {
    if (ready) void call("editing", { page, profileId: editing?.id });
  }, [ready, page, editing?.id]);

  const flush = useCallback(async () => {
    if (sending.current) return;
    sending.current = true;
    while (unsaved.current.size > 0) {
      const [id, profile] = unsaved.current.entries().next().value!;
      try {
        const limited = await call<boolean>("profile.save", { profile });
        setState((current) => (current && current.limited !== limited ? { ...current, limited } : current));
      } catch (error) {
        toast((error as Error).message, true);
      }
      if (unsaved.current.get(id) === profile) unsaved.current.delete(id);
    }
    sending.current = false;
  }, [toast]);

  const change = useCallback((profile: Profile) => {
    unsaved.current.set(profile.id, profile);
    setState((current) => current && { ...current, profiles: current.profiles.map((item) => (item.id === profile.id ? profile : item)) });
    void flush();
  }, [flush]);

  const run = useCallback(async (method: string, params: object = {}, done?: string) => {
    try {
      const next = await call<AppState | null>(method, params);
      if (next && typeof next === "object" && "profiles" in next) receive(next);
      if (done) toast(done);
      return true;
    } catch (error) {
      toast((error as Error).message, true);
      return false;
    }
  }, [receive, toast]);

  const createProfile = useCallback(async (name: string, from: string, gameId?: string) => {
    try {
      const made = await call<{ id: string; state: AppState }>("profile.create", { name, from, gameId });
      receive(made.state);
      edit(made.id);
      return made.id;
    } catch (error) {
      toast((error as Error).message, true);
      return null;
    }
  }, [receive, toast]);

  const importProfile = useCallback(async () => {
    try {
      const made = await call<{ id: string; state: AppState } | null>("profile.import");
      if (!made) return;
      receive(made.state);
      edit(made.id);
      toast("Config imported");
    } catch (error) {
      toast((error as Error).message, true);
    }
  }, [receive, toast]);

  const saveSettings = useCallback((patch: Partial<Settings>) => {
    setState((current) => {
      if (!current) return current;
      const settings = { ...current.settings, ...patch };
      call<AppState>("settings.save", { settings }).then(receive).catch((error: Error) => {
        toast(error.message, true);
        void call<AppState>("state").then(receive);
      });
      return { ...current, settings };
    });
  }, [receive, toast]);

  const tryMode = useCallback(async (mode: { width: number; height: number; hz: number; fit: string }) => {
    if (await run("mode.try", { mode: { ...mode, enabled: true } })) setTrial(true);
  }, [run]);

  const endTrial = useCallback(async (keep: boolean) => {
    setTrial(false);
    await run(keep ? "mode.keep" : "mode.revert", {}, keep ? "Resolution kept" : "Back to your previous resolution");
  }, [run]);

  const value = useMemo(() => {
    if (!state || !editing) return null;
    const display = state.displays.find((item) => item.device === state.target) ?? state.displays[0];
    if (!display) return null;
    const loaded = state.profiles.find((profile) => profile.id === state.settings.loadedProfile) ?? state.profiles[0];
    return {
      state, loaded, display, page, go, editing, edit, selectedGame, selectGame, change, run, createProfile, importProfile,
      saveSettings, toast, toasts, trial, tryMode, endTrial,
    };
  }, [state, page, editing, selectedGame, toasts, trial, change, run, createProfile, importProfile, saveSettings, toast, tryMode, endTrial]);

  return value ? <Context.Provider value={value}>{children}</Context.Provider> : <>{loading}</>;
}
