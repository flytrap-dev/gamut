import { Check, Copy, Download, Plus, Trash2, Upload, X } from "lucide-react";
import { motion } from "motion/react";
import { useEffect, useState } from "react";
import { useApp } from "../app-state";
import { describeLook, describeMode } from "../color";
import { Select, spring } from "../components/controls";
import { GameIcon, PageHeader } from "../components/shell";

export function ProfilesPage() {
  const { state, loaded, saveSettings, toast, editing, edit, change, run, go, createProfile, importProfile } = useApp();
  const [confirming, setConfirming] = useState(false);
  const [name, setName] = useState(editing.name);
  const isGlobal = editing.id === "global";
  const assigned = state.games.filter((game) => state.assignments[game.id] === editing.id);
  const free = state.games.filter((game) => state.assignments[game.id] !== editing.id);
  const isLoaded = loaded.id === editing.id;
  const countFor = (id: string) => state.games.filter((game) => (state.assignments[game.id] ?? loaded.id) === id).length;
  const load = () => { saveSettings({ loadedProfile: editing.id }); toast(`${editing.name} is loaded`); };

  useEffect(() => { setConfirming(false); setName(editing.name); }, [editing.id, editing.name]);

  const rename = () => { const next = name.trim(); if (next && next !== editing.name) change({ ...editing, name: next }); else setName(editing.name); };
  const remove = async () => {
    if (!confirming) { setConfirming(true); return; }
    if (await run("profile.delete", { id: editing.id }, `${editing.name} deleted`)) edit("global");
  };

  return (
    <>
      <PageHeader title="Profiles" detail="One config for everything, or one for each game. Gamut switches by itself." />
      <div className="columns columns-list">
        <section className="panel scroll">
          <div className="panel-title"><h2>Configs</h2>
            <div className="title-actions">
              <button type="button" className="button small" onClick={() => void importProfile()}><Upload size={14} />Import</button>
              <button type="button" className="button small" onClick={() => void createProfile(`Config ${state.profiles.length}`, "global")}><Plus size={14} />New</button>
            </div>
          </div>
          <div className="config-list">
            {state.profiles.map((profile) => (
              <button key={profile.id} type="button" className="config" aria-pressed={profile.id === editing.id} onClick={() => edit(profile.id)}>
                {profile.id === editing.id && <motion.span className="config-active" layoutId="config" layoutDependency={editing.id} transition={spring} />}
                <span className="config-text"><b>{profile.name}</b><span>{profile.id === loaded.id ? `Loaded · ${describeLook(profile.look)}` : describeLook(profile.look)}</span></span>
                <span className="config-count">{countFor(profile.id)} {countFor(profile.id) === 1 ? "game" : "games"}</span>
              </button>
            ))}
          </div>
        </section>
        <section className="panel scroll">
          <div className="name-row">
            {isGlobal ? <h2 className="config-name">Global</h2>
              : <input className="config-name" aria-label="Config name" value={name} maxLength={40} onChange={(event) => setName(event.target.value)} onBlur={rename} onKeyDown={(event) => { if (event.key === "Enter") event.currentTarget.blur(); }} />}
            {isLoaded ? <span className="in-use"><Check size={14} />Loaded</span> : <button type="button" className="button primary" onClick={load}>Load this config</button>}
          </div>
          <div className="config-parts">
            <button type="button" className="part" onClick={() => go("display")}><span>Color</span><b>{describeLook(editing.look)}</b></button>
            <button type="button" className="part" onClick={() => go("resolution")}><span>Resolution</span><b>{describeMode(editing)}</b></button>
            <button type="button" className="part" onClick={() => go("crosshair")}><span>Crosshair</span><b>{editing.crosshair.enabled ? "On" : "Off"}</b></button>
          </div>
          <hr />
          <div className="panel-title"><h2>Games using this</h2>
            {free.length > 0 && <Select label="Add a game" width={180} value={"" as string} options={[{ value: "", label: "Add a game" }, ...free.map((game) => ({ value: game.id, label: game.name }))]} onChange={(gameId) => { if (gameId) void run("profile.assign", { gameId, profileId: editing.id }); }} />}
          </div>
          {isLoaded && <p className="muted loaded-note">Your desktop uses this, and so does every game without its own config. It comes back when your PC starts.</p>}
          {assigned.length === 0 ? !isLoaded && <p className="muted">No games yet. Add one and this config turns on when that game is in front.</p>
            : <div className="chips">{assigned.map((game) => (
              <span key={game.id} className="chip"><GameIcon game={game} size={20} />{game.name}
                <button type="button" aria-label={`Remove ${game.name}`} onClick={() => void run("profile.assign", { gameId: game.id, profileId: null })}><X size={14} /></button></span>))}</div>}
          <div className="panel-end">
            {!isGlobal && <button type="button" className={confirming ? "button danger" : "button"} onClick={() => void remove()} onBlur={() => setConfirming(false)}><Trash2 size={15} />{confirming ? "Delete for good?" : "Delete"}</button>}
            <button type="button" className="button" onClick={() => void run("profile.export", { id: editing.id })}><Download size={15} />Export</button>
            <button type="button" className="button" onClick={() => void createProfile(`${editing.name} copy`, editing.id)}><Copy size={15} />Duplicate</button>
          </div>
        </section>
      </div>
    </>
  );
}
