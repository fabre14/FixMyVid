"use client";

import { FormEvent, useEffect, useMemo, useState } from "react";

const ENGINE_URL = "http://127.0.0.1:34873";
const TOKEN_KEY = "fixmyvid.local-engine-token";

type EngineHealth = { product: string; version: string; loopbackOnly: boolean; mediaLeavesThisComputer: boolean; ffprobeReady: boolean };
type PairingStatus = { pairingRequired: boolean; pairedClients: number };
type PairingResponse = { clientToken: string; clientName: string };
type FolderResponse = { folders: string[] };
type Profile = { id: string; brand: string; family: string; name: string };
type ProfileResponse = { profiles: Profile[] };
type MediaItem = { filePath: string; relativePath: string; fileName: string; sizeGB: number; extension: string; container: string; durationSeconds: number | null; videoCodec: string; resolution: string; audioCodecs: string; subtitleCodecs: string; status: string; reasons: string[] | string; action: string; process: string; selectedConversionType: string };
type AnalysisResult = { profileId: string; profileName: string; items: MediaItem[] | MediaItem };
type EngineJob = { id: string; status: string; error?: string; result?: AnalysisResult };

async function engineFetch<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${ENGINE_URL}${path}`, {
    ...init,
    headers: { ...(init?.body ? { "Content-Type": "application/json" } : {}), ...(init?.headers ?? {}) },
  });
  if (!response.ok) {
    const detail = await response.json().catch(() => null) as { error?: string } | null;
    throw new Error(detail?.error ?? `Local engine returned ${response.status}.`);
  }
  return response.json() as Promise<T>;
}

const wait = (milliseconds: number) => new Promise((resolve) => window.setTimeout(resolve, milliseconds));
const asArray = <T,>(value: T | T[] | undefined): T[] => value === undefined ? [] : Array.isArray(value) ? value : [value];
const reasonsFor = (item: MediaItem) => asArray(item.reasons);
const categoryFor = (item: MediaItem) => item.status === "OK" ? "compatible" : item.status === "ERROR" ? "error" : "attention";
const statusLabel = (item: MediaItem) => categoryFor(item) === "compatible" ? "Compatible" : categoryFor(item) === "error" ? "Error" : "Needs attention";
const durationLabel = (seconds: number | null) => {
  if (!seconds || seconds < 1) return "—";
  const total = Math.round(seconds); const hours = Math.floor(total / 3600); const minutes = Math.floor((total % 3600) / 60);
  return hours ? `${hours}h ${minutes}m` : `${minutes}m`;
};

export default function Home() {
  const [health, setHealth] = useState<EngineHealth | null>(null);
  const [pairing, setPairing] = useState<PairingStatus | null>(null);
  const [code, setCode] = useState("");
  const [token, setToken] = useState<string | null>(null);
  const [folders, setFolders] = useState<string[]>([]);
  const [profiles, setProfiles] = useState<Profile[]>([]);
  const [selectedFolder, setSelectedFolder] = useState("");
  const [selectedProfile, setSelectedProfile] = useState("samsung_tizen_qled");
  const [includeSubfolders, setIncludeSubfolders] = useState(true);
  const [items, setItems] = useState<MediaItem[]>([]);
  const [selectedItem, setSelectedItem] = useState<MediaItem | null>(null);
  const [filter, setFilter] = useState<"all" | "compatible" | "attention" | "error">("all");
  const [message, setMessage] = useState("Looking for your local engine…");
  const [jobState, setJobState] = useState<"idle" | "running" | "failed">("idle");
  const [isBusy, setIsBusy] = useState(false);

  useEffect(() => {
    const savedToken = window.localStorage.getItem(TOKEN_KEY);
    if (savedToken) setToken(savedToken);
    void connect(savedToken);
  }, []);

  async function connect(existingToken?: string | null) {
    try {
      const [nextHealth, nextPairing] = await Promise.all([engineFetch<EngineHealth>("/health"), engineFetch<PairingStatus>("/v1/pairing/status")]);
      setHealth(nextHealth); setPairing(nextPairing);
      setMessage(nextHealth.ffprobeReady ? "Local engine found." : "Local engine found, but FFprobe still needs to be configured.");
      if (existingToken) await loadWorkspace(existingToken);
    } catch {
      setHealth(null); setPairing(null); setMessage("Local engine not found. Open Fix My Vid Local, then try again.");
    }
  }

  async function loadWorkspace(clientToken: string) {
    try {
      const headers = { "X-FixMyVid-Engine-Token": clientToken };
      const [folderData, profileData] = await Promise.all([
        engineFetch<FolderResponse>("/v1/folder-grants", { headers }),
        engineFetch<ProfileResponse>("/v1/profiles", { headers }),
      ]);
      setFolders(folderData.folders); setProfiles(profileData.profiles);
      setSelectedFolder((current) => current || folderData.folders[0] || "");
      setSelectedProfile((current) => profileData.profiles.some((profile) => profile.id === current) ? current : profileData.profiles[0]?.id || "");
    } catch {
      window.localStorage.removeItem(TOKEN_KEY); setToken(null); setFolders([]); setProfiles([]); setMessage("The local session has ended. Pair this browser again.");
    }
  }

  async function pair(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (code.length !== 6) return;
    setIsBusy(true);
    try {
      const response = await engineFetch<PairingResponse>("/v1/pairing/exchange", { method: "POST", body: JSON.stringify({ code, clientName: "Fix My Vid web" }) });
      window.localStorage.setItem(TOKEN_KEY, response.clientToken); setToken(response.clientToken); setCode("");
      await loadWorkspace(response.clientToken); setMessage("Browser paired locally. Your media remains on this computer.");
    } catch (error) { setMessage(error instanceof Error ? error.message : "Pairing failed. Check the code and try again."); }
    finally { setIsBusy(false); }
  }

  async function runAnalysis() {
    if (!token || !selectedFolder || !selectedProfile) return;
    setIsBusy(true); setJobState("running"); setMessage("Scanning your selected library locally with FFprobe…"); setItems([]); setSelectedItem(null);
    try {
      const headers = { "X-FixMyVid-Engine-Token": token };
      const accepted = await engineFetch<{ jobId: string }>("/v1/analyze", { method: "POST", headers, body: JSON.stringify({ folder: selectedFolder, profileId: selectedProfile, includeSubfolders }) });
      for (let attempt = 0; attempt < 900; attempt++) {
        await wait(700);
        const job = await engineFetch<EngineJob>(`/v1/jobs/${accepted.jobId}`, { headers });
        if (job.status === "completed") {
          const analyzedItems = asArray(job.result?.items);
          setItems(analyzedItems); setSelectedItem(analyzedItems[0] ?? null); setJobState("idle"); setMessage(`Analysis complete. ${analyzedItems.length} media file${analyzedItems.length === 1 ? "" : "s"} inspected locally.`); return;
        }
        if (job.status === "failed") throw new Error(job.error || "Local analysis failed.");
      }
      throw new Error("The analysis is taking longer than expected. The local engine is still safe to keep open.");
    } catch (error) { setJobState("failed"); setMessage(error instanceof Error ? error.message : "Analysis failed."); }
    finally { setIsBusy(false); }
  }

  const visibleItems = useMemo(() => filter === "all" ? items : items.filter((item) => categoryFor(item) === filter), [items, filter]);
  const stats = useMemo(() => ({ all: items.length, compatible: items.filter((item) => categoryFor(item) === "compatible").length, attention: items.filter((item) => categoryFor(item) === "attention").length, error: items.filter((item) => categoryFor(item) === "error").length }), [items]);
  const isPaired = Boolean(token); const engineAvailable = Boolean(health);

  return <main className="shell">
    <nav className="topbar"><div className="brand"><span className="brand-mark">▶</span><span>FIX MY VID</span><small>LOCAL WEB</small></div><div className={`status-pill ${engineAvailable ? "online" : "offline"}`}><i />{engineAvailable ? "Local engine online" : "Engine unavailable"}</div></nav>
    {!isPaired ? <PairingView engineAvailable={engineAvailable} code={code} isBusy={isBusy} message={message} onCode={(value) => setCode(value.replace(/\D/g, "").slice(0, 6))} onPair={pair} onCheck={() => void connect(token)} /> :
      <Workspace health={health} folders={folders} profiles={profiles} selectedFolder={selectedFolder} selectedProfile={selectedProfile} includeSubfolders={includeSubfolders} items={visibleItems} selectedItem={selectedItem} filter={filter} stats={stats} message={message} jobState={jobState} isBusy={isBusy} onFolder={setSelectedFolder} onProfile={setSelectedProfile} onIncludeSubfolders={setIncludeSubfolders} onFilter={setFilter} onAnalyze={() => void runAnalysis()} onSelect={setSelectedItem} onRefresh={() => { if (token) void loadWorkspace(token); }} />}
  </main>;
}

function PairingView({ engineAvailable, code, isBusy, message, onCode, onPair, onCheck }: { engineAvailable: boolean; code: string; isBusy: boolean; message: string; onCode: (value: string) => void; onPair: (event: FormEvent<HTMLFormElement>) => void; onCheck: () => void }) {
  return <><section className="hero"><div className="eyebrow">LOCAL-FIRST MEDIA TOOLS</div><h1>Your videos stay exactly where they are.</h1><p>Connect this browser to Fix My Vid Local to inspect and prepare your media library without uploading a single video.</p></section><section className="flow" aria-label="Local engine pairing"><article className={`step ${engineAvailable ? "complete" : "active"}`}><div className="step-number">{engineAvailable ? "✓" : "1"}</div><div><span className="step-label">STEP 01</span><h2>Open Fix My Vid Local</h2><p>{message}</p></div><button className="subtle-button" onClick={onCheck} disabled={isBusy}>Check connection</button></article><article className={`step ${engineAvailable ? "active" : "disabled"}`}><div className="step-number">2</div><div className="step-content"><span className="step-label">STEP 02</span><h2>Pair this browser</h2><p>Enter the one-time code shown by the local launcher. You will not need it again while that launcher stays open.</p><form className="pair-form" onSubmit={onPair}><input aria-label="Six digit pairing code" inputMode="numeric" autoComplete="one-time-code" maxLength={6} placeholder="000000" value={code} disabled={!engineAvailable || isBusy} onChange={(event) => onCode(event.target.value)} /><button className="primary-button" type="submit" disabled={!engineAvailable || code.length !== 6 || isBusy}>{isBusy ? "Pairing…" : "Pair browser"}</button></form></div></article></section><PrivacyCard /></>;
}

function Workspace(props: { health: EngineHealth | null; folders: string[]; profiles: Profile[]; selectedFolder: string; selectedProfile: string; includeSubfolders: boolean; items: MediaItem[]; selectedItem: MediaItem | null; filter: "all" | "compatible" | "attention" | "error"; stats: Record<"all" | "compatible" | "attention" | "error", number>; message: string; jobState: "idle" | "running" | "failed"; isBusy: boolean; onFolder: (value: string) => void; onProfile: (value: string) => void; onIncludeSubfolders: (value: boolean) => void; onFilter: (value: "all" | "compatible" | "attention" | "error") => void; onAnalyze: () => void; onSelect: (item: MediaItem) => void; onRefresh: () => void }) {
  const ready = Boolean(props.selectedFolder && props.selectedProfile && props.health?.ffprobeReady);
  return <><section className="workspace-heading"><div><div className="eyebrow">LOCAL ANALYSIS WORKSPACE</div><h1>Understand your library at a glance.</h1><p>{props.message}</p></div><button className="subtle-button" onClick={props.onRefresh} disabled={props.isBusy}>Refresh libraries</button></section><section className="control-panel"><label>Granted library<select value={props.selectedFolder} onChange={(event) => props.onFolder(event.target.value)} disabled={!props.folders.length}><option value="">{props.folders.length ? "Choose a library" : "No granted folders"}</option>{props.folders.map((folder) => <option key={folder} value={folder}>{folder}</option>)}</select></label><label>Playback profile<select value={props.selectedProfile} onChange={(event) => props.onProfile(event.target.value)} disabled={!props.profiles.length}>{props.profiles.map((profile) => <option key={profile.id} value={profile.id}>{profile.name}</option>)}</select></label><label className="check-label"><input type="checkbox" checked={props.includeSubfolders} onChange={(event) => props.onIncludeSubfolders(event.target.checked)} />Include subfolders</label><button className="primary-button analyze-button" onClick={props.onAnalyze} disabled={!ready || props.isBusy}>{props.jobState === "running" ? "Analysing locally…" : "Analyse library"}</button>{!props.health?.ffprobeReady && <div className="inline-warning">FFprobe is required before analysis can start.</div>}</section><section className="stat-grid">{(["all", "compatible", "attention", "error"] as const).map((key) => <button key={key} className={`stat ${key} ${props.filter === key ? "selected" : ""}`} onClick={() => props.onFilter(key)}><span>{key === "all" ? "FILES" : key === "attention" ? "NEEDS ATTENTION" : key.toUpperCase()}</span><strong>{props.stats[key]}</strong></button>)}</section><section className="results-layout"><div className="results-card"><div className="section-title"><div><span className="step-label">COMPATIBILITY RESULTS</span><h2>{props.items.length ? `${props.items.length} visible file${props.items.length === 1 ? "" : "s"}` : "No analysis results yet"}</h2></div>{props.jobState === "running" && <div className="scan-indicator"><i />Scanning</div>}</div>{props.items.length ? <div className="result-table" role="table"><div className="result-row header" role="row"><span>File</span><span>Video</span><span>Audio / subtitles</span><span>Status</span></div>{props.items.map((item) => <button key={item.filePath} className={`result-row ${props.selectedItem?.filePath === item.filePath ? "active" : ""}`} onClick={() => props.onSelect(item)}><span className="file-cell"><strong>{item.relativePath || item.fileName}</strong><small>{item.resolution || "Unknown resolution"} · {durationLabel(item.durationSeconds)} · {item.sizeGB ? `${item.sizeGB} GB` : "—"}</small></span><span>{item.videoCodec || "Unknown"}</span><span>{[item.audioCodecs, item.subtitleCodecs].filter(Boolean).join(" · ") || "—"}</span><span><b className={`status-tag ${categoryFor(item)}`}>{statusLabel(item)}</b></span></button>)}</div> : <div className="empty-results">{props.jobState === "running" ? "The local engine is reading your media metadata. This may take a moment for large libraries." : "Choose a granted library and run an analysis. Nothing is uploaded or modified."}</div>}</div><DetailPanel item={props.selectedItem} /></section><PrivacyCard /></>;
}

function DetailPanel({ item }: { item: MediaItem | null }) { if (!item) return <aside className="detail-card empty-detail"><span className="step-label">SELECTED FILE</span><h2>Pick a result</h2><p>Select any row to inspect codecs, compatibility notes and the recommended action.</p></aside>; const reasons = reasonsFor(item); return <aside className="detail-card"><span className="step-label">SELECTED FILE</span><h2>{item.fileName}</h2><div className="detail-status"><b className={`status-tag ${categoryFor(item)}`}>{statusLabel(item)}</b><span>{item.status}</span></div><dl><div><dt>Container</dt><dd>{item.container || item.extension || "—"}</dd></div><div><dt>Video</dt><dd>{item.videoCodec || "—"} {item.resolution ? `· ${item.resolution}` : ""}</dd></div><div><dt>Audio</dt><dd>{item.audioCodecs || "—"}</dd></div><div><dt>Subtitles</dt><dd>{item.subtitleCodecs || "None"}</dd></div></dl><h3>Recommended action</h3><p className="action-copy">{item.action || "No action recommended."}</p>{reasons.length > 0 && <><h3>Review notes</h3><ul className="reason-list">{reasons.map((reason) => <li key={reason}>{reason}</li>)}</ul></>}</aside>; }
function PrivacyCard() { return <aside className="privacy-card"><span className="shield">✦</span><div><strong>Local by design</strong><p>Analysis runs on your PC. The web interface receives only the data that your local engine permits for this session.</p></div><div className="privacy-points"><span>127.0.0.1 only</span><span>No video uploads</span><span>Read-only analysis</span></div></aside>; }
