"use client";

import { FormEvent, useCallback, useEffect, useMemo, useRef, useState, useTransition } from "react";

const ENGINE_URL = typeof window !== "undefined" && window.location.pathname.startsWith("/app")
  ? window.location.origin
  : "http://127.0.0.1:34873";
const TOKEN_KEY = "fixmyvid.local-engine-token";
const PREFERENCE_KEY = "fixmyvid.workspace-preferences";

type EngineHealth = { product: string; version: string; loopbackOnly: boolean; mediaLeavesThisComputer: boolean; ffprobeReady: boolean; ffmpegReady: boolean };
type PairingResponse = { clientToken: string; clientName: string };
type FolderResponse = { folders: string[] };
type Profile = { id: string; brand: string; family: string; name: string };
type ProfileResponse = { profiles: Profile[] };
type MediaItem = { filePath: string; relativePath: string; fileName: string; sizeGB: number; extension: string; container: string; durationSeconds: number | null; videoCodec: string; videoProfile?: string; pixelFormat?: string; hdr10?: boolean; dolbyVision?: boolean; resolution: string; audioCodecs: string; subtitleCodecs: string; status: string; reasons: string[] | string; action: string; process: string; selectedConversionType: string };
type AnalysisResult = { profileId: string; profileName: string; items: MediaItem[] | MediaItem };
type ConversionPlan = { relativePath: string; outputPath: string; command: string };
type ConversionPreview = { plans: ConversionPlan[] | ConversionPlan };
type ConversionProgress = { index: number; total: number; path?: string; filePercent: number };
type ConversionResult = { converted: number; items: string[] | string };
type RecoveryItem = { sourcePath: string; outputPath: string; confidence: string; explanation: string; warning?: string };
type RecoveryResult = { recovered: number; items: RecoveryItem[] | RecoveryItem };
type EngineJob = { id: string; operation: string; status: string; startedAt?: string; completedAt?: string; error?: string; result?: AnalysisResult | ConversionResult; progress?: ConversionProgress };
type JobListResponse = { jobs: EngineJob[] | EngineJob };
type TaskNotice = { kind: "success" | "error" | "cancelled"; title: string; body: string };
type ResourceMode = "low" | "balanced" | "fast";
type ConversionType = "RECOMMENDED" | "AUDIO" | "SUBS" | "AUDIO_SUBS" | "VIDEO" | "VIDEO_NO_SUBS" | "REMUX_CONTAINER";
type TrackOption = { type: "video" | "audio" | "subtitle"; position: number; label: string };
type TrackInspectResponse = { items: TrackOption[] | TrackOption };
type LanguageProfileSettings = { audioLanguages: string[]; keepOtherAudio: boolean; keepBestAudio: boolean; removeAllSubtitles: boolean; keepAllSubtitles: boolean; subtitleLanguages: string[]; keepOtherSubtitles: boolean; convertAudio: boolean };
type SubtitleMatch = { filePath: string; relativePath: string; srtPath?: string; status: string; episodeKey?: string };
type SubtitleBatchPreview = { matches: SubtitleMatch[] | SubtitleMatch };
type RenameEntry = { sourcePath: string; sourceName: string; targetPath?: string; targetName?: string; status: string };
type RenamePreview = { entries: RenameEntry[] | RenameEntry };
type SeriesResult = { id: string; name: string; year?: string; country?: string; provider?: string };
type SeriesSearch = { shows: SeriesResult[] | SeriesResult };
type LocalSettings = { ffmpegPath: string; ffprobePath: string; ffmpegDetected: string; ffprobeDetected: string; hasOpenSubtitlesApiKey: boolean; postConversionValidation: boolean };
type OpenSubtitle = { fileId: number; language: string; release: string; fileName: string; hashMatch: boolean; rating: number; downloads: number; forced: boolean; hearingImpaired: boolean; matchMode: string };
type OpenSubtitleSearch = { results: OpenSubtitle[] | OpenSubtitle };
type WorkspaceView = "library" | "convert" | "media" | "subtitles" | "rename" | "settings";

async function engineFetch<T>(path: string, init?: RequestInit): Promise<T> {
  const usesFormData = typeof FormData !== "undefined" && init?.body instanceof FormData;
  const response = await fetch(`${ENGINE_URL}${path}`, {
    ...init,
    headers: { ...(init?.body && !usesFormData ? { "Content-Type": "application/json" } : {}), ...(init?.headers ?? {}) },
  });
  if (!response.ok) {
    const detail = await response.json().catch(() => null) as { error?: string } | null;
    throw new Error(detail?.error ?? `Local engine returned ${response.status}.`);
  }
  return response.json() as Promise<T>;
}

