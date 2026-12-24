import { EyeOff, FolderOpen, Play, Plus, RefreshCw, Search, SlidersHorizontal } from "lucide-react";
import { motion } from "motion/react";
import { useState } from "react";
import { useApp } from "../app-state";
import { describeLook, describeMode } from "../color";
import { Select } from "../components/controls";
import { GameIcon, PageHeader } from "../components/shell";

export function LibraryPage() {
  const { state, loaded, run, edit, go, selectedGame, selectGame, createProfile } = useApp();
  const [query, setQuery] = useState("");
  const [scanning, setScanning] = useState(false);
  const games = state.games.filter((game) => game.name.toLowerCase().includes(query.trim().toLowerCase()));
  const game = state.games.find((item) => item.id === selectedGame) ?? state.games[0];
  const own = game && state.profiles.find((profile) => profile.id === state.assignments[game.id]);
  const profile = own ?? loaded;

  const scan = async () => { setScanning(true); await run("games.scan", {}, "Library is up to date"); setScanning(false); };
  const customize = async () => {
    if (!game) return;
    if (own) edit(own.id); else await createProfile(game.name, loaded.id, game.id);
    go("display");
  };

  return (
    <>
      <PageHeader title="Library" detail="Every game found on this PC. Pick one to give it its own look." />
      <div className="columns">
        <section className="panel library">
          <div className="panel-bar">
            <label className="search"><Search size={15} /><input placeholder={`Search ${state.games.length} games`} aria-label="Search games" value={query} onChange={(event) => setQuery(event.target.value)} /></label>
            <button type="button" className="button" disabled={scanning} onClick={() => void scan()}><RefreshCw size={15} className={scanning ? "spin" : ""} />Rescan</button>
            <button type="button" className="button" onClick={() => void run("games.add")}><Plus size={15} />Add game</button>
          </div>
          <div className="covers">
            {games.map((item, index) => (
              <motion.button key={item.id} type="button" className="cover" aria-pressed={item.id === game?.id} title={item.name} onClick={() => selectGame(item.id)} onDoubleClick={() => void run("games.launch", { gameId: item.id })}
                initial={{ opacity: 0, y: 8 }} animate={{ opacity: 1, y: 0 }} transition={{ duration: 0.2, delay: Math.min(index, 10) * 0.018, ease: [0.2, 0, 0, 1] }}>
                {item.hasCover ? <img src={`https://art.gamut/cover/${encodeURIComponent(item.id)}`} alt="" loading="lazy" decoding="async" draggable={false} /> : <span className="cover-blank"><GameIcon game={item} size={56} /></span>}
                <span className="cover-name">{item.running && <i className="live-dot" />}{item.name}</span>
                <span className="cover-config">{state.profiles.find((entry) => entry.id === state.assignments[item.id])?.name ?? `Uses ${loaded.name}`}</span>
              </motion.button>
            ))}
            {games.length === 0 && <p className="empty">{query ? `No game matches “${query}”.` : "No games found yet. Use Add game and pick the game's .exe."}</p>}
          </div>
        </section>
        {game && (
          <section className="panel game" key={game.id}>
            <div className="game-art">{game.hasHero ? <img src={`https://art.gamut/hero/${encodeURIComponent(game.id)}`} alt="" draggable={false} /> : <GameIcon game={game} size={72} />}</div>
            <div className="game-name"><h2>{game.name}</h2><span>{game.running ? "Running now" : game.source}</span></div>
            <div className="game-actions">
              <button type="button" className="button primary" disabled={game.running} onClick={() => void run("games.launch", { gameId: game.id }, `Starting ${game.name}`)}><Play size={15} />{game.running ? "Running" : "Play"}</button>
              <button type="button" className="button" onClick={() => void customize()}><SlidersHorizontal size={15} />{own ? "Edit look" : "Make its own config"}</button>
            </div>
            <hr />
            <div className="field"><span>Config</span>
              <Select label="Config for this game" width={190} value={own?.id ?? ""} options={[{ value: "", label: `Loaded (${loaded.name})` }, ...state.profiles.map((item) => ({ value: item.id, label: item.name }))]} onChange={(profileId) => void run("profile.assign", { gameId: game.id, profileId: profileId || null })} />
            </div>
            <dl className="facts">
              <div><dt>Color</dt><dd>{describeLook(profile.look)}</dd></div>
              <div><dt>Resolution</dt><dd>{describeMode(profile)}</dd></div>
              <div><dt>Crosshair</dt><dd>{profile.crosshair.enabled ? "On" : "Off"}</dd></div>
            </dl>
            <div className="game-foot">
              <button type="button" className="text-button" onClick={() => void run("games.folder", { gameId: game.id })}><FolderOpen size={14} />Open folder</button>
              <button type="button" className="text-button" onClick={() => void run("games.hide", { gameId: game.id }, `${game.name} hidden. Bring it back in Settings.`)}><EyeOff size={14} />Hide</button>
            </div>
          </section>
        )}
      </div>
    </>
  );
}