const wait = (milliseconds: number) => new Promise((resolve) => window.setTimeout(resolve, milliseconds));
const readPreferences = (): Record<string, unknown> => { try { return JSON.parse(window.localStorage.getItem(PREFERENCE_KEY) || "{}"); } catch { return {}; } };
const asArray = <T,>(value: T | T[] | undefined): T[] => value === undefined ? [] : Array.isArray(value) ? value : [value];
const reasonsFor = (item: MediaItem) => asArray(item.reasons);
const categoryFor = (item: MediaItem) => item.status === "OK" ? "compatible" : item.status === "ERROR" ? "error" : "attention";
const statusLabel = (item: MediaItem) => categoryFor(item) === "compatible" ? "Compatible" : categoryFor(item) === "error" ? "Error" : "Needs attention";
const canAutoConvert = (item: MediaItem) => Boolean(item.selectedConversionType && item.selectedConversionType !== "NONE");
const conversionChoices: Array<{ value: ConversionType; label: string; detail: string }> = [
  { value: "RECOMMENDED", label: "Use the recommended action for each file", detail: "Fix My Vid uses the issue detected for each selected file." },
  { value: "AUDIO", label: "Convert audio to AC-3 640k 5.1", detail: "Copies video and converts the retained audio." },
  { value: "SUBS", label: "Remove all subtitles", detail: "Copies video and audio; removes subtitle tracks." },
  { value: "AUDIO_SUBS", label: "Convert audio to AC-3 + remove subtitles", detail: "Copies video; converts audio and removes subtitles." },
  { value: "VIDEO", label: "Re-encode video to H.264", detail: "Slowest option. Re-encodes video for broad compatibility." },
  { value: "VIDEO_NO_SUBS", label: "Re-encode video to H.264 + remove subtitles", detail: "Re-encodes video and removes subtitle tracks." },
  { value: "REMUX_CONTAINER", label: "Remux container", detail: "Fast stream copy into a compatible container; no re-encode." },
];
const durationLabel = (seconds: number | null) => {
  if (!seconds || seconds < 1) return "—";
  const total = Math.round(seconds); const hours = Math.floor(total / 3600); const minutes = Math.floor((total % 3600) / 60);
  return hours ? `${hours}h ${minutes}m` : `${minutes}m`;
};
const elapsedLabel = (seconds: number) => seconds < 60 ? `${Math.max(0, Math.round(seconds))} sec` : `${Math.floor(seconds / 60)}m ${Math.round(seconds % 60)}s`;
const progressFraction = (job: EngineJob | null) => {
  const progress = job?.progress;
  if (!progress || progress.total <= 0) return null;
  return Math.min(.999, Math.max(0, ((progress.index - 1) + progress.filePercent / 100) / progress.total));
};
const taskTiming = (job: EngineJob | null) => {
  if (!job?.startedAt) return { elapsed: 0, eta: null as number | null };
  const elapsed = Math.max(0, (Date.now() - new Date(job.startedAt).getTime()) / 1000);
  const fraction = progressFraction(job);
  return { elapsed, eta: fraction && fraction > .015 ? Math.max(0, elapsed * (1 - fraction) / fraction) : null };
};
function playCompletionTone() {
  try {
    const Audio = window.AudioContext || (window as typeof window & { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
    if (!Audio) return;
    const context = new Audio(); const oscillator = context.createOscillator(); const gain = context.createGain();
    oscillator.frequency.value = 660; gain.gain.setValueAtTime(.025, context.currentTime); gain.gain.exponentialRampToValueAtTime(.001, context.currentTime + .22);
    oscillator.connect(gain); gain.connect(context.destination); oscillator.start(); oscillator.stop(context.currentTime + .22);
  } catch { /* Browser audio is optional and must never interrupt a local job. */ }
}

export default function Home() {
  const [health, setHealth] = useState<EngineHealth | null>(null);
  const [code, setCode] = useState("");
  const [token, setToken] = useState<string | null>(() => typeof window === "undefined" ? null : window.localStorage.getItem(TOKEN_KEY));
  const [folders, setFolders] = useState<string[]>([]);
  const [profiles, setProfiles] = useState<Profile[]>([]);
  const [selectedFolder, setSelectedFolder] = useState<string>(() => typeof window === "undefined" ? "" : String(readPreferences().folder || ""));
  const [selectedProfile, setSelectedProfile] = useState<string>(() => typeof window === "undefined" ? "samsung_tizen_qled" : String(readPreferences().profile || "samsung_tizen_qled"));
  const [includeSubfolders, setIncludeSubfolders] = useState<boolean>(() => typeof window === "undefined" ? true : readPreferences().includeSubfolders !== false);
  const [resourceMode, setResourceMode] = useState<ResourceMode>(() => { const value = typeof window === "undefined" ? "balanced" : readPreferences().resourceMode; return value === "low" || value === "fast" ? value : "balanced"; });
  const [items, setItems] = useState<MediaItem[]>([]);
  const [selectedItem, setSelectedItem] = useState<MediaItem | null>(null);
  const [filter, setFilter] = useState<"all" | "compatible" | "attention" | "error">("all");
  const [message, setMessage] = useState("Looking for your local engine…");
  const [jobState, setJobState] = useState<"idle" | "running" | "failed">("idle");
  const [isBusy, setIsBusy] = useState(false);
  const [selectedFiles, setSelectedFiles] = useState<MediaItem[]>([]);
  const [conversionType, setConversionType] = useState<ConversionType>("RECOMMENDED");
  const [conversionPreview, setConversionPreview] = useState<ConversionPlan[] | null>(null);
  const [conversionJob, setConversionJob] = useState<EngineJob | null>(null);
  const [conversionMessage, setConversionMessage] = useState("");
  const [trackOptions, setTrackOptions] = useState<TrackOption[] | null>(null);
  const [advancedMessage, setAdvancedMessage] = useState("");
  const [recoveryMessage, setRecoveryMessage] = useState("");
  const [subtitleBatch, setSubtitleBatch] = useState<{ uploadId: string; matches: SubtitleMatch[] } | null>(null);
  const [renamePreview, setRenamePreview] = useState<RenameEntry[] | null>(null);
  const [renameMessage, setRenameMessage] = useState("");
  const [seriesResults, setSeriesResults] = useState<SeriesResult[]>([]);
  const [selectedTvmazeShow, setSelectedTvmazeShow] = useState<SeriesResult | null>(null);
  const [settings, setSettings] = useState<LocalSettings | null>(null);
  const [settingsMessage, setSettingsMessage] = useState("");
  const [openSubtitleResults, setOpenSubtitleResults] = useState<OpenSubtitle[]>([]);
  const [openSubtitleMessage, setOpenSubtitleMessage] = useState("");
  const [activeJob, setActiveJob] = useState<EngineJob | null>(null);
  const [activeTask, setActiveTask] = useState("");
  const [taskNotice, setTaskNotice] = useState<TaskNotice | null>(null);
  const [recentJobs, setRecentJobs] = useState<EngineJob[]>([]);
  const [lastOutputFolder, setLastOutputFolder] = useState("");
  const [, startTransition] = useTransition();
  const lastAutomaticAnalysis = useRef("");
  const conversionQueue = useMemo(() => conversionType === "RECOMMENDED" ? selectedFiles.filter(canAutoConvert) : selectedFiles, [selectedFiles, conversionType]);
  const advancedQueue = selectedFiles;
  const recoveryQueue = selectedFiles;

  const publishTaskNotice = useCallback((kind: TaskNotice["kind"], title: string, body: string) => {
    setTaskNotice({ kind, title, body });
    const browserAllowed = window.localStorage.getItem("fixmyvid.browser-notifications") === "true";
    const soundAllowed = window.localStorage.getItem("fixmyvid.completion-sound") === "true";
    if (browserAllowed && "Notification" in window && Notification.permission === "granted") new Notification(title, { body });
    if (soundAllowed) playCompletionTone();
  }, []);

  const updateActiveJob = useCallback((job: EngineJob, task: string) => {
    startTransition(() => { setActiveJob(job); setActiveTask(task); });
  }, [startTransition]);

  useEffect(() => { window.localStorage.setItem(PREFERENCE_KEY, JSON.stringify({ folder: selectedFolder, profile: selectedProfile, includeSubfolders, resourceMode })); }, [selectedFolder, selectedProfile, includeSubfolders, resourceMode]);

  const refreshRecentJobs = useCallback(async (clientToken: string) => {
    try { const response = await engineFetch<JobListResponse>("/v1/jobs", { headers: { "X-FixMyVid-Engine-Token": clientToken } }); setRecentJobs(asArray(response.jobs)); } catch { /* The activity strip remains available if the engine is stopping. */ }
  }, []);

  useEffect(() => {
    if (!token) return;
    const initialTimer = window.setTimeout(() => void refreshRecentJobs(token), 0);
    const timer = window.setInterval(() => void refreshRecentJobs(token), 3000);
    return () => {
      window.clearTimeout(initialTimer);
      window.clearInterval(timer);
    };
  }, [token, refreshRecentJobs]);

  const visibleRecentJobs = token ? recentJobs : [];

  const loadSettings = useCallback(async (clientToken: string) => {
    try { const result = await engineFetch<LocalSettings>("/v1/settings", { headers: { "X-FixMyVid-Engine-Token": clientToken } }); setSettings(result); }
    catch (error) { setSettingsMessage(error instanceof Error ? error.message : "Could not read local settings."); }
  }, []);

  const loadWorkspace = useCallback(async (clientToken: string, includeSettings = true) => {
    try {
      const headers = { "X-FixMyVid-Engine-Token": clientToken };
      const [folderData, profileData] = await Promise.all([
        engineFetch<FolderResponse>("/v1/folder-grants", { headers }),
        engineFetch<ProfileResponse>("/v1/profiles", { headers }),
      ]);
      setFolders(folderData.folders); setProfiles(profileData.profiles);
      setSelectedFolder((current) => folderData.folders.includes(current) ? current : folderData.folders[0] || "");
      setSelectedProfile((current) => profileData.profiles.some((profile) => profile.id === current) ? current : profileData.profiles[0]?.id || "");
      if (includeSettings) void loadSettings(clientToken);
    } catch {
      window.localStorage.removeItem(TOKEN_KEY); setToken(null); setFolders([]); setProfiles([]); setMessage("The local session has ended. Pair this browser again.");
    }
  }, [loadSettings]);

  const connect = useCallback(async (existingToken?: string | null) => {
    try {
      const nextHealth = await engineFetch<EngineHealth>("/health");
      setHealth(nextHealth);
      setMessage(nextHealth.ffprobeReady ? "Local engine found." : "Local engine found, but FFprobe still needs to be configured.");
      if (existingToken) await loadWorkspace(existingToken);
    } catch {
      setHealth(null); setMessage("Local engine not found. Open Fix My Vid Local, then try again.");
    }
  }, [loadWorkspace]);

  useEffect(() => {
    const connectionTimer = window.setTimeout(() => { void connect(token); }, 0);
    return () => window.clearTimeout(connectionTimer);
  }, [connect, token]);

  useEffect(() => {
    if (!token) return;
    const grantTimer = window.setInterval(() => void loadWorkspace(token, false), 5000);
    return () => window.clearInterval(grantTimer);
  }, [token, loadWorkspace]);

  async function saveSettings(next: { ffmpegPath: string; ffprobePath: string; postConversionValidation: boolean; openSubtitlesApiKey: string; clearOpenSubtitlesApiKey: boolean }) {
    if (!token) return; setIsBusy(true); setSettingsMessage("Saving encrypted local settings…");
    try { const result = await engineFetch<LocalSettings>("/v1/settings", { method: "PUT", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify(next) }); setSettings(result); await connect(token); setSettingsMessage("Local settings saved. FFmpeg and FFprobe are ready to use in this session."); }
    catch (error) { setSettingsMessage(error instanceof Error ? error.message : "Could not save settings."); }
    finally { setIsBusy(false); }
  }

  async function searchOpenSubtitles(item: MediaItem, language: string) {
    if (!token || !selectedFolder) return; setIsBusy(true); setOpenSubtitleMessage("Searching OpenSubtitles from your local engine…");
    try { const result = await engineFetch<OpenSubtitleSearch>("/v1/opensubtitles/search", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ folder: selectedFolder, filePath: item.filePath, language }) }); setOpenSubtitleResults(asArray(result.results)); setOpenSubtitleMessage("Choose a subtitle candidate to download next to the video."); }
    catch (error) { setOpenSubtitleMessage(error instanceof Error ? error.message : "OpenSubtitles search failed."); }
    finally { setIsBusy(false); }
  }

  async function downloadOpenSubtitle(item: MediaItem, subtitle: OpenSubtitle) {
    if (!token || !selectedFolder) return; setIsBusy(true); setOpenSubtitleMessage("Downloading the selected SRT locally…");
    try { const result = await engineFetch<{ outputPath: string }>("/v1/opensubtitles/download", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ folder: selectedFolder, filePath: item.filePath, fileId: subtitle.fileId, language: subtitle.language, forced: subtitle.forced, hearingImpaired: subtitle.hearingImpaired }) }); setOpenSubtitleMessage(`Saved locally: ${result.outputPath}`); }
    catch (error) { setOpenSubtitleMessage(error instanceof Error ? error.message : "OpenSubtitles download failed."); }
    finally { setIsBusy(false); }
  }

  async function pair(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (code.length !== 6) return;
    setIsBusy(true);
    try {
      const response = await engineFetch<PairingResponse>("/v1/pairing/exchange", { method: "POST", body: JSON.stringify({ code, clientName: "Fix My Vid web" }) });
      window.localStorage.setItem(TOKEN_KEY, response.clientToken); setToken(response.clientToken); setCode("");
      setMessage("Browser paired locally. Your media remains on this computer.");
    } catch (error) { setMessage(error instanceof Error ? error.message : "Pairing failed. Check the code and try again."); }
    finally { setIsBusy(false); }
  }

  const runAnalysis = useCallback(async () => {
    if (!token || !selectedFolder || !selectedProfile) return;
    setIsBusy(true); setJobState("running"); setMessage("Scanning your selected library locally with FFprobe…"); setItems([]); setSelectedItem(null); setActiveTask("Analysing library"); setActiveJob({ id: "", operation: "analysis", status: "running", startedAt: new Date().toISOString() });
    try {
      const headers = { "X-FixMyVid-Engine-Token": token };
      const accepted = await engineFetch<{ jobId: string }>("/v1/analyze", { method: "POST", headers, body: JSON.stringify({ folder: selectedFolder, profileId: selectedProfile, includeSubfolders }) });
      for (let attempt = 0; attempt < 900; attempt++) {
        await wait(1000);
        const job = await engineFetch<EngineJob>(`/v1/jobs/${accepted.jobId}`, { headers });
        updateActiveJob(job, "Analysing library");
        if (job.status === "completed") {
          const result = job.result as AnalysisResult | undefined;
          const analyzedItems = asArray(result?.items);
          setItems(analyzedItems); setSelectedItem(analyzedItems[0] ?? null); setSelectedFiles([]); setTrackOptions(null); setSubtitleBatch(null); setRenamePreview(null); setSeriesResults([]); setSelectedTvmazeShow(null); setJobState("idle");
          setMessage(analyzedItems.length
            ? `Analysis complete. ${analyzedItems.length} media file${analyzedItems.length === 1 ? "" : "s"} inspected locally.`
            : `No supported video files were found in ${selectedFolder}. Check that this is the folder containing your videos and that Include subfolders is enabled.`);
          publishTaskNotice("success", "Library analysis complete", `${analyzedItems.length} media file${analyzedItems.length === 1 ? "" : "s"} inspected locally.`); return;
        }
        if (job.status === "cancelled") { setJobState("idle"); setMessage("Library analysis cancelled. Existing results were kept unchanged."); publishTaskNotice("cancelled", "Library analysis cancelled", "No files were changed."); return; }
        if (job.status === "failed") throw new Error(job.error || "Local analysis failed.");
      }
      throw new Error("The analysis is taking longer than expected. The local engine is still safe to keep open.");
    } catch (error) { const detail = error instanceof Error ? error.message : "Analysis failed."; setJobState("failed"); setMessage(detail); publishTaskNotice("error", "Library analysis failed", detail); }
    finally { setIsBusy(false); }
  }, [token, selectedFolder, selectedProfile, includeSubfolders, updateActiveJob, publishTaskNotice]);

  useEffect(() => {
    if (!token || !selectedFolder || !selectedProfile || !health?.ffprobeReady || !profiles.length || isBusy) return;
    const key = `${selectedFolder}|${selectedProfile}|${includeSubfolders}`;
    if (lastAutomaticAnalysis.current === key) return;
    lastAutomaticAnalysis.current = key;
    void runAnalysis();
  }, [token, selectedFolder, selectedProfile, includeSubfolders, health?.ffprobeReady, profiles.length, isBusy, runAnalysis]);

  function replaceWorkSelection(next: MediaItem[]) {
    const unique = next.filter((item, index, source) => source.findIndex((candidate) => candidate.filePath === item.filePath) === index);
    setSelectedFiles(unique);
    setTrackOptions(null); setSubtitleBatch(null); setRenamePreview(null); setSeriesResults([]); setSelectedTvmazeShow(null);
  }

  function toggleWorkSelection(item: MediaItem) {
    const exists = selectedFiles.some((queued) => queued.filePath === item.filePath);
    replaceWorkSelection(exists ? selectedFiles.filter((queued) => queued.filePath !== item.filePath) : [...selectedFiles, item]);
  }

  function clearWorkSelection() { replaceWorkSelection([]); }

  function setVisibleSelection(visible: MediaItem[], select: boolean) {
    const visiblePaths = new Set(visible.map((item) => item.filePath));
    replaceWorkSelection(select
      ? [...selectedFiles.filter((item) => !visiblePaths.has(item.filePath)), ...visible]
      : selectedFiles.filter((item) => !visiblePaths.has(item.filePath)));
  }

  async function previewConversions() {
    if (!token || !selectedFolder || !selectedProfile || conversionQueue.length === 0) return;
    setIsBusy(true); setConversionMessage("Building a local conversion preview…");
    try {
      const response = await engineFetch<ConversionPreview>("/v1/conversion-preview", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ folder: selectedFolder, filePaths: conversionQueue.map((item) => item.filePath), profileId: selectedProfile, conversionType: conversionType === "RECOMMENDED" ? null : conversionType, resourceMode }) });
      const plans = asArray(response.plans); setConversionPreview(plans); setConversionMessage(`${plans.length} safe conversion plan${plans.length === 1 ? "" : "s"} ready for review.`);
    } catch (error) { setConversionMessage(error instanceof Error ? error.message : "Could not build the conversion preview."); }
    finally { setIsBusy(false); }
  }

  async function startConversions() {
    if (!token || !selectedFolder || !selectedProfile || conversionQueue.length === 0) return;
    if (!window.confirm(`Convert ${conversionQueue.length} file${conversionQueue.length === 1 ? "" : "s"} locally? Original files will remain unchanged and new _fixed outputs will be created.`)) return;
    setIsBusy(true); setConversionPreview(null); setConversionMessage("Starting the local conversion queue…"); setActiveTask("Converting locally"); setActiveJob({ id: "", operation: "conversion", status: "running", startedAt: new Date().toISOString() });
    try {
      const headers = { "X-FixMyVid-Engine-Token": token };
      const accepted = await engineFetch<{ jobId: string }>("/v1/conversions", { method: "POST", headers, body: JSON.stringify({ folder: selectedFolder, filePaths: conversionQueue.map((item) => item.filePath), profileId: selectedProfile, conversionType: conversionType === "RECOMMENDED" ? null : conversionType, resourceMode }) });
      for (let attempt = 0; attempt < 7200; attempt++) {
        await wait(1000);
        const job = await engineFetch<EngineJob>(`/v1/jobs/${accepted.jobId}`, { headers });
        startTransition(() => { setConversionJob(job); setActiveJob(job); setActiveTask("Converting locally"); });
        if (job.status === "completed") { const result = job.result as ConversionResult | undefined; const count = result?.converted ?? conversionQueue.length; clearWorkSelection(); setLastOutputFolder(selectedFolder); const detail = `Conversion complete. ${count} new _fixed file${count === 1 ? "" : "s"} created; originals were not changed.`; setConversionMessage(detail); publishTaskNotice("success", "Conversion complete", detail); return; }
        if (job.status === "cancelled") { const detail = "Conversion cancelled. Completed _fixed files were kept; originals remain unchanged."; setConversionMessage(detail); publishTaskNotice("cancelled", "Conversion cancelled", detail); return; }
        if (job.status === "failed") throw new Error(job.error || "Local conversion failed.");
      }
      throw new Error("The conversion is still running locally. Keep the launcher open and check back shortly.");
    } catch (error) { const detail = error instanceof Error ? error.message : "Conversion failed."; setConversionMessage(detail); publishTaskNotice("error", "Conversion failed", detail); }
    finally { setIsBusy(false); }
  }

  async function cancelConversion() {
    if (!token || !conversionJob?.id) return;
    try { await engineFetch(`/v1/jobs/${conversionJob.id}`, { method: "DELETE", headers: { "X-FixMyVid-Engine-Token": token } }); setConversionMessage("Cancellation requested. The engine will safely stop the queue."); }
    catch (error) { setConversionMessage(error instanceof Error ? error.message : "Could not request cancellation."); }
  }

  async function cancelJob(job: EngineJob) {
    if (!token || !job.id) return;
    try { await engineFetch(`/v1/jobs/${job.id}`, { method: "DELETE", headers: { "X-FixMyVid-Engine-Token": token } }); publishTaskNotice("cancelled", "Cancellation requested", "The local engine will stop this task safely at the next safe point."); void refreshRecentJobs(token); }
    catch (error) { publishTaskNotice("error", "Could not cancel task", error instanceof Error ? error.message : "The local engine did not accept the cancellation request."); }
  }

  async function openOutputFolder() {
    if (!token || !lastOutputFolder) return;
    try { await engineFetch("/v1/open-folder", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ folder: lastOutputFolder }) }); }
    catch (error) { publishTaskNotice("error", "Could not open output folder", error instanceof Error ? error.message : "Explorer could not be started."); }
  }

  async function recoverIncompleteDownloads() {
    if (!token || !selectedFolder || recoveryQueue.length === 0) return;
    const count = recoveryQueue.length;
    const confirmation = `Recover ${count} file${count === 1 ? "" : "s"} into new _recovered.mkv output${count === 1 ? "" : "s"}? The original file is never modified. Pause or finish every download first: if a source changes, its temporary output will be discarded.`;
    if (!window.confirm(confirmation)) return;
    setIsBusy(true); setRecoveryMessage("Checking source stability and starting a local salvage remux…"); setActiveTask("Recovering incomplete media"); setActiveJob({ id: "", operation: "recover-incomplete", status: "running", startedAt: new Date().toISOString() });
    try {
      const headers = { "X-FixMyVid-Engine-Token": token };
      const accepted = await engineFetch<{ jobId: string }>("/v1/recovery", { method: "POST", headers, body: JSON.stringify({ folder: selectedFolder, filePaths: recoveryQueue.map((item) => item.filePath) }) });
      for (let attempt = 0; attempt < 7200; attempt++) {
        await wait(1000);
        const job = await engineFetch<EngineJob>(`/v1/jobs/${accepted.jobId}`, { headers });
        updateActiveJob(job, "Recovering incomplete media");
        if (job.status === "completed") {
          const result = job.result as RecoveryResult | undefined; const recovered = result?.recovered ?? count; const warnings = asArray(result?.items).map((item) => item.warning).filter(Boolean);
          const detail = `${recovered} recovered cop${recovered === 1 ? "y was" : "ies were"} created next to the originals.${warnings.length ? " The damaged final segment may be unavailable; inspect playback before replacing anything." : " Each output passed a readable-stream validation."}`;
          clearWorkSelection(); setLastOutputFolder(selectedFolder); setRecoveryMessage(detail); publishTaskNotice("success", "Recovery complete", detail); return;
        }
        if (job.status === "cancelled") { const detail = "Recovery was cancelled. Temporary files were removed and originals remain unchanged."; setRecoveryMessage(detail); publishTaskNotice("cancelled", "Recovery cancelled", detail); return; }
        if (job.status === "failed") throw new Error(job.error || "The local recovery failed.");
      }
      throw new Error("Recovery is still running locally. Keep Fix My Vid Local open and check the Job centre.");
    } catch (error) { const detail = error instanceof Error ? error.message : "The local recovery failed."; setRecoveryMessage(detail); publishTaskNotice("error", "Recovery failed", detail); }
    finally { setIsBusy(false); }
  }

  async function inspectTracks() {
    if (!token || !selectedFolder || !selectedProfile || advancedQueue.length === 0) return;
    setIsBusy(true); setAdvancedMessage("Inspecting the reference file's streams locally…");
    try {
      const response = await engineFetch<TrackInspectResponse>("/v1/tracks/inspect", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), profileId: selectedProfile }) });
      setTrackOptions(asArray(response.items)); setAdvancedMessage("Choose the tracks to keep. The same positions will be validated across the selected files.");
    } catch (error) { setAdvancedMessage(error instanceof Error ? error.message : "Could not inspect media tracks."); }
    finally { setIsBusy(false); }
  }

  async function runAdvancedJob(path: string, payload: object, confirmation: string) {
    if (!token || !window.confirm(confirmation)) return;
    setIsBusy(true); setAdvancedMessage("Starting the local advanced action…"); setActiveTask("Running media action"); setActiveJob({ id: "", operation: "advanced", status: "running", startedAt: new Date().toISOString() });
    try {
      const headers = { "X-FixMyVid-Engine-Token": token };
      const accepted = await engineFetch<{ jobId: string }>(path, { method: "POST", headers, body: JSON.stringify(payload) });
      for (let attempt = 0; attempt < 7200; attempt++) {
        await wait(1000);
        const job = await engineFetch<EngineJob>(`/v1/jobs/${accepted.jobId}`, { headers });
        updateActiveJob(job, "Running media action");
        if (job.status === "completed") { const result = job.result as ConversionResult | undefined; const completed = result?.converted ?? (job.result as { completed?: number } | undefined)?.completed ?? advancedQueue.length; clearWorkSelection(); const detail = `Advanced action complete. ${completed} new _fixed output${completed === 1 ? "" : "s"} created; originals remain unchanged.`; setAdvancedMessage(detail); publishTaskNotice("success", "Media action complete", detail); return; }
        if (job.status === "cancelled") { const detail = "The local action was cancelled. Original files remain unchanged."; setAdvancedMessage(detail); publishTaskNotice("cancelled", "Media action cancelled", detail); return; }
        if (job.status === "failed") throw new Error(job.error || "The local advanced action failed.");
      }
      throw new Error("The local action is still running. Keep Fix My Vid Local open and check back shortly.");
    } catch (error) { const detail = error instanceof Error ? error.message : "The local advanced action failed."; setAdvancedMessage(detail); publishTaskNotice("error", "Media action failed", detail); }
    finally { setIsBusy(false); }
  }

  function applyTracks(videoPositions: number[], audioPositions: number[], subtitlePositions: number[], convertAudio: boolean, convertVideo: boolean) {
    if (!selectedFolder || !selectedProfile || videoPositions.length === 0) return;
    void runAdvancedJob("/v1/tracks/apply", { folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), profileId: selectedProfile, videoPositions, audioPositions, subtitlePositions, convertAudio, convertVideo }, `Apply this track selection to ${advancedQueue.length} file${advancedQueue.length === 1 ? "" : "s"}? Each output will be created as a new _fixed file.`);
  }

  function applyLanguageProfile(settings: LanguageProfileSettings) {
    if (!selectedFolder || !selectedProfile || advancedQueue.length === 0) return;
    void runAdvancedJob("/v1/language-profile", { folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), profileId: selectedProfile, ...settings }, `Apply this audio and subtitle profile to ${advancedQueue.length} file${advancedQueue.length === 1 ? "" : "s"}? Each output will be created as a new _fixed file.`);
  }

  async function uploadSrt(file: File) {
    if (!token) throw new Error("The local browser session has ended.");
    const form = new FormData(); form.append("subtitle", file, file.name);
    return engineFetch<{ uploadId: string }>("/v1/subtitles/upload", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: form });
  }

  async function embedSingleSrt(file: File, language: string, replaceAllSubtitles: boolean) {
    if (!selectedFolder || !selectedProfile || advancedQueue.length === 0) return;
    setIsBusy(true); setAdvancedMessage("Sending the selected SRT to your local engine…");
    try { const upload = await uploadSrt(file); await runAdvancedJob("/v1/subtitles/embed", { folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), profileId: selectedProfile, uploadId: upload.uploadId, language, replaceAllSubtitles }, `Embed ${file.name} into ${advancedQueue.length} selected file${advancedQueue.length === 1 ? "" : "s"}? New _fixed files will be created.`); }
    catch (error) { setAdvancedMessage(error instanceof Error ? error.message : "Could not prepare the SRT upload."); }
    finally { setIsBusy(false); }
  }

  async function previewBatchSrt(files: File[]) {
    if (!token || !selectedFolder || !selectedProfile || advancedQueue.length === 0) return;
    setIsBusy(true); setAdvancedMessage("Uploading SRT names to the local engine and matching episodes…");
    try {
      const form = new FormData(); files.forEach((file) => form.append("subtitles", file, file.name));
      const upload = await engineFetch<{ uploadId: string }>("/v1/subtitles/batch-upload", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: form });
      const preview = await engineFetch<SubtitleBatchPreview>("/v1/subtitles/batch-preview", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), profileId: selectedProfile, uploadId: upload.uploadId }) });
      const matches = asArray(preview.matches); setSubtitleBatch({ uploadId: upload.uploadId, matches }); setAdvancedMessage(`${matches.filter((match) => match.srtPath).length} safe SRT match${matches.filter((match) => match.srtPath).length === 1 ? "" : "es"} ready for review.`);
    } catch (error) { setAdvancedMessage(error instanceof Error ? error.message : "Could not match the SRT batch."); }
    finally { setIsBusy(false); }
  }

  function embedBatchSrt(language: string, replaceAllSubtitles: boolean) {
    if (!selectedFolder || !selectedProfile || !subtitleBatch) return;
    void runAdvancedJob("/v1/subtitles/batch-embed", { folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), profileId: selectedProfile, uploadId: subtitleBatch.uploadId, language, replaceAllSubtitles }, `Embed the ${subtitleBatch.matches.filter((match) => match.srtPath).length} safe SRT matches? New _fixed files will be created and unmatched episodes will be skipped.`);
  }

  function extractSubtitles(positions: number[], convertToSrt: boolean) {
    if (!selectedFolder || !selectedProfile || positions.length === 0) return;
    void runAdvancedJob("/v1/subtitles/extract", { folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), profileId: selectedProfile, subtitlePositions: positions, convertToSrt }, `Extract the selected subtitle track${positions.length === 1 ? "" : "s"} from ${advancedQueue.length} file${advancedQueue.length === 1 ? "" : "s"}? Subtitle files will be created next to the videos.`);
  }

  async function previewManualRename(seriesName: string, renameFormat: string) {
    if (!token || !selectedFolder || advancedQueue.length === 0) return;
    setIsBusy(true); setRenameMessage("Building a collision-safe local rename preview…");
    try { const response = await engineFetch<RenamePreview>("/v1/rename/manual-preview", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), seriesName, renameFormat }) }); const entries = asArray(response.entries); setRenamePreview(entries); setRenameMessage(`${entries.filter((entry) => entry.status === "Ready").length} safe rename${entries.length === 1 ? "" : "s"} ready for review.`); }
    catch (error) { setRenameMessage(error instanceof Error ? error.message : "Could not build the rename preview."); }
    finally { setIsBusy(false); }
  }

  async function applyManualRename(seriesName: string, renameFormat: string) {
    if (!token || !selectedFolder || !window.confirm("Apply the reviewed local rename plan? Matching subtitle and metadata sidecars will be renamed safely too.")) return;
    setIsBusy(true); setRenameMessage("Applying the local rename plan…"); setActiveTask("Renaming episodes"); setActiveJob({ id: "", operation: "rename", status: "running", startedAt: new Date().toISOString() });
    try { const headers = { "X-FixMyVid-Engine-Token": token }; const accepted = await engineFetch<{ jobId: string }>("/v1/rename/manual-apply", { method: "POST", headers, body: JSON.stringify({ folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), seriesName, renameFormat }) }); for (let i = 0; i < 7200; i++) { await wait(1000); const job = await engineFetch<EngineJob>(`/v1/jobs/${accepted.jobId}`, { headers }); updateActiveJob(job, "Renaming episodes"); if (job.status === "completed") { const detail = "Rename complete. Refresh the library to see the new names."; setRenameMessage(detail); setRenamePreview(null); publishTaskNotice("success", "Rename complete", detail); return; } if (job.status === "cancelled") { const detail = "Rename cancelled. No further files were changed."; setRenameMessage(detail); publishTaskNotice("cancelled", "Rename cancelled", detail); return; } if (job.status === "failed") throw new Error(job.error || "Rename failed."); } throw new Error("Rename is still running locally."); }
    catch (error) { const detail = error instanceof Error ? error.message : "Rename failed."; setRenameMessage(detail); publishTaskNotice("error", "Rename failed", detail); }
    finally { setIsBusy(false); }
  }

  async function searchTvmaze(seriesName: string) {
    if (!token) return; setIsBusy(true); setRenameMessage("Searching TVmaze…");
    try { const result = await engineFetch<SeriesSearch>("/v1/rename/series-search", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ provider: "TVmaze", seriesName }) }); const shows = asArray(result.shows); setSeriesResults(shows); setSelectedTvmazeShow(null); setRenamePreview(null); setRenameMessage(shows.length ? "Choose the matching TVmaze result, then preview its episode titles before applying anything." : "TVmaze did not find a close match. You can still use Manual rename with the titles already present in your files."); }
    catch (error) { setRenameMessage(error instanceof Error ? error.message : "TVmaze search failed."); }
    finally { setIsBusy(false); }
  }

  async function previewTvmazeRename(seriesName: string, showId: string) {
    if (!token || !selectedFolder || advancedQueue.length === 0) { setRenameMessage("Select one or more episode files in Library before previewing a TVmaze match."); return; } setIsBusy(true); setRenameMessage("Loading TVmaze episode titles and checking rename collisions…");
    try { const result = await engineFetch<RenamePreview>("/v1/rename/online-preview", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), seriesName, provider: "TVmaze", providerShowId: showId }) }); const entries = asArray(result.entries); setRenamePreview(entries); setSelectedTvmazeShow({ id: showId, name: seriesName }); setRenameMessage(`${entries.filter((entry) => entry.status === "Ready").length} safe TVmaze rename${entries.length === 1 ? "" : "s"} ready for review.`); }
    catch (error) { setRenameMessage(error instanceof Error ? error.message : "Could not build the TVmaze rename preview."); }
    finally { setIsBusy(false); }
  }

  async function applyTvmazeRename() {
    if (!token || !selectedFolder || !selectedTvmazeShow || !window.confirm("Apply the reviewed TVmaze rename plan? Matching subtitle and metadata sidecars will be renamed safely too.")) return;
    setIsBusy(true); setRenameMessage("Applying the TVmaze rename plan locally…"); setActiveTask("Renaming episodes"); setActiveJob({ id: "", operation: "rename", status: "running", startedAt: new Date().toISOString() });
    try { const headers = { "X-FixMyVid-Engine-Token": token }; const accepted = await engineFetch<{ jobId: string }>("/v1/rename/online-apply", { method: "POST", headers, body: JSON.stringify({ folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), seriesName: selectedTvmazeShow.name, provider: "TVmaze", providerShowId: selectedTvmazeShow.id }) }); for (let i = 0; i < 7200; i++) { await wait(1000); const job = await engineFetch<EngineJob>(`/v1/jobs/${accepted.jobId}`, { headers }); updateActiveJob(job, "Renaming episodes"); if (job.status === "completed") { const detail = "TVmaze rename complete. Refresh the library to see the new names."; setRenameMessage(detail); setRenamePreview(null); publishTaskNotice("success", "Rename complete", detail); return; } if (job.status === "cancelled") { const detail = "Rename cancelled. No further files were changed."; setRenameMessage(detail); publishTaskNotice("cancelled", "Rename cancelled", detail); return; } if (job.status === "failed") throw new Error(job.error || "TVmaze rename failed."); } throw new Error("TVmaze rename is still running locally."); }
    catch (error) { const detail = error instanceof Error ? error.message : "TVmaze rename failed."; setRenameMessage(detail); publishTaskNotice("error", "Rename failed", detail); }
    finally { setIsBusy(false); }
  }

  const visibleItems = useMemo(() => filter === "all" ? items : items.filter((item) => categoryFor(item) === filter), [items, filter]);
  const stats = useMemo(() => ({ all: items.length, compatible: items.filter((item) => categoryFor(item) === "compatible").length, attention: items.filter((item) => categoryFor(item) === "attention").length, error: items.filter((item) => categoryFor(item) === "error").length }), [items]);
  const isPaired = Boolean(token); const engineAvailable = Boolean(health);

  return <main className="shell">
    <nav className="topbar"><div className="brand"><span className="brand-mark">▶</span><span>FIX MY VID</span><small>LOCAL WEB · v0.1.6</small></div><div className={`status-pill ${engineAvailable ? "online" : "offline"}`}><i />{engineAvailable ? "Local engine online" : "Engine unavailable"}</div></nav>
    {isPaired && <TaskActivity job={activeJob} task={activeTask} notice={taskNotice} onDismiss={() => setTaskNotice(null)} />}
    {isPaired && <JobCentre jobs={visibleRecentJobs} onCancel={cancelJob} />}
    {!isPaired ? <PairingView engineAvailable={engineAvailable} code={code} isBusy={isBusy} message={message} onCode={(value) => setCode(value.replace(/\D/g, "").slice(0, 6))} onPair={pair} onCheck={() => void connect(token)} /> :
      <Workspace
        health={health} folders={folders} profiles={profiles} selectedFolder={selectedFolder} selectedProfile={selectedProfile}
        includeSubfolders={includeSubfolders} resourceMode={resourceMode} lastOutputFolder={lastOutputFolder}
        items={visibleItems} selectedItem={selectedItem} filter={filter} stats={stats} message={message} jobState={jobState} isBusy={isBusy}
        conversionQueue={conversionQueue} conversionType={conversionType} selectedCount={selectedFiles.length} conversionJob={conversionJob} conversionMessage={conversionMessage}
        advancedQueue={advancedQueue} trackOptions={trackOptions} advancedMessage={advancedMessage} recoveryQueue={recoveryQueue} recoveryMessage={recoveryMessage}
        subtitleBatch={subtitleBatch} renamePreview={renamePreview} renameMessage={renameMessage} seriesResults={seriesResults} hasTvmazePreview={Boolean(selectedTvmazeShow)}
        settings={settings} settingsMessage={settingsMessage} openSubtitleResults={openSubtitleResults} openSubtitleMessage={openSubtitleMessage}
        onSearchOpenSubtitles={searchOpenSubtitles} onDownloadOpenSubtitle={downloadOpenSubtitle} onSaveSettings={saveSettings}
        onFolder={setSelectedFolder} onProfile={setSelectedProfile} onIncludeSubfolders={setIncludeSubfolders} onResourceMode={setResourceMode} onConversionType={setConversionType}
        onOpenOutputFolder={() => void openOutputFolder()} onFilter={setFilter} onAnalyze={() => void runAnalysis()} onSelect={setSelectedItem}
        onToggleSelection={toggleWorkSelection} onSetVisibleSelection={setVisibleSelection} onClearSelection={clearWorkSelection}
        onPreview={() => void previewConversions()} onCancelConversion={() => void cancelConversion()} onRecover={() => void recoverIncompleteDownloads()}
        onInspectTracks={() => void inspectTracks()} onApplyTracks={applyTracks} onApplyLanguageProfile={applyLanguageProfile}
        onEmbedSingleSrt={embedSingleSrt} onPreviewBatchSrt={previewBatchSrt} onEmbedBatchSrt={embedBatchSrt} onExtractSubtitles={extractSubtitles}
        onPreviewManualRename={previewManualRename} onApplyManualRename={applyManualRename} onSearchTvmaze={searchTvmaze}
        onPreviewTvmazeRename={previewTvmazeRename} onApplyTvmaze={applyTvmazeRename} onRefresh={() => { if (token) void loadWorkspace(token); }}
      />}
    {conversionPreview && <ConversionPreviewDialog plans={conversionPreview} onClose={() => setConversionPreview(null)} onStart={() => void startConversions()} />}
  </main>;
}

function PairingView({ engineAvailable, code, isBusy, message, onCode, onPair, onCheck }: { engineAvailable: boolean; code: string; isBusy: boolean; message: string; onCode: (value: string) => void; onPair: (event: FormEvent<HTMLFormElement>) => void; onCheck: () => void }) {
  return <><section className="hero"><div className="eyebrow">LOCAL-FIRST MEDIA TOOLS</div><h1>Your videos stay exactly where they are.</h1><p>Connect this browser to Fix My Vid Local to inspect and prepare your media library without uploading a single video.</p></section><section className="flow" aria-label="Local engine pairing"><article className={`step ${engineAvailable ? "complete" : "active"}`}><div className="step-number">{engineAvailable ? "✓" : "1"}</div><div><span className="step-label">STEP 01</span><h2>Open Fix My Vid Local</h2><p>{message}</p></div><button className="subtle-button" onClick={onCheck} disabled={isBusy}>Check connection</button></article><article className={`step ${engineAvailable ? "active" : "disabled"}`}><div className="step-number">2</div><div className="step-content"><span className="step-label">STEP 02</span><h2>Pair this browser</h2><p>Enter the one-time code shown by the local launcher. You will not need it again while that launcher stays open.</p><form className="pair-form" onSubmit={onPair}><input aria-label="Six digit pairing code" inputMode="numeric" autoComplete="one-time-code" maxLength={6} placeholder="000000" value={code} disabled={!engineAvailable || isBusy} onChange={(event) => onCode(event.target.value)} /><button className="primary-button" type="submit" disabled={!engineAvailable || code.length !== 6 || isBusy}>{isBusy ? "Pairing…" : "Pair browser"}</button></form></div></article></section><PrivacyCard /></>;
}

function TaskActivity({ job, task, notice, onDismiss }: { job: EngineJob | null; task: string; notice: TaskNotice | null; onDismiss: () => void }) {
  const running = job?.status === "running";
  const progress = progressFraction(job);
  const timing = taskTiming(job);
  return <>{(running || notice) && <section className={`task-activity ${running ? "running" : ""}`} aria-live="polite">
    {running && <><div className="task-activity-copy"><span className="step-label">LOCAL TASK</span><strong>{task || "Working locally"}</strong><span>{job?.progress?.path ? job.progress.path.split(/[\\/]/).pop() : "Preparing the local engine…"}</span></div><div className="task-activity-meta">{progress !== null ? <><b>{Math.floor(progress * 100)}%</b><span>{job?.progress?.index}/{job?.progress?.total} files</span></> : <span>Working…</span>}<span>Elapsed {elapsedLabel(timing.elapsed)}</span>{timing.eta !== null && <span>ETA {elapsedLabel(timing.eta)}</span>}</div><div className="task-progress"><i className={progress === null ? "indeterminate" : ""} style={progress === null ? undefined : { width: `${Math.max(3, progress * 100)}%` }} /></div></>}
    {notice && <div className={`task-notice ${notice.kind}`} role={notice.kind === "error" ? "alert" : "status"}><div><strong>{notice.title}</strong><span>{notice.body}</span></div><button className="close-button" aria-label="Dismiss notification" onClick={onDismiss}>×</button></div>}
  </section>}</>;
}

function JobCentre({ jobs, onCancel }: { jobs: EngineJob[]; onCancel: (job: EngineJob) => void }) {
  const [expanded, setExpanded] = useState(false);
  const active = jobs.filter((job) => job.status === "queued" || job.status === "running");
  const copyError = async (job: EngineJob) => { if (job.error) await navigator.clipboard?.writeText(job.error); };
  if (!jobs.length) return null;
  return <section className="job-centre"><button className="job-centre-header" onClick={() => setExpanded((value) => !value)}><span><b>Job centre</b><small>{active.length ? `${active.length} active` : "Recent local tasks"}</small></span><span>{expanded ? "Hide" : "Show"}</span></button>{expanded && <div className="job-list">{jobs.slice(0, 8).map((job) => <article key={job.id}><div><strong>{job.operation === "convert" ? "Conversion" : job.operation === "analyze" ? "Analysis" : job.operation === "recover-incomplete" ? "Incomplete download recovery" : job.operation === "rename" ? "Episode rename" : "Media action"}</strong><span className={`job-status ${job.status}`}>{job.status}</span>{job.error && <small>{job.error}</small>}</div><div className="job-actions">{(job.status === "queued" || job.status === "running") && <button className="subtle-button" onClick={() => onCancel(job)}>Cancel</button>}{job.error && <button className="subtle-button" onClick={() => void copyError(job)}>Copy error</button>}</div></article>)}</div>}</section>;
}

type WorkspaceProps = {
  health: EngineHealth | null;
  folders: string[];
  profiles: Profile[];
  selectedFolder: string;
  selectedProfile: string;
  includeSubfolders: boolean;
  resourceMode: ResourceMode;
  lastOutputFolder: string;
  items: MediaItem[];
  selectedItem: MediaItem | null;
  filter: "all" | "compatible" | "attention" | "error";
  stats: Record<"all" | "compatible" | "attention" | "error", number>;
  message: string;
  jobState: "idle" | "running" | "failed";
  isBusy: boolean;
  conversionQueue: MediaItem[];
  conversionType: ConversionType;
  selectedCount: number;
  conversionJob: EngineJob | null;
  conversionMessage: string;
  advancedQueue: MediaItem[];
  trackOptions: TrackOption[] | null;
  advancedMessage: string;
  recoveryQueue: MediaItem[];
  recoveryMessage: string;
  subtitleBatch: { uploadId: string; matches: SubtitleMatch[] } | null;
  renamePreview: RenameEntry[] | null;
  renameMessage: string;
  seriesResults: SeriesResult[];
  hasTvmazePreview: boolean;
  settings: LocalSettings | null;
  settingsMessage: string;
  openSubtitleResults: OpenSubtitle[];
  openSubtitleMessage: string;
  onSearchOpenSubtitles: (item: MediaItem, language: string) => void;
  onDownloadOpenSubtitle: (item: MediaItem, subtitle: OpenSubtitle) => void;
  onSaveSettings: (settings: { ffmpegPath: string; ffprobePath: string; postConversionValidation: boolean; openSubtitlesApiKey: string; clearOpenSubtitlesApiKey: boolean }) => void;
  onFolder: (folder: string) => void;
  onProfile: (profile: string) => void;
  onIncludeSubfolders: (include: boolean) => void;
  onResourceMode: (mode: ResourceMode) => void;
  onConversionType: (type: ConversionType) => void;
  onOpenOutputFolder: () => void;
  onFilter: (filter: "all" | "compatible" | "attention" | "error") => void;
  onAnalyze: () => void;
  onSelect: (item: MediaItem) => void;
  onToggleSelection: (item: MediaItem) => void;
  onSetVisibleSelection: (items: MediaItem[], select: boolean) => void;
  onClearSelection: () => void;
  onPreview: () => void;
  onCancelConversion: () => void;
  onRecover: () => void;
  onInspectTracks: () => void;
  onApplyTracks: (videoPositions: number[], audioPositions: number[], subtitlePositions: number[], convertAudio: boolean, convertVideo: boolean) => void;
  onApplyLanguageProfile: (settings: LanguageProfileSettings) => void;
  onEmbedSingleSrt: (file: File, language: string, replaceAllSubtitles: boolean) => void;
  onPreviewBatchSrt: (files: File[]) => void;
  onEmbedBatchSrt: (language: string, replaceAllSubtitles: boolean) => void;
  onExtractSubtitles: (positions: number[], convertToSrt: boolean) => void;
  onPreviewManualRename: (seriesName: string, renameFormat: string) => void;
  onApplyManualRename: (seriesName: string, renameFormat: string) => void;
  onSearchTvmaze: (seriesName: string) => void;
  onPreviewTvmazeRename: (seriesName: string, showId: string) => void;
  onApplyTvmaze: () => void;
  onRefresh: () => void;
};

function Workspace(props: WorkspaceProps) {
  const ready = Boolean(props.selectedFolder && props.selectedProfile && props.health?.ffprobeReady);
  const [workspaceView, setWorkspaceView] = useState<WorkspaceView>("library");
  const [mediaMode, setMediaMode] = useState<"tracks" | "recovery">("tracks");
  const [subtitleMode, setSubtitleMode] = useState<"manage" | "online">("manage");
  const navigation: Array<{ id: WorkspaceView; label: string; count?: number }> = [
    { id: "library", label: "Library" },
    { id: "convert", label: "Convert", count: props.advancedQueue.length },
    { id: "media", label: "Media tools", count: props.advancedQueue.length },
    { id: "subtitles", label: "Subtitles", count: props.advancedQueue.length },
    { id: "rename", label: "Rename", count: props.advancedQueue.length },
    { id: "settings", label: "Settings" },
  ];
  return <>
    <section className="workspace-heading"><div><div className="eyebrow">LOCAL MEDIA WORKSPACE</div><h1>Choose files, then choose one action.</h1><p>{props.message}</p></div>{workspaceView === "library" && <button className="subtle-button" onClick={props.onRefresh} disabled={props.isBusy}>Refresh library access</button>}</section>
    <nav className="workspace-nav" aria-label="Workspace sections">{navigation.map((item) => <button key={item.id} className={workspaceView === item.id ? "active" : ""} onClick={() => setWorkspaceView(item.id)}>{item.label}{item.count ? <span>{item.count}</span> : null}</button>)}</nav>
    <div className={`workspace-body view-${workspaceView} media-mode-${mediaMode} subtitle-mode-${subtitleMode}`}>
    {(!props.health?.ffprobeReady || !props.health?.ffmpegReady) && <ToolSetupPanel key={`${props.settings?.ffmpegPath ?? ""}|${props.settings?.ffprobePath ?? ""}`} settings={props.settings} busy={props.isBusy} onSave={props.onSaveSettings} />}
    {workspaceView === "library" && <section className="control-panel"><label>Available library<select value={props.selectedFolder} onChange={(event) => props.onFolder(event.target.value)} disabled={!props.folders.length} title={props.selectedFolder}><option value="">{props.folders.length ? "Choose a granted library" : "No granted folders"}</option>{props.folders.map((folder) => <option key={folder} value={folder}>{folder}</option>)}</select><small>Libraries granted in Fix My Vid Local are analysed automatically when selected.</small></label><label>Playback profile<select value={props.selectedProfile} onChange={(event) => props.onProfile(event.target.value)} disabled={!props.profiles.length}>{props.profiles.map((profile) => <option key={profile.id} value={profile.id}>{profile.name}</option>)}</select></label><label className="check-label"><input type="checkbox" checked={props.includeSubfolders} onChange={(event) => props.onIncludeSubfolders(event.target.checked)} />Include subfolders</label><button className="primary-button analyze-button" onClick={props.onAnalyze} disabled={!ready || props.isBusy}>{props.jobState === "running" ? "Analysing locally…" : "Refresh results"}</button>{!props.health?.ffprobeReady && <div className="inline-warning">FFprobe is required before analysis can start.</div>}</section>}
    {workspaceView !== "library" && workspaceView !== "settings" && !(workspaceView === "subtitles" && subtitleMode === "online") && <ActionSelectionContext selection={props.advancedQueue} onOpenLibrary={() => setWorkspaceView("library")} />}
    {workspaceView === "subtitles" && subtitleMode === "online" && <FocusedFileContext item={props.selectedItem} onOpenLibrary={() => setWorkspaceView("library")} />}
    {workspaceView === "media" && <div className="tool-switcher" role="tablist" aria-label="Media tool mode"><button className={mediaMode === "tracks" ? "active" : ""} onClick={() => setMediaMode("tracks")}>Tracks & languages</button><button className={mediaMode === "recovery" ? "active" : ""} onClick={() => setMediaMode("recovery")}>Incomplete download recovery</button></div>}
    {workspaceView === "convert" && <ConversionQueue queue={props.conversionQueue} selectedCount={props.selectedCount} conversionType={props.conversionType} job={props.conversionJob} message={props.conversionMessage} busy={props.isBusy} ffmpegReady={Boolean(props.health?.ffmpegReady)} resourceMode={props.resourceMode} lastOutputFolder={props.lastOutputFolder} onResourceMode={props.onResourceMode} onConversionType={props.onConversionType} onOpenOutputFolder={props.onOpenOutputFolder} onPreview={props.onPreview} onCancel={props.onCancelConversion} />}
    {workspaceView === "media" && mediaMode === "tracks" && <AdvancedActions key={props.trackOptions?.map((track) => `${track.type}-${track.position}`).join("|") ?? "no-tracks"} queue={props.advancedQueue} trackOptions={props.trackOptions} message={props.advancedMessage} busy={props.isBusy} ffmpegReady={Boolean(props.health?.ffmpegReady)} onInspectTracks={props.onInspectTracks} onApplyTracks={props.onApplyTracks} onApplyLanguageProfile={props.onApplyLanguageProfile} />}
    {workspaceView === "media" && mediaMode === "recovery" && <RecoveryActions queue={props.recoveryQueue} message={props.recoveryMessage} busy={props.isBusy} toolsReady={Boolean(props.health?.ffmpegReady && props.health?.ffprobeReady)} onRecover={props.onRecover} />}
    {workspaceView === "subtitles" && <div className="tool-switcher" role="tablist" aria-label="Subtitle workspace"><button className={subtitleMode === "manage" ? "active" : ""} onClick={() => setSubtitleMode("manage")}>Manage selected files</button><button className={subtitleMode === "online" ? "active" : ""} onClick={() => setSubtitleMode("online")}>Find SRT online</button></div>}
    {workspaceView === "subtitles" && subtitleMode === "manage" && <SubtitleActions key={props.trackOptions?.filter((track) => track.type === "subtitle").map((track) => track.position).join("|") ?? "no-subtitles"} queue={props.advancedQueue} trackOptions={props.trackOptions} batch={props.subtitleBatch} busy={props.isBusy} ffmpegReady={Boolean(props.health?.ffmpegReady)} onEmbedSingle={props.onEmbedSingleSrt} onPreviewBatch={props.onPreviewBatchSrt} onEmbedBatch={props.onEmbedBatchSrt} onExtract={props.onExtractSubtitles} />}
    {workspaceView === "subtitles" && subtitleMode === "online" && <OpenSubtitlesPanel item={props.selectedItem} results={props.openSubtitleResults} message={props.openSubtitleMessage} busy={props.isBusy} hasApiKey={Boolean(props.settings?.hasOpenSubtitlesApiKey)} onSearch={props.onSearchOpenSubtitles} onDownload={props.onDownloadOpenSubtitle} />}
    {workspaceView === "rename" && <RenameActions queue={props.advancedQueue} preview={props.renamePreview} message={props.renameMessage} seriesResults={props.seriesResults} busy={props.isBusy} onPreviewManual={props.onPreviewManualRename} onApplyManual={props.onApplyManualRename} onSearchTvmaze={props.onSearchTvmaze} onPreviewTvmaze={props.onPreviewTvmazeRename} hasTvmazePreview={props.hasTvmazePreview} onApplyTvmaze={props.onApplyTvmaze} />}
    {workspaceView === "settings" && <SettingsPanel key={String(props.settings?.postConversionValidation ?? false)} settings={props.settings} message={props.settingsMessage} busy={props.isBusy} onSave={props.onSaveSettings} />}
    {workspaceView === "library" && <><section className="stat-grid">{(["all", "compatible", "attention", "error"] as const).map((key) => <button key={key} className={`stat ${key} ${props.filter === key ? "selected" : ""}`} onClick={() => props.onFilter(key)}><span>{key === "all" ? "FILES" : key === "attention" ? "NEEDS ATTENTION" : key.toUpperCase()}</span><strong>{props.stats[key]}</strong></button>)}</section><LibraryResults items={props.items} selectedItem={props.selectedItem} selectedFiles={props.advancedQueue} jobState={props.jobState} onSelect={props.onSelect} onToggle={props.onToggleSelection} onSetVisibleSelection={props.onSetVisibleSelection} onClearSelection={props.onClearSelection} onNavigate={setWorkspaceView} /><PrivacyCard /></>}
    </div>
  </>;
}

function ActionSelectionContext({ selection, onOpenLibrary }: { selection: MediaItem[]; onOpenLibrary: () => void }) {
  const names = selection.slice(0, 2).map((item) => item.relativePath || item.fileName);
  const remaining = selection.length - names.length;
  return <section className={`action-selection-context ${selection.length ? "has-selection" : ""}`} aria-live="polite"><div><span className="step-label">CURRENT SELECTION</span><strong>{selection.length ? `${selection.length} file${selection.length === 1 ? "" : "s"} selected` : "No files selected"}</strong><small>{selection.length ? <>{names.join(" · ")}{remaining > 0 ? ` · +${remaining} more` : ""}</> : "Choose files with the checkboxes in Library before running an action."}</small></div><button className="subtle-button" onClick={onOpenLibrary}>{selection.length ? "Change selection" : "Open Library"}</button></section>;
}

function FocusedFileContext({ item, onOpenLibrary }: { item: MediaItem | null; onOpenLibrary: () => void }) {
  return <section className={`action-selection-context ${item ? "has-selection" : ""}`} aria-live="polite"><div><span className="step-label">FOCUSED FILE</span><strong>{item ? item.relativePath || item.fileName : "No file open in details"}</strong><small>{item ? "Online subtitle search only uses this file. Batch selection is not used here." : "Open one file in Library to search for a matching online SRT."}</small></div><button className="subtle-button" onClick={onOpenLibrary}>{item ? "Choose another file" : "Open Library"}</button></section>;
}

function LibraryResults({ items, selectedItem, selectedFiles, jobState, onSelect, onToggle, onSetVisibleSelection, onClearSelection, onNavigate }: { items: MediaItem[]; selectedItem: MediaItem | null; selectedFiles: MediaItem[]; jobState: "idle" | "running" | "failed"; onSelect: (item: MediaItem) => void; onToggle: (item: MediaItem) => void; onSetVisibleSelection: (items: MediaItem[], select: boolean) => void; onClearSelection: () => void; onNavigate: (view: WorkspaceView) => void }) {
  const selectAllRef = useRef<HTMLInputElement>(null); const selectedPaths = useMemo(() => new Set(selectedFiles.map((item) => item.filePath)), [selectedFiles]); const selectedVisible = useMemo(() => items.filter((item) => selectedPaths.has(item.filePath)), [items, selectedPaths]); const allVisibleSelected = items.length > 0 && selectedVisible.length === items.length;
  useEffect(() => { if (selectAllRef.current) selectAllRef.current.indeterminate = selectedVisible.length > 0 && !allVisibleSelected; }, [selectedVisible.length, allVisibleSelected]);
  return <section className="results-layout"><div className="results-card"><div className="section-title"><div><span className="step-label">LIBRARY</span><h2>{items.length ? `${items.length} visible file${items.length === 1 ? "" : "s"}` : "No analysis results yet"}</h2><small className="table-hint">Tick files to include them in an action. Click anywhere else on a row to inspect it.</small></div>{jobState === "running" && <div className="scan-indicator"><i />Scanning</div>}</div>{selectedFiles.length > 0 && <div className="batch-toolbar" aria-live="polite"><strong>{selectedFiles.length} selected</strong><span>Choose what to do next:</span><button onClick={() => onNavigate("convert")}>Convert</button><button onClick={() => onNavigate("media")}>Media tools</button><button onClick={() => onNavigate("subtitles")}>Subtitles</button><button onClick={() => onNavigate("rename")}>Rename</button><button className="clear-selection" onClick={onClearSelection}>Clear selection</button></div>}{items.length ? <div className="result-table" role="table"><div className="result-row header" role="row"><span className="row-check" role="columnheader"><input ref={selectAllRef} aria-label="Select all visible files" type="checkbox" checked={allVisibleSelected} onChange={() => onSetVisibleSelection(items, !allVisibleSelected)} /></span><span role="columnheader">File</span><span role="columnheader">Video</span><span role="columnheader">Audio / subtitles</span><span role="columnheader">Status</span></div>{items.map((item) => { const selected = selectedPaths.has(item.filePath); return <div key={item.filePath} className={`result-row ${selectedItem?.filePath === item.filePath ? "active" : ""} ${selected ? "checked" : ""}`} role="row" tabIndex={0} onClick={() => onSelect(item)} onKeyDown={(event) => { if (event.key === "Enter" || event.key === " ") { event.preventDefault(); onSelect(item); } }}><span className="row-check" role="cell"><input aria-label={`Select ${item.fileName}`} type="checkbox" checked={selected} onClick={(event) => event.stopPropagation()} onChange={() => onToggle(item)} /></span><span className="file-cell" role="cell"><strong>{item.relativePath || item.fileName}</strong><small>{item.resolution || "Unknown resolution"} · {durationLabel(item.durationSeconds)} · {item.sizeGB ? `${item.sizeGB} GB` : "—"}</small></span><span role="cell">{item.videoCodec || "Unknown"}</span><span role="cell">{[item.audioCodecs, item.subtitleCodecs].filter(Boolean).join(" · ") || "—"}</span><span role="cell"><b className={`status-tag ${categoryFor(item)}`}>{statusLabel(item)}</b></span></div>; })}</div> : <div className="empty-results">{jobState === "running" ? "The local engine is reading your media metadata. This may take a moment for large libraries." : "Choose a granted library and start analysis. Nothing is uploaded or modified."}</div>}</div><DetailPanel item={selectedItem} selected={selectedItem ? selectedPaths.has(selectedItem.filePath) : false} /></section>;
}

function DetailPanel({ item, selected = false }: { item: MediaItem | null; selected?: boolean }) {
  if (!item) return <aside className="detail-card empty-detail"><span className="step-label">FILE DETAILS</span><h2>Pick a result</h2><p>Click a row to inspect it. Tick files in the list to choose exactly what every tool will use.</p></aside>;
  const reasons = [...new Set(reasonsFor(item))]; const videoDetails = [item.videoProfile, item.pixelFormat, item.hdr10 ? "HDR10" : "", item.dolbyVision ? "Dolby Vision" : ""].filter(Boolean).join(" · ");
  return <aside className="detail-card"><span className="step-label">FILE DETAILS</span><h2>{item.fileName}</h2><div className="detail-status"><b className={`status-tag ${categoryFor(item)}`}>{statusLabel(item)}</b><span>{selected ? "Included in selection" : "Not included"}</span></div><dl><div><dt>Container</dt><dd>{item.container || item.extension || "—"}</dd></div><div><dt>Video</dt><dd>{item.videoCodec || "—"} {item.resolution ? `· ${item.resolution}` : ""}{videoDetails ? <><br /><small>{videoDetails}</small></> : null}</dd></div><div><dt>Audio</dt><dd>{item.audioCodecs || "—"}</dd></div><div><dt>Subtitles</dt><dd>{item.subtitleCodecs || "None"}</dd></div></dl><p className="detail-selection-hint">Use the checkbox in Library to add or remove this file from the action selection.</p><h3>Recommended action</h3><p className="action-copy">{item.action || "No action recommended."}</p>{reasons.length > 0 && <><h3>Review notes</h3><ul className="reason-list">{reasons.map((reason) => <li key={reason}>{reason}</li>)}</ul></>}</aside>;
}

function recoveryConfidence(item: MediaItem) {
  const extension = (item.extension || "").toLowerCase();
  if (extension === ".mkv") return { level: "High chance", text: "MKV is often recoverable when VLC can already read its streams: the new copy rebuilds container cues and indexes." };
  if (extension === ".ts" || extension === ".m2ts") return { level: "Medium chance", text: "Transport streams can often be remuxed, but damaged packets or a missing ending may remove the final segment." };
  if ([".mp4", ".m4v", ".mov"].includes(extension)) return { level: "Limited chance", text: "MP4/MOV may be unrecoverable when the final moov atom was never written. A playable input can still succeed." };
  return { level: "Best effort", text: "Success depends on whether FFmpeg can still read usable streams from the source." };
}

function RecoveryActions({ queue, message, busy, toolsReady, onRecover }: { queue: MediaItem[]; message: string; busy: boolean; toolsReady: boolean; onRecover: () => void }) {
  const inputGigabytes = queue.reduce((total, item) => total + Math.max(0, item.sizeGB || 0), 0); const requiredGigabytes = Math.max(1, inputGigabytes * 1.1); const spaceLabel = (value: number) => `${value >= 10 ? value.toFixed(1) : value.toFixed(2)} GB`;
  return <section className="recovery-actions"><div className="advanced-heading"><div><span className="step-label">INCOMPLETE DOWNLOAD RECOVERY</span><h2>{queue.length ? `${queue.length} file${queue.length === 1 ? "" : "s"} ready to recover` : "Recover a nearly complete download"}</h2><p>{message || "Create a new playable MKV copy from a readable but unfinished media download. The original is never modified."}</p></div></div><div className="recovery-explainer"><article><strong>How it works</strong><span>FFmpeg copies readable streams into a fresh MKV container. No video or audio is re-encoded, so the work is mostly disk I/O.</span></article><article><strong>Before starting</strong><span>Pause or finish the download. Fix My Vid checks that the file is unlocked and its size stays unchanged; if it changes, the temporary output is discarded.</span></article><article><strong>Safety</strong><span>A temporary file is validated with FFprobe before it is promoted to a new <code>_recovered.mkv</code> file next to the source.</span></article></div>{queue.length > 0 && <div className="recovery-files">{queue.map((item) => { const confidence = recoveryConfidence(item); return <article key={item.filePath}><div><strong>{item.relativePath || item.fileName}</strong><span><b>{confidence.level}</b> · {confidence.text}</span></div></article>; })}</div>}<div className="recovery-footer"><small>To change this list, return to Library and use its checkboxes. Expected time: one full read and write of the file. Selected input: {spaceLabel(inputGigabytes)}; reserve at least {spaceLabel(requiredGigabytes)} free on the same drive. Speed depends mainly on the drive.</small><button className="primary-button" disabled={!queue.length || busy || !toolsReady} onClick={onRecover}>{busy ? "Working…" : "Create recovered copies locally"}</button></div>{!toolsReady && <div className="inline-warning">FFmpeg and FFprobe must both be configured locally before recovery can run.</div>}</section>;
}

function OpenSubtitlesPanel({ item, results, message, busy, hasApiKey, onSearch, onDownload }: { item: MediaItem | null; results: OpenSubtitle[]; message: string; busy: boolean; hasApiKey: boolean; onSearch: (item: MediaItem, language: string) => void; onDownload: (item: MediaItem, subtitle: OpenSubtitle) => void }) { const [language, setLanguage] = useState("eng"); return <section className="opensubs-panel"><div><span className="step-label">OPENSUBTITLES · ONE FILE</span><h2>Find an SRT for the focused file</h2><p>{message || (hasApiKey ? "This searches only the file currently open in Library details. Downloaded SRT files stay local; they are not embedded automatically." : "Add your personal OpenSubtitles API key in Settings before searching.")}</p></div><div className="focused-file-name"><span>Focused file</span><strong>{item ? item.relativePath || item.fileName : "Open a file in Library first"}</strong></div><div className="opensubs-controls"><select value={language} onChange={(event) => setLanguage(event.target.value)}><option value="eng">English</option><option value="spa">Spanish</option></select><button className="primary-button" disabled={!item || !hasApiKey || busy} onClick={() => item && onSearch(item, language)}>Search this file</button></div>{results.length > 0 && <div className="opensubs-results">{results.map((subtitle) => <article key={subtitle.fileId}><strong>{subtitle.release || subtitle.fileName}</strong><span>{subtitle.hashMatch ? "Hash match" : subtitle.matchMode} · {subtitle.downloads} downloads · {subtitle.rating}</span><button className="primary-button" disabled={!item || busy} onClick={() => item && onDownload(item, subtitle)}>Download SRT locally</button></article>)}</div>}</section>; }

function ToolSetupPanel({ settings, busy, onSave }: { settings: LocalSettings | null; busy: boolean; onSave: (settings: { ffmpegPath: string; ffprobePath: string; postConversionValidation: boolean; openSubtitlesApiKey: string; clearOpenSubtitlesApiKey: boolean }) => void }) {
  const [ffmpegPath, setFfmpegPath] = useState(settings?.ffmpegPath ?? ""); const [ffprobePath, setFfprobePath] = useState(settings?.ffprobePath ?? "");
  const save = () => onSave({ ffmpegPath, ffprobePath, postConversionValidation: settings?.postConversionValidation ?? false, openSubtitlesApiKey: "", clearOpenSubtitlesApiKey: false });
  return <section className="tool-setup"><div><span className="step-label">ONE-TIME LOCAL SETUP</span><h2>Enable local media tools</h2><p>Fix My Vid needs the free FFmpeg tools on this computer: FFprobe reads media details and FFmpeg creates safe new outputs. Nothing is uploaded or installed automatically.</p></div><ol><li><a href="https://ffmpeg.org/download.html" target="_blank" rel="noreferrer">Download FFmpeg from its official site</a> or use the installation method you trust.</li><li>Paste the full paths to <code>ffmpeg.exe</code> and <code>ffprobe.exe</code> below. They usually live in the same <code>bin</code> folder.</li><li>Save once. The paired local engine checks the paths immediately.</li></ol><div className="tool-paths"><label>FFmpeg executable<input value={ffmpegPath} onChange={(event) => setFfmpegPath(event.target.value)} placeholder="C:\\Tools\\ffmpeg\\bin\\ffmpeg.exe" /></label><label>FFprobe executable<input value={ffprobePath} onChange={(event) => setFfprobePath(event.target.value)} placeholder="C:\\Tools\\ffmpeg\\bin\\ffprobe.exe" /></label><button className="primary-button" disabled={busy || !ffmpegPath.trim() || !ffprobePath.trim()} onClick={save}>{busy ? "Checking…" : "Save and check tools"}</button></div><p className="tool-note">If you installed FFmpeg with WinGet, Fix My Vid normally detects it automatically. These paths are saved only for your Windows user.</p></section>;
}

function SettingsPanel({ settings, message, busy, onSave }: { settings: LocalSettings | null; message: string; busy: boolean; onSave: (settings: { ffmpegPath: string; ffprobePath: string; postConversionValidation: boolean; openSubtitlesApiKey: string; clearOpenSubtitlesApiKey: boolean }) => void }) {
  const [key, setKey] = useState(""); const [validation, setValidation] = useState(settings?.postConversionValidation ?? false);
  const [browserNotifications, setBrowserNotifications] = useState(() => typeof window !== "undefined" && window.localStorage.getItem("fixmyvid.browser-notifications") === "true");
  const [completionSound, setCompletionSound] = useState(() => typeof window !== "undefined" && window.localStorage.getItem("fixmyvid.completion-sound") === "true");
  const payload = (clear = false) => ({ ffmpegPath: settings?.ffmpegPath ?? "", ffprobePath: settings?.ffprobePath ?? "", postConversionValidation: validation, openSubtitlesApiKey: clear ? "" : key, clearOpenSubtitlesApiKey: clear });
  const setNotifications = async (enabled: boolean) => { if (enabled && "Notification" in window && Notification.permission === "default") await Notification.requestPermission(); const allowed = enabled && "Notification" in window && Notification.permission === "granted"; window.localStorage.setItem("fixmyvid.browser-notifications", String(allowed)); setBrowserNotifications(allowed); };
  const setSound = (enabled: boolean) => { window.localStorage.setItem("fixmyvid.completion-sound", String(enabled)); setCompletionSound(enabled); if (enabled) playCompletionTone(); };
  return <section className="settings-panel"><div><span className="step-label">LOCAL SETTINGS</span><h2>Local tools, safety & notifications</h2><p>{message || "Everything here stays on this device. Credentials are stored by the paired local engine and never returned to the browser."}</p></div><div className="settings-grid">
    <article className="settings-status"><strong>FFmpeg</strong><span>{settings?.ffmpegDetected || "Checking local engine…"}</span></article><article className="settings-status"><strong>FFprobe</strong><span>{settings?.ffprobeDetected || "Checking local engine…"}</span></article>
    <article className="settings-card"><div><strong>Output verification</strong><span>Run an extra FFprobe stream check after each conversion.</span></div><label className="toggle"><input type="checkbox" checked={validation} onChange={(event) => setValidation(event.target.checked)} /><i /></label></article>
    <article className="settings-card"><div><strong>Browser notifications</strong><span>Show a desktop notification only after you explicitly allow it.</span></div><label className="toggle"><input type="checkbox" checked={browserNotifications} onChange={(event) => void setNotifications(event.target.checked)} /><i /></label></article>
    <article className="settings-card"><div><strong>Completion sound</strong><span>Play a short local tone when a task ends.</span></div><label className="toggle"><input type="checkbox" checked={completionSound} onChange={(event) => setSound(event.target.checked)} /><i /></label></article>
    <label className="settings-key">OpenSubtitles API key<input type="password" placeholder={settings?.hasOpenSubtitlesApiKey ? "A key is stored locally" : "Paste your personal key"} value={key} onChange={(event) => setKey(event.target.value)} /></label><div className="settings-buttons"><button className="primary-button" disabled={busy} onClick={() => onSave(payload())}>Save engine settings</button><button className="subtle-button" disabled={busy || !settings?.hasOpenSubtitlesApiKey} onClick={() => { setKey(""); onSave(payload(true)); }}>Remove stored key</button></div></div></section>;
}

function RenameActions({ queue, preview, message, seriesResults, busy, onPreviewManual, onApplyManual, onSearchTvmaze, onPreviewTvmaze, hasTvmazePreview, onApplyTvmaze }: { queue: MediaItem[]; preview: RenameEntry[] | null; message: string; seriesResults: SeriesResult[]; busy: boolean; onPreviewManual: (seriesName: string, format: string) => void; onApplyManual: (seriesName: string, format: string) => void; onSearchTvmaze: (seriesName: string) => void; onPreviewTvmaze: (seriesName: string, showId: string) => void; hasTvmazePreview: boolean; onApplyTvmaze: () => void }) {
  const [mode, setMode] = useState<"manual" | "tvmaze">("manual"); const [seriesName, setSeriesName] = useState(""); const [format, setFormat] = useState("NumberAndFileTitle"); const [chosenShow, setChosenShow] = useState<SeriesResult | null>(null); const ready = Boolean(preview?.some((entry) => entry.status === "Ready"));
  return <section className="rename-actions"><div><span className="step-label">EPISODE RENAME</span><h2>Choose a rename method</h2><p>{message || (queue.length ? `${queue.length} selected file${queue.length === 1 ? "" : "s"} will be included in the preview.` : "Select the episodes first in Library, then create a preview before renaming.")}</p></div><div className="tool-switcher" role="tablist" aria-label="Rename method"><button className={mode === "manual" ? "active" : ""} onClick={() => setMode("manual")}>Manual names</button><button className={mode === "tvmaze" ? "active" : ""} onClick={() => setMode("tvmaze")}>TVmaze episode titles</button></div><div className="rename-controls"><label>Series name<input value={seriesName} placeholder="Series name" onChange={(event) => { setSeriesName(event.target.value); setChosenShow(null); }} /></label>{mode === "manual" && <label>Format<select value={format} onChange={(event) => setFormat(event.target.value)}><option value="NumberAndFileTitle">Series - S01E01 - episode title</option><option value="NumberOnly">Series - S01E01</option><option value="FileTitleOnly">Series - episode title</option></select></label>}{mode === "manual" ? <button className="primary-button" disabled={!queue.length || !seriesName.trim() || busy} onClick={() => onPreviewManual(seriesName, format)}>Preview manual rename</button> : <button className="primary-button" disabled={!seriesName.trim() || busy} onClick={() => onSearchTvmaze(seriesName)}>Search TVmaze</button>}</div>{mode === "tvmaze" && seriesResults.length > 0 && <div className="series-results">{seriesResults.map((show) => <button key={show.id} className={chosenShow?.id === show.id ? "selected" : ""} onClick={() => setChosenShow(show)}><strong>{show.name}</strong><span>{[show.year, show.country].filter(Boolean).join(" · ") || "TVmaze"}</span></button>)}</div>}{mode === "tvmaze" && chosenShow && <button className="subtle-button" disabled={!queue.length || busy} onClick={() => onPreviewTvmaze(chosenShow.name || seriesName, chosenShow.id)}>Preview “{chosenShow.name}” titles</button>}{preview && <div className="rename-preview">{preview.map((entry) => <div key={entry.sourcePath}><span>{entry.sourceName}</span><b>{entry.targetName || entry.status}</b></div>)}</div>}{mode === "manual" ? <button className="primary-button" disabled={!ready || !seriesName.trim() || busy} onClick={() => onApplyManual(seriesName, format)}>Apply reviewed manual rename</button> : <button className="primary-button" disabled={!ready || !hasTvmazePreview || busy} onClick={onApplyTvmaze}>Apply reviewed TVmaze rename</button>}</section>;
}

function SubtitleActions({ queue, trackOptions, batch, busy, ffmpegReady, onEmbedSingle, onPreviewBatch, onEmbedBatch, onExtract }: { queue: MediaItem[]; trackOptions: TrackOption[] | null; batch: { uploadId: string; matches: SubtitleMatch[] } | null; busy: boolean; ffmpegReady: boolean; onEmbedSingle: (file: File, language: string, replace: boolean) => void; onPreviewBatch: (files: File[]) => void; onEmbedBatch: (language: string, replace: boolean) => void; onExtract: (positions: number[], convertToSrt: boolean) => void }) {
  const [mode, setMode] = useState<"single" | "batch" | "extract">("single"); const [single, setSingle] = useState<File | null>(null); const [batchFiles, setBatchFiles] = useState<File[]>([]); const [language, setLanguage] = useState("eng"); const [replace, setReplace] = useState(false); const [convertToSrt, setConvertToSrt] = useState(false); const [selectedPositions, setSelectedPositions] = useState<Record<number, boolean>>(() => Object.fromEntries((trackOptions ?? []).filter((track) => track.type === "subtitle").map((track) => [track.position, true])));
  const subtitleTracks = (trackOptions ?? []).filter((track) => track.type === "subtitle"); const matched = batch?.matches.filter((match) => match.srtPath).length ?? 0;
  return <section className="subtitle-actions"><div><span className="step-label">SUBTITLES</span><h2>Choose one subtitle action</h2><p>{queue.length ? `${queue.length} selected file${queue.length === 1 ? "" : "s"} will receive this action.` : "First select one or more files in Library. Only selected files are used here."}</p></div><div className="tool-switcher" role="tablist" aria-label="Subtitle action"><button className={mode === "single" ? "active" : ""} onClick={() => setMode("single")}>Embed one SRT</button><button className={mode === "batch" ? "active" : ""} onClick={() => setMode("batch")}>Match SRT batch</button><button className={mode === "extract" ? "active" : ""} onClick={() => setMode("extract")}>Extract tracks</button></div><article className="subtitle-workflow">{mode === "single" && <><h3>Embed one SRT into the selected files</h3><input type="file" accept=".srt" onChange={(event) => setSingle(event.target.files?.[0] ?? null)} /><label>Language<select value={language} onChange={(event) => setLanguage(event.target.value)}><option value="eng">English</option><option value="spa">Spanish</option><option value="und">Undetermined</option></select></label><label><input type="checkbox" checked={replace} onChange={(event) => setReplace(event.target.checked)} />Replace existing subtitles</label><button className="primary-button" disabled={!queue.length || !single || busy || !ffmpegReady} onClick={() => single && onEmbedSingle(single, language, replace)}>Embed SRT locally</button></>}{mode === "batch" && <><h3>Match one SRT per episode</h3><input type="file" accept=".srt" multiple onChange={(event) => setBatchFiles(Array.from(event.target.files ?? []))} /><p>Select every episode SRT, preview the matches, then confirm only the safe matches.</p><button className="subtle-button" disabled={!queue.length || !batchFiles.length || busy || !ffmpegReady} onClick={() => onPreviewBatch(batchFiles)}>Preview batch matches</button>{batch && <div className="match-summary"><strong>{matched} safe match{matched === 1 ? "" : "es"}</strong>{batch.matches.map((match) => <span key={match.filePath}>{match.relativePath}: {match.srtPath ? "matched" : match.status}</span>)}</div>}<button className="primary-button" disabled={!batch || matched === 0 || busy || !ffmpegReady} onClick={() => onEmbedBatch(language, replace)}>Embed safe batch matches</button></>}{mode === "extract" && <><h3>Extract subtitle tracks from the selected files</h3>{subtitleTracks.length ? subtitleTracks.map((track) => <label key={track.position}><input type="checkbox" checked={Boolean(selectedPositions[track.position])} onChange={() => setSelectedPositions((current) => ({ ...current, [track.position]: !current[track.position] }))} />{track.label}</label>) : <p>Inspect media tracks in Media tools first to choose subtitle positions.</p>}<label><input type="checkbox" checked={convertToSrt} onChange={(event) => setConvertToSrt(event.target.checked)} />Convert text subtitles to SRT when possible</label><button className="primary-button" disabled={!queue.length || !subtitleTracks.some((track) => selectedPositions[track.position]) || busy || !ffmpegReady} onClick={() => onExtract(subtitleTracks.filter((track) => selectedPositions[track.position]).map((track) => track.position), convertToSrt)}>Extract selected subtitles</button></>}</article></section>;
}

function AdvancedActions({ queue, trackOptions, message, busy, ffmpegReady, onInspectTracks, onApplyTracks, onApplyLanguageProfile }: { queue: MediaItem[]; trackOptions: TrackOption[] | null; message: string; busy: boolean; ffmpegReady: boolean; onInspectTracks: () => void; onApplyTracks: (video: number[], audio: number[], subtitles: number[], convertAudio: boolean, convertVideo: boolean) => void; onApplyLanguageProfile: (settings: LanguageProfileSettings) => void }) {
  const [mode, setMode] = useState<"tracks" | "language">("tracks");
  const [selectedTracks, setSelectedTracks] = useState<Record<string, boolean>>(() => Object.fromEntries((trackOptions ?? []).map((track) => [`${track.type}-${track.position}`, true])));
  const [convertAudio, setConvertAudio] = useState(false); const [convertVideo, setConvertVideo] = useState(false);
  const [spanishAudio, setSpanishAudio] = useState(true); const [englishAudio, setEnglishAudio] = useState(false); const [otherAudio, setOtherAudio] = useState(false); const [bestAudio, setBestAudio] = useState(true);
  const [subtitleMode, setSubtitleMode] = useState<"remove" | "all" | "selected">("remove"); const [spanishSubs, setSpanishSubs] = useState(false); const [englishSubs, setEnglishSubs] = useState(false); const [otherSubs, setOtherSubs] = useState(false);
  const tracksOf = (type: TrackOption["type"]) => (trackOptions ?? []).filter((track) => track.type === type);
  const toggleTrack = (track: TrackOption) => setSelectedTracks((current) => ({ ...current, [`${track.type}-${track.position}`]: !current[`${track.type}-${track.position}`] }));
  const chosen = (type: TrackOption["type"]) => tracksOf(type).filter((track) => selectedTracks[`${track.type}-${track.position}`]).map((track) => track.position);
  const applyLanguage = () => onApplyLanguageProfile({ audioLanguages: [spanishAudio && "spa", englishAudio && "eng"].filter(Boolean) as string[], keepOtherAudio: otherAudio, keepBestAudio: bestAudio, removeAllSubtitles: subtitleMode === "remove", keepAllSubtitles: subtitleMode === "all", subtitleLanguages: [spanishSubs && "spa", englishSubs && "eng"].filter(Boolean) as string[], keepOtherSubtitles: subtitleMode === "selected" && otherSubs, convertAudio });
  return <section className="advanced-actions"><div className="advanced-heading"><div><span className="step-label">MEDIA TOOLS</span><h2>{queue.length ? `${queue.length} file${queue.length === 1 ? "" : "s"} selected` : "Select files in Library first"}</h2><p>{message || "Choose one workflow. Both use exactly the files ticked in Library."}</p></div></div><div className="tool-switcher" role="tablist" aria-label="Media action"><button className={mode === "tracks" ? "active" : ""} onClick={() => setMode("tracks")}>Keep exact tracks</button><button className={mode === "language" ? "active" : ""} onClick={() => setMode("language")}>Batch language rules</button></div>{queue.length > 0 && <div className="selected-file-summary"><strong>Applies to {queue.length} selected file{queue.length === 1 ? "" : "s"}</strong><span>Change the selection from Library.</span></div>}{mode === "tracks" ? <div className="track-editor"><div className="editor-heading"><div><h3>Keep exact tracks</h3><p>Inspect the first selected file, tick the streams to keep, then apply that layout after validating every selected file.</p></div><button className="subtle-button" onClick={onInspectTracks} disabled={!queue.length || busy || !ffmpegReady}>{busy ? "Working…" : "Inspect media tracks"}</button></div>{trackOptions ? <><div className="track-groups">{(["video", "audio", "subtitle"] as const).map((type) => <div key={type}><strong>{type === "subtitle" ? "Subtitles" : `${type[0].toUpperCase()}${type.slice(1)} tracks`}</strong>{tracksOf(type).length ? tracksOf(type).map((track) => <label key={`${track.type}-${track.position}`}><input type="checkbox" checked={Boolean(selectedTracks[`${track.type}-${track.position}`])} onChange={() => toggleTrack(track)} />{track.label}</label>) : <span className="muted-copy">None found</span>}</div>)}</div><div className="advanced-toggles"><label><input type="checkbox" checked={convertAudio} onChange={(event) => setConvertAudio(event.target.checked)} />Convert retained audio to AC-3</label><label><input type="checkbox" checked={convertVideo} onChange={(event) => setConvertVideo(event.target.checked)} />Convert retained video to H.264</label></div><button className="primary-button" disabled={!chosen("video").length || busy || !ffmpegReady} onClick={() => onApplyTracks(chosen("video"), chosen("audio"), chosen("subtitle"), convertAudio, convertVideo)}>Apply track selection locally</button></> : <p className="empty-workflow">Select files and inspect their tracks to configure this action.</p>}</div> : <div className="language-editor"><h3>Batch language rules</h3><p>Use this for seasons or mixed files when you want the same audio and subtitle policy everywhere. Every file is checked before a `_fixed` output is created.</p><div className="advanced-toggles"><label><input type="checkbox" checked={spanishAudio} onChange={(event) => setSpanishAudio(event.target.checked)} />Keep Spanish audio</label><label><input type="checkbox" checked={englishAudio} onChange={(event) => setEnglishAudio(event.target.checked)} />Keep English audio</label><label><input type="checkbox" checked={otherAudio} onChange={(event) => setOtherAudio(event.target.checked)} />Keep other audio</label><label><input type="checkbox" checked={bestAudio} onChange={(event) => setBestAudio(event.target.checked)} />Keep best track per language</label><label><input type="checkbox" checked={convertAudio} onChange={(event) => setConvertAudio(event.target.checked)} />Convert retained audio to AC-3</label></div><div className="subtitle-mode"><label><input type="radio" checked={subtitleMode === "remove"} onChange={() => setSubtitleMode("remove")} />Remove all subtitles</label><label><input type="radio" checked={subtitleMode === "all"} onChange={() => setSubtitleMode("all")} />Keep all subtitles</label><label><input type="radio" checked={subtitleMode === "selected"} onChange={() => setSubtitleMode("selected")} />Keep selected subtitle languages</label></div>{subtitleMode === "selected" && <div className="advanced-toggles"><label><input type="checkbox" checked={spanishSubs} onChange={(event) => setSpanishSubs(event.target.checked)} />Spanish subtitles</label><label><input type="checkbox" checked={englishSubs} onChange={(event) => setEnglishSubs(event.target.checked)} />English subtitles</label><label><input type="checkbox" checked={otherSubs} onChange={(event) => setOtherSubs(event.target.checked)} />Other subtitles</label></div>}<button className="primary-button" disabled={!queue.length || busy || !ffmpegReady || (!spanishAudio && !englishAudio && !otherAudio)} onClick={applyLanguage}>Apply batch language rules locally</button></div>}{!ffmpegReady && <div className="inline-warning">FFmpeg must be available locally before media actions can run.</div>}</section>;
}

function ConversionQueue({ queue, selectedCount, conversionType, job, message, busy, ffmpegReady, resourceMode, lastOutputFolder, onResourceMode, onConversionType, onOpenOutputFolder, onPreview, onCancel }: { queue: MediaItem[]; selectedCount: number; conversionType: ConversionType; job: EngineJob | null; message: string; busy: boolean; ffmpegReady: boolean; resourceMode: ResourceMode; lastOutputFolder: string; onResourceMode: (mode: ResourceMode) => void; onConversionType: (type: ConversionType) => void; onOpenOutputFolder: () => void; onPreview: () => void; onCancel: () => void }) {
  const running = job?.status === "running"; const progress = job?.progress;
  const choice = conversionChoices.find((item) => item.value === conversionType)!;
  const heading = selectedCount ? `${queue.length} file${queue.length === 1 ? "" : "s"} ready for this conversion` : "Select files in Library first";
  const help = message || (selectedCount ? choice.detail : "Tick one or more files in Library, choose the conversion below, then review the exact FFmpeg plan.");
  return <section className="conversion-queue"><div><span className="step-label">CONVERT</span><h2>{heading}</h2><p>{help}</p><div className="conversion-config"><label>What should Fix My Vid do?<select value={conversionType} disabled={running || busy} onChange={(event) => onConversionType(event.target.value as ConversionType)}>{conversionChoices.map((item) => <option key={item.value} value={item.value}>{item.label}</option>)}</select></label><small>{conversionType === "RECOMMENDED" ? `${selectedCount - queue.length} selected file${selectedCount - queue.length === 1 ? " has" : "s have"} no recommended conversion and will be skipped.` : `This action will be applied to all ${selectedCount} selected file${selectedCount === 1 ? "" : "s"}.`}</small></div><div className="resource-control"><label>Impact on this PC<select value={resourceMode} disabled={running || busy} onChange={(event) => onResourceMode(event.target.value as ResourceMode)}><option value="low">Low impact · 1 thread</option><option value="balanced">Balanced · up to 4 threads</option><option value="fast">Fast · up to 8 threads</option></select></label><small>Long FFmpeg encodes run below normal Windows priority. The selected limit is saved for future sessions.</small></div>{running && <div className="conversion-progress"><div><span>{progress?.path || "Preparing conversion…"}</span><strong>{progress ? `${progress.index}/${progress.total} · ${progress.filePercent}%` : "Starting…"}</strong></div><div className="progress-track"><i style={{ width: `${progress?.filePercent ?? 4}%` }} /></div></div>}</div><div className="queue-actions">{running ? <button className="danger-button" onClick={onCancel}>Cancel conversion</button> : <><button className="primary-button" onClick={onPreview} disabled={!queue.length || busy || !ffmpegReady}>{busy ? "Preparing…" : "Review exact plan"}</button>{lastOutputFolder && <button className="subtle-button" onClick={onOpenOutputFolder}>Open output folder</button>}</>}</div>{queue.length > 0 && !running && <div className="queue-files read-only"><strong>Included files</strong>{queue.map((item) => <span key={item.filePath}>{item.relativePath || item.fileName}</span>)}</div>}{!ffmpegReady && <div className="inline-warning">FFmpeg must be available locally before a conversion can run.</div>}</section>;
}

function ConversionPreviewDialog({ plans, onClose, onStart }: { plans: ConversionPlan[]; onClose: () => void; onStart: () => void }) { return <div className="modal-backdrop" role="presentation"><section className="conversion-modal" role="dialog" aria-modal="true" aria-label="Conversion preview"><div className="modal-header"><div><span className="step-label">CONVERSION PREVIEW</span><h2>Review before changing anything</h2><p>{plans.length} new `_fixed` output{plans.length === 1 ? "" : "s"} will be created next to the original files.</p></div><button className="close-button" onClick={onClose} aria-label="Close conversion preview">×</button></div><div className="plan-list">{plans.map((plan) => <article key={plan.outputPath}><strong>{plan.relativePath}</strong><span>Output: {plan.outputPath}</span><code>{plan.command}</code></article>)}</div><div className="modal-actions"><button className="subtle-button" onClick={onClose}>Back</button><button className="primary-button" onClick={onStart}>Convert locally</button></div></section></div>; }
function PrivacyCard() { return <aside className="privacy-card"><span className="shield">✦</span><div><strong>Local by design</strong><p>Analysis and conversions run on your PC. The web interface receives only the data that your local engine permits for this session.</p></div><div className="privacy-points"><span>127.0.0.1 only</span><span>No video uploads</span><span>Safe _fixed outputs</span></div></aside>; }
