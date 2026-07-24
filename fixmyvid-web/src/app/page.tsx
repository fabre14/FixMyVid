"use client";

import { FormEvent, useCallback, useEffect, useMemo, useState } from "react";

const ENGINE_URL = typeof window !== "undefined" && window.location.pathname.startsWith("/app")
  ? window.location.origin
  : "http://127.0.0.1:34873";
const TOKEN_KEY = "fixmyvid.local-engine-token";

type EngineHealth = { product: string; version: string; loopbackOnly: boolean; mediaLeavesThisComputer: boolean; ffprobeReady: boolean; ffmpegReady: boolean };
type PairingResponse = { clientToken: string; clientName: string };
type FolderResponse = { folders: string[] };
type Profile = { id: string; brand: string; family: string; name: string };
type ProfileResponse = { profiles: Profile[] };
type MediaItem = { filePath: string; relativePath: string; fileName: string; sizeGB: number; extension: string; container: string; durationSeconds: number | null; videoCodec: string; resolution: string; audioCodecs: string; subtitleCodecs: string; status: string; reasons: string[] | string; action: string; process: string; selectedConversionType: string };
type AnalysisResult = { profileId: string; profileName: string; items: MediaItem[] | MediaItem };
type ConversionPlan = { relativePath: string; outputPath: string; command: string };
type ConversionPreview = { plans: ConversionPlan[] | ConversionPlan };
type ConversionProgress = { index: number; total: number; path?: string; filePercent: number };
type ConversionResult = { converted: number; items: string[] | string };
type EngineJob = { id: string; operation: string; status: string; error?: string; result?: AnalysisResult | ConversionResult; progress?: ConversionProgress };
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
  const [code, setCode] = useState("");
  const [token, setToken] = useState<string | null>(() => typeof window === "undefined" ? null : window.localStorage.getItem(TOKEN_KEY));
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
  const [conversionQueue, setConversionQueue] = useState<MediaItem[]>([]);
  const [conversionPreview, setConversionPreview] = useState<ConversionPlan[] | null>(null);
  const [conversionJob, setConversionJob] = useState<EngineJob | null>(null);
  const [conversionMessage, setConversionMessage] = useState("");
  const [advancedQueue, setAdvancedQueue] = useState<MediaItem[]>([]);
  const [trackOptions, setTrackOptions] = useState<TrackOption[] | null>(null);
  const [advancedMessage, setAdvancedMessage] = useState("");
  const [subtitleBatch, setSubtitleBatch] = useState<{ uploadId: string; matches: SubtitleMatch[] } | null>(null);
  const [renamePreview, setRenamePreview] = useState<RenameEntry[] | null>(null);
  const [renameMessage, setRenameMessage] = useState("");
  const [seriesResults, setSeriesResults] = useState<SeriesResult[]>([]);
  const [selectedTvmazeShow, setSelectedTvmazeShow] = useState<SeriesResult | null>(null);
  const [settings, setSettings] = useState<LocalSettings | null>(null);
  const [settingsMessage, setSettingsMessage] = useState("");
  const [openSubtitleResults, setOpenSubtitleResults] = useState<OpenSubtitle[]>([]);
  const [openSubtitleMessage, setOpenSubtitleMessage] = useState("");

  const loadSettings = useCallback(async (clientToken: string) => {
    try { const result = await engineFetch<LocalSettings>("/v1/settings", { headers: { "X-FixMyVid-Engine-Token": clientToken } }); setSettings(result); }
    catch (error) { setSettingsMessage(error instanceof Error ? error.message : "Could not read local settings."); }
  }, []);

  const loadWorkspace = useCallback(async (clientToken: string) => {
    try {
      const headers = { "X-FixMyVid-Engine-Token": clientToken };
      const [folderData, profileData] = await Promise.all([
        engineFetch<FolderResponse>("/v1/folder-grants", { headers }),
        engineFetch<ProfileResponse>("/v1/profiles", { headers }),
      ]);
      setFolders(folderData.folders); setProfiles(profileData.profiles);
      setSelectedFolder((current) => current || folderData.folders[0] || "");
      setSelectedProfile((current) => profileData.profiles.some((profile) => profile.id === current) ? current : profileData.profiles[0]?.id || "");
      void loadSettings(clientToken);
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
          const result = job.result as AnalysisResult | undefined;
          const analyzedItems = asArray(result?.items);
          setItems(analyzedItems); setSelectedItem(analyzedItems[0] ?? null); setJobState("idle");
          setMessage(analyzedItems.length
            ? `Analysis complete. ${analyzedItems.length} media file${analyzedItems.length === 1 ? "" : "s"} inspected locally.`
            : `No supported video files were found in ${selectedFolder}. Check that this is the folder containing your videos and that Include subfolders is enabled.`);
          return;
        }
        if (job.status === "failed") throw new Error(job.error || "Local analysis failed.");
      }
      throw new Error("The analysis is taking longer than expected. The local engine is still safe to keep open.");
    } catch (error) { setJobState("failed"); setMessage(error instanceof Error ? error.message : "Analysis failed."); }
    finally { setIsBusy(false); }
  }

  function addToConversionQueue(item: MediaItem) {
    if (!item.selectedConversionType || item.selectedConversionType === "NONE") { setConversionMessage("This file has no safe automatic conversion for the selected profile."); return; }
    setConversionQueue((queue) => queue.some((queued) => queued.filePath === item.filePath) ? queue : [...queue, item]);
  }

  async function previewConversions() {
    if (!token || !selectedFolder || !selectedProfile || conversionQueue.length === 0) return;
    setIsBusy(true); setConversionMessage("Building a local conversion preview…");
    try {
      const response = await engineFetch<ConversionPreview>("/v1/conversion-preview", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ folder: selectedFolder, filePaths: conversionQueue.map((item) => item.filePath), profileId: selectedProfile }) });
      const plans = asArray(response.plans); setConversionPreview(plans); setConversionMessage(`${plans.length} safe conversion plan${plans.length === 1 ? "" : "s"} ready for review.`);
    } catch (error) { setConversionMessage(error instanceof Error ? error.message : "Could not build the conversion preview."); }
    finally { setIsBusy(false); }
  }

  async function startConversions() {
    if (!token || !selectedFolder || !selectedProfile || conversionQueue.length === 0) return;
    if (!window.confirm(`Convert ${conversionQueue.length} file${conversionQueue.length === 1 ? "" : "s"} locally? Original files will remain unchanged and new _fixed outputs will be created.`)) return;
    setIsBusy(true); setConversionPreview(null); setConversionMessage("Starting the local conversion queue…");
    try {
      const headers = { "X-FixMyVid-Engine-Token": token };
      const accepted = await engineFetch<{ jobId: string }>("/v1/conversions", { method: "POST", headers, body: JSON.stringify({ folder: selectedFolder, filePaths: conversionQueue.map((item) => item.filePath), profileId: selectedProfile }) });
      for (let attempt = 0; attempt < 7200; attempt++) {
        await wait(700);
        const job = await engineFetch<EngineJob>(`/v1/jobs/${accepted.jobId}`, { headers });
        setConversionJob(job);
        if (job.status === "completed") { const result = job.result as ConversionResult | undefined; const count = result?.converted ?? conversionQueue.length; setConversionQueue([]); setConversionMessage(`Conversion complete. ${count} new _fixed file${count === 1 ? "" : "s"} created; originals were not changed.`); return; }
        if (job.status === "cancelled") { setConversionMessage("Conversion cancelled. Completed _fixed files were kept; originals remain unchanged."); return; }
        if (job.status === "failed") throw new Error(job.error || "Local conversion failed.");
      }
      throw new Error("The conversion is still running locally. Keep the launcher open and check back shortly.");
    } catch (error) { setConversionMessage(error instanceof Error ? error.message : "Conversion failed."); }
    finally { setIsBusy(false); }
  }

  async function cancelConversion() {
    if (!token || !conversionJob?.id) return;
    try { await engineFetch(`/v1/jobs/${conversionJob.id}`, { method: "DELETE", headers: { "X-FixMyVid-Engine-Token": token } }); setConversionMessage("Cancellation requested. The engine will safely stop the queue."); }
    catch (error) { setConversionMessage(error instanceof Error ? error.message : "Could not request cancellation."); }
  }

  function addToAdvancedQueue(item: MediaItem) {
    setAdvancedQueue((queue) => queue.some((queued) => queued.filePath === item.filePath) ? queue : [...queue, item]);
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
    setIsBusy(true); setAdvancedMessage("Starting the local advanced action…");
    try {
      const headers = { "X-FixMyVid-Engine-Token": token };
      const accepted = await engineFetch<{ jobId: string }>(path, { method: "POST", headers, body: JSON.stringify(payload) });
      for (let attempt = 0; attempt < 7200; attempt++) {
        await wait(700);
        const job = await engineFetch<EngineJob>(`/v1/jobs/${accepted.jobId}`, { headers });
        if (job.status === "completed") { const result = job.result as ConversionResult | undefined; const completed = result?.converted ?? (job.result as { completed?: number } | undefined)?.completed ?? advancedQueue.length; setAdvancedMessage(`Advanced action complete. ${completed} new _fixed output${completed === 1 ? "" : "s"} created; originals remain unchanged.`); return; }
        if (job.status === "cancelled") { setAdvancedMessage("The local action was cancelled. Original files remain unchanged."); return; }
        if (job.status === "failed") throw new Error(job.error || "The local advanced action failed.");
      }
      throw new Error("The local action is still running. Keep Fix My Vid Local open and check back shortly.");
    } catch (error) { setAdvancedMessage(error instanceof Error ? error.message : "The local advanced action failed."); }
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
    setIsBusy(true); setRenameMessage("Applying the local rename plan…");
    try { const headers = { "X-FixMyVid-Engine-Token": token }; const accepted = await engineFetch<{ jobId: string }>("/v1/rename/manual-apply", { method: "POST", headers, body: JSON.stringify({ folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), seriesName, renameFormat }) }); for (let i = 0; i < 7200; i++) { await wait(700); const job = await engineFetch<EngineJob>(`/v1/jobs/${accepted.jobId}`, { headers }); if (job.status === "completed") { setRenameMessage("Rename complete. Refresh the library to see the new names."); setRenamePreview(null); return; } if (job.status === "failed") throw new Error(job.error || "Rename failed."); } throw new Error("Rename is still running locally."); }
    catch (error) { setRenameMessage(error instanceof Error ? error.message : "Rename failed."); }
    finally { setIsBusy(false); }
  }

  async function searchTvmaze(seriesName: string) {
    if (!token) return; setIsBusy(true); setRenameMessage("Searching TVmaze…");
    try { const result = await engineFetch<SeriesSearch>("/v1/rename/series-search", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ provider: "TVmaze", seriesName }) }); setSeriesResults(asArray(result.shows)); setRenameMessage("Choose a TVmaze result to preview episode titles."); }
    catch (error) { setRenameMessage(error instanceof Error ? error.message : "TVmaze search failed."); }
    finally { setIsBusy(false); }
  }

  async function previewTvmazeRename(seriesName: string, showId: string) {
    if (!token || !selectedFolder) return; setIsBusy(true); setRenameMessage("Loading TVmaze episode titles and checking rename collisions…");
    try { const result = await engineFetch<RenamePreview>("/v1/rename/online-preview", { method: "POST", headers: { "X-FixMyVid-Engine-Token": token }, body: JSON.stringify({ folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), seriesName, provider: "TVmaze", providerShowId: showId }) }); setRenamePreview(asArray(result.entries)); setSelectedTvmazeShow({ id: showId, name: seriesName }); }
    catch (error) { setRenameMessage(error instanceof Error ? error.message : "Could not build the TVmaze rename preview."); }
    finally { setIsBusy(false); }
  }

  async function applyTvmazeRename() {
    if (!token || !selectedFolder || !selectedTvmazeShow || !window.confirm("Apply the reviewed TVmaze rename plan? Matching subtitle and metadata sidecars will be renamed safely too.")) return;
    setIsBusy(true); setRenameMessage("Applying the TVmaze rename plan locally…");
    try { const headers = { "X-FixMyVid-Engine-Token": token }; const accepted = await engineFetch<{ jobId: string }>("/v1/rename/online-apply", { method: "POST", headers, body: JSON.stringify({ folder: selectedFolder, filePaths: advancedQueue.map((item) => item.filePath), seriesName: selectedTvmazeShow.name, provider: "TVmaze", providerShowId: selectedTvmazeShow.id }) }); for (let i = 0; i < 7200; i++) { await wait(700); const job = await engineFetch<EngineJob>(`/v1/jobs/${accepted.jobId}`, { headers }); if (job.status === "completed") { setRenameMessage("TVmaze rename complete. Refresh the library to see the new names."); setRenamePreview(null); return; } if (job.status === "failed") throw new Error(job.error || "TVmaze rename failed."); } throw new Error("TVmaze rename is still running locally."); }
    catch (error) { setRenameMessage(error instanceof Error ? error.message : "TVmaze rename failed."); }
    finally { setIsBusy(false); }
  }

  const visibleItems = useMemo(() => filter === "all" ? items : items.filter((item) => categoryFor(item) === filter), [items, filter]);
  const stats = useMemo(() => ({ all: items.length, compatible: items.filter((item) => categoryFor(item) === "compatible").length, attention: items.filter((item) => categoryFor(item) === "attention").length, error: items.filter((item) => categoryFor(item) === "error").length }), [items]);
  const isPaired = Boolean(token); const engineAvailable = Boolean(health);

  return <main className="shell">
    <nav className="topbar"><div className="brand"><span className="brand-mark">▶</span><span>FIX MY VID</span><small>LOCAL WEB</small></div><div className={`status-pill ${engineAvailable ? "online" : "offline"}`}><i />{engineAvailable ? "Local engine online" : "Engine unavailable"}</div></nav>
    {!isPaired ? <PairingView engineAvailable={engineAvailable} code={code} isBusy={isBusy} message={message} onCode={(value) => setCode(value.replace(/\D/g, "").slice(0, 6))} onPair={pair} onCheck={() => void connect(token)} /> :
      <Workspace health={health} folders={folders} profiles={profiles} selectedFolder={selectedFolder} selectedProfile={selectedProfile} includeSubfolders={includeSubfolders} items={visibleItems} selectedItem={selectedItem} filter={filter} stats={stats} message={message} jobState={jobState} isBusy={isBusy} conversionQueue={conversionQueue} conversionJob={conversionJob} conversionMessage={conversionMessage} advancedQueue={advancedQueue} trackOptions={trackOptions} advancedMessage={advancedMessage} subtitleBatch={subtitleBatch} renamePreview={renamePreview} renameMessage={renameMessage} seriesResults={seriesResults} hasTvmazePreview={Boolean(selectedTvmazeShow)} settings={settings} settingsMessage={settingsMessage} openSubtitleResults={openSubtitleResults} openSubtitleMessage={openSubtitleMessage} onSearchOpenSubtitles={searchOpenSubtitles} onDownloadOpenSubtitle={downloadOpenSubtitle} onSaveSettings={saveSettings} onFolder={setSelectedFolder} onProfile={setSelectedProfile} onIncludeSubfolders={setIncludeSubfolders} onFilter={setFilter} onAnalyze={() => void runAnalysis()} onSelect={setSelectedItem} onQueue={addToConversionQueue} onRemoveFromQueue={(filePath) => setConversionQueue((queue) => queue.filter((item) => item.filePath !== filePath))} onPreview={() => void previewConversions()} onCancelConversion={() => void cancelConversion()} onAddAdvanced={addToAdvancedQueue} onRemoveAdvanced={(filePath) => setAdvancedQueue((queue) => queue.filter((item) => item.filePath !== filePath))} onInspectTracks={() => void inspectTracks()} onApplyTracks={applyTracks} onApplyLanguageProfile={applyLanguageProfile} onEmbedSingleSrt={embedSingleSrt} onPreviewBatchSrt={previewBatchSrt} onEmbedBatchSrt={embedBatchSrt} onExtractSubtitles={extractSubtitles} onPreviewManualRename={previewManualRename} onApplyManualRename={applyManualRename} onSearchTvmaze={searchTvmaze} onPreviewTvmazeRename={previewTvmazeRename} onApplyTvmazeRename={applyTvmazeRename} onRefresh={() => { if (token) void loadWorkspace(token); }} />}
    {conversionPreview && <ConversionPreviewDialog plans={conversionPreview} onClose={() => setConversionPreview(null)} onStart={() => void startConversions()} />}
  </main>;
}

function PairingView({ engineAvailable, code, isBusy, message, onCode, onPair, onCheck }: { engineAvailable: boolean; code: string; isBusy: boolean; message: string; onCode: (value: string) => void; onPair: (event: FormEvent<HTMLFormElement>) => void; onCheck: () => void }) {
  return <><section className="hero"><div className="eyebrow">LOCAL-FIRST MEDIA TOOLS</div><h1>Your videos stay exactly where they are.</h1><p>Connect this browser to Fix My Vid Local to inspect and prepare your media library without uploading a single video.</p></section><section className="flow" aria-label="Local engine pairing"><article className={`step ${engineAvailable ? "complete" : "active"}`}><div className="step-number">{engineAvailable ? "✓" : "1"}</div><div><span className="step-label">STEP 01</span><h2>Open Fix My Vid Local</h2><p>{message}</p></div><button className="subtle-button" onClick={onCheck} disabled={isBusy}>Check connection</button></article><article className={`step ${engineAvailable ? "active" : "disabled"}`}><div className="step-number">2</div><div className="step-content"><span className="step-label">STEP 02</span><h2>Pair this browser</h2><p>Enter the one-time code shown by the local launcher. You will not need it again while that launcher stays open.</p><form className="pair-form" onSubmit={onPair}><input aria-label="Six digit pairing code" inputMode="numeric" autoComplete="one-time-code" maxLength={6} placeholder="000000" value={code} disabled={!engineAvailable || isBusy} onChange={(event) => onCode(event.target.value)} /><button className="primary-button" type="submit" disabled={!engineAvailable || code.length !== 6 || isBusy}>{isBusy ? "Pairing…" : "Pair browser"}</button></form></div></article></section><PrivacyCard /></>;
}

function Workspace(props: { health: EngineHealth | null; folders: string[]; profiles: Profile[]; selectedFolder: string; selectedProfile: string; includeSubfolders: boolean; items: MediaItem[]; selectedItem: MediaItem | null; filter: "all" | "compatible" | "attention" | "error"; stats: Record<"all" | "compatible" | "attention" | "error", number>; message: string; jobState: "idle" | "running" | "failed"; isBusy: boolean; conversionQueue: MediaItem[]; conversionJob: EngineJob | null; conversionMessage: string; advancedQueue: MediaItem[]; trackOptions: TrackOption[] | null; advancedMessage: string; subtitleBatch: { uploadId: string; matches: SubtitleMatch[] } | null; renamePreview: RenameEntry[] | null; renameMessage: string; seriesResults: SeriesResult[]; hasTvmazePreview: boolean; settings: LocalSettings | null; settingsMessage: string; openSubtitleResults: OpenSubtitle[]; openSubtitleMessage: string; onSearchOpenSubtitles: (item: MediaItem, language: string) => void; onDownloadOpenSubtitle: (item: MediaItem, subtitle: OpenSubtitle) => void; onSaveSettings: (settings: { ffmpegPath: string; ffprobePath: string; postConversionValidation: boolean; openSubtitlesApiKey: string; clearOpenSubtitlesApiKey: boolean }) => void; onApplyTvmazeRename: () => void; onPreviewManualRename: (seriesName: string, renameFormat: string) => void; onApplyManualRename: (seriesName: string, renameFormat: string) => void; onSearchTvmaze: (seriesName: string) => void; onPreviewTvmazeRename: (seriesName: string, showId: string) => void; onFolder: (value: string) => void; onProfile: (value: string) => void; onIncludeSubfolders: (value: boolean) => void; onFilter: (value: "all" | "compatible" | "attention" | "error") => void; onAnalyze: () => void; onSelect: (item: MediaItem) => void; onQueue: (item: MediaItem) => void; onRemoveFromQueue: (filePath: string) => void; onPreview: () => void; onCancelConversion: () => void; onAddAdvanced: (item: MediaItem) => void; onRemoveAdvanced: (filePath: string) => void; onInspectTracks: () => void; onApplyTracks: (video: number[], audio: number[], subtitles: number[], convertAudio: boolean, convertVideo: boolean) => void; onApplyLanguageProfile: (settings: LanguageProfileSettings) => void; onEmbedSingleSrt: (file: File, language: string, replace: boolean) => void; onPreviewBatchSrt: (files: File[]) => void; onEmbedBatchSrt: (language: string, replace: boolean) => void; onExtractSubtitles: (positions: number[], convertToSrt: boolean) => void; onRefresh: () => void }) {
  const ready = Boolean(props.selectedFolder && props.selectedProfile && props.health?.ffprobeReady);
  const [workspaceView, setWorkspaceView] = useState<WorkspaceView>("library");
  const navigation: Array<{ id: WorkspaceView; label: string; count?: number }> = [
    { id: "library", label: "Library" },
    { id: "convert", label: "Convert", count: props.conversionQueue.length },
    { id: "media", label: "Media tools", count: props.advancedQueue.length },
    { id: "subtitles", label: "Subtitles" },
    { id: "rename", label: "Rename" },
    { id: "settings", label: "Settings" },
  ];
  return <>
    <section className="workspace-heading"><div><div className="eyebrow">LOCAL ANALYSIS WORKSPACE</div><h1>Understand your library at a glance.</h1><p>{props.message}</p></div><button className="subtle-button" onClick={props.onRefresh} disabled={props.isBusy}>Refresh libraries</button></section>
    <nav className="workspace-nav" aria-label="Workspace sections">{navigation.map((item) => <button key={item.id} className={workspaceView === item.id ? "active" : ""} onClick={() => setWorkspaceView(item.id)}>{item.label}{item.count ? <span>{item.count}</span> : null}</button>)}</nav>
    <div className={`workspace-body view-${workspaceView}`}>
    {(!props.health?.ffprobeReady || !props.health?.ffmpegReady) && <ToolSetupPanel key={`${props.settings?.ffmpegPath ?? ""}|${props.settings?.ffprobePath ?? ""}`} settings={props.settings} busy={props.isBusy} onSave={props.onSaveSettings} />}
    <section className="control-panel"><label>Granted library<select value={props.selectedFolder} onChange={(event) => props.onFolder(event.target.value)} disabled={!props.folders.length}><option value="">{props.folders.length ? "Choose a library" : "No granted folders"}</option>{props.folders.map((folder) => <option key={folder} value={folder}>{folder}</option>)}</select></label><label>Playback profile<select value={props.selectedProfile} onChange={(event) => props.onProfile(event.target.value)} disabled={!props.profiles.length}>{props.profiles.map((profile) => <option key={profile.id} value={profile.id}>{profile.name}</option>)}</select></label><label className="check-label"><input type="checkbox" checked={props.includeSubfolders} onChange={(event) => props.onIncludeSubfolders(event.target.checked)} />Include subfolders</label><button className="primary-button analyze-button" onClick={props.onAnalyze} disabled={!ready || props.isBusy}>{props.jobState === "running" ? "Analysing locally…" : "Analyse library"}</button>{!props.health?.ffprobeReady && <div className="inline-warning">FFprobe is required before analysis can start.</div>}</section>
    <ConversionQueue queue={props.conversionQueue} job={props.conversionJob} message={props.conversionMessage} busy={props.isBusy} ffmpegReady={Boolean(props.health?.ffmpegReady)} onRemove={props.onRemoveFromQueue} onPreview={props.onPreview} onCancel={props.onCancelConversion} />
    <AdvancedActions key={props.trackOptions?.map((track) => `${track.type}-${track.position}`).join("|") ?? "no-tracks"} queue={props.advancedQueue} trackOptions={props.trackOptions} message={props.advancedMessage} busy={props.isBusy} ffmpegReady={Boolean(props.health?.ffmpegReady)} onRemove={props.onRemoveAdvanced} onInspectTracks={props.onInspectTracks} onApplyTracks={props.onApplyTracks} onApplyLanguageProfile={props.onApplyLanguageProfile} />
    <SubtitleActions key={props.trackOptions?.filter((track) => track.type === "subtitle").map((track) => track.position).join("|") ?? "no-subtitles"} queue={props.advancedQueue} trackOptions={props.trackOptions} batch={props.subtitleBatch} busy={props.isBusy} ffmpegReady={Boolean(props.health?.ffmpegReady)} onEmbedSingle={props.onEmbedSingleSrt} onPreviewBatch={props.onPreviewBatchSrt} onEmbedBatch={props.onEmbedBatchSrt} onExtract={props.onExtractSubtitles} />
    <SettingsPanel key={String(props.settings?.postConversionValidation ?? false)} settings={props.settings} message={props.settingsMessage} busy={props.isBusy} onSave={props.onSaveSettings} />\n    <OpenSubtitlesPanel item={props.selectedItem} results={props.openSubtitleResults} message={props.openSubtitleMessage} busy={props.isBusy} hasApiKey={Boolean(props.settings?.hasOpenSubtitlesApiKey)} onSearch={props.onSearchOpenSubtitles} onDownload={props.onDownloadOpenSubtitle} />\n    <RenameActions queue={props.advancedQueue} preview={props.renamePreview} message={props.renameMessage} seriesResults={props.seriesResults} busy={props.isBusy} onPreviewManual={props.onPreviewManualRename} onApplyManual={props.onApplyManualRename} onSearchTvmaze={props.onSearchTvmaze} onPreviewTvmaze={props.onPreviewTvmazeRename} hasTvmazePreview={props.hasTvmazePreview} onApplyTvmaze={props.onApplyTvmazeRename} />
    <section className="stat-grid">{(["all", "compatible", "attention", "error"] as const).map((key) => <button key={key} className={`stat ${key} ${props.filter === key ? "selected" : ""}`} onClick={() => props.onFilter(key)}><span>{key === "all" ? "FILES" : key === "attention" ? "NEEDS ATTENTION" : key.toUpperCase()}</span><strong>{props.stats[key]}</strong></button>)}</section>
    <section className="results-layout"><div className="results-card"><div className="section-title"><div><span className="step-label">COMPATIBILITY RESULTS</span><h2>{props.items.length ? `${props.items.length} visible file${props.items.length === 1 ? "" : "s"}` : "No analysis results yet"}</h2></div>{props.jobState === "running" && <div className="scan-indicator"><i />Scanning</div>}</div>{props.items.length ? <div className="result-table" role="table"><div className="result-row header" role="row"><span>File</span><span>Video</span><span>Audio / subtitles</span><span>Status</span></div>{props.items.map((item) => <button key={item.filePath} className={`result-row ${props.selectedItem?.filePath === item.filePath ? "active" : ""}`} onClick={() => props.onSelect(item)}><span className="file-cell"><strong>{item.relativePath || item.fileName}</strong><small>{item.resolution || "Unknown resolution"} · {durationLabel(item.durationSeconds)} · {item.sizeGB ? `${item.sizeGB} GB` : "—"}</small></span><span>{item.videoCodec || "Unknown"}</span><span>{[item.audioCodecs, item.subtitleCodecs].filter(Boolean).join(" · ") || "—"}</span><span><b className={`status-tag ${categoryFor(item)}`}>{statusLabel(item)}</b></span></button>)}</div> : <div className="empty-results">{props.jobState === "running" ? "The local engine is reading your media metadata. This may take a moment for large libraries." : "Choose a granted library and run an analysis. Nothing is uploaded or modified."}</div>}</div><DetailPanel item={props.selectedItem} queued={props.conversionQueue.some((queued) => queued.filePath === props.selectedItem?.filePath)} advancedQueued={props.advancedQueue.some((queued) => queued.filePath === props.selectedItem?.filePath)} onQueue={props.onQueue} onAddAdvanced={props.onAddAdvanced} /></section>
    <PrivacyCard />
    </div>
  </>;
}

function DetailPanel({ item, queued, advancedQueued, onQueue, onAddAdvanced }: { item: MediaItem | null; queued: boolean; advancedQueued: boolean; onQueue: (item: MediaItem) => void; onAddAdvanced: (item: MediaItem) => void }) { if (!item) return <aside className="detail-card empty-detail"><span className="step-label">SELECTED FILE</span><h2>Pick a result</h2><p>Select any row to inspect codecs, compatibility notes and the recommended action.</p></aside>; const reasons = reasonsFor(item); const canConvert = Boolean(item.selectedConversionType && item.selectedConversionType !== "NONE"); return <aside className="detail-card"><span className="step-label">SELECTED FILE</span><h2>{item.fileName}</h2><div className="detail-status"><b className={`status-tag ${categoryFor(item)}`}>{statusLabel(item)}</b><span>{item.status}</span></div><dl><div><dt>Container</dt><dd>{item.container || item.extension || "—"}</dd></div><div><dt>Video</dt><dd>{item.videoCodec || "—"} {item.resolution ? `· ${item.resolution}` : ""}</dd></div><div><dt>Audio</dt><dd>{item.audioCodecs || "—"}</dd></div><div><dt>Subtitles</dt><dd>{item.subtitleCodecs || "None"}</dd></div></dl><h3>Recommended action</h3><p className="action-copy">{item.action || "No action recommended."}</p>{canConvert && <button className="queue-button" onClick={() => onQueue(item)} disabled={queued}>{queued ? "Added to conversion queue" : "Add to conversion preview"}</button>}<button className="queue-button secondary-queue" onClick={() => onAddAdvanced(item)} disabled={advancedQueued}>{advancedQueued ? "Added to advanced selection" : "Add to advanced actions"}</button>{reasons.length > 0 && <><h3>Review notes</h3><ul className="reason-list">{reasons.map((reason) => <li key={reason}>{reason}</li>)}</ul></>}</aside>; }

function OpenSubtitlesPanel({ item, results, message, busy, hasApiKey, onSearch, onDownload }: { item: MediaItem | null; results: OpenSubtitle[]; message: string; busy: boolean; hasApiKey: boolean; onSearch: (item: MediaItem, language: string) => void; onDownload: (item: MediaItem, subtitle: OpenSubtitle) => void }) { const [language, setLanguage] = useState("eng"); return <section className="opensubs-panel"><div><span className="step-label">OPENSUBTITLES</span><h2>Find an SRT for the selected file</h2><p>{message || (hasApiKey ? "Search uses your personal key through the local engine." : "Add your personal OpenSubtitles API key in Local Settings first.")}</p></div><div className="opensubs-controls"><select value={language} onChange={(event) => setLanguage(event.target.value)}><option value="eng">English</option><option value="spa">Spanish</option></select><button className="subtle-button" disabled={!item || !hasApiKey || busy} onClick={() => item && onSearch(item, language)}>Search selected file</button></div>{results.length > 0 && <div className="opensubs-results">{results.map((subtitle) => <article key={subtitle.fileId}><strong>{subtitle.release || subtitle.fileName}</strong><span>{subtitle.hashMatch ? "Hash match" : subtitle.matchMode} · {subtitle.downloads} downloads · {subtitle.rating}</span><button className="primary-button" disabled={!item || busy} onClick={() => item && onDownload(item, subtitle)}>Download SRT locally</button></article>)}</div>}</section>; }

function ToolSetupPanel({ settings, busy, onSave }: { settings: LocalSettings | null; busy: boolean; onSave: (settings: { ffmpegPath: string; ffprobePath: string; postConversionValidation: boolean; openSubtitlesApiKey: string; clearOpenSubtitlesApiKey: boolean }) => void }) {
  const [ffmpegPath, setFfmpegPath] = useState(settings?.ffmpegPath ?? ""); const [ffprobePath, setFfprobePath] = useState(settings?.ffprobePath ?? "");
  const save = () => onSave({ ffmpegPath, ffprobePath, postConversionValidation: settings?.postConversionValidation ?? false, openSubtitlesApiKey: "", clearOpenSubtitlesApiKey: false });
  return <section className="tool-setup"><div><span className="step-label">ONE-TIME LOCAL SETUP</span><h2>Enable local media tools</h2><p>Fix My Vid needs the free FFmpeg tools on this computer: FFprobe reads media details and FFmpeg creates safe new outputs. Nothing is uploaded or installed automatically.</p></div><ol><li><a href="https://ffmpeg.org/download.html" target="_blank" rel="noreferrer">Download FFmpeg from its official site</a> or use the installation method you trust.</li><li>Paste the full paths to <code>ffmpeg.exe</code> and <code>ffprobe.exe</code> below. They usually live in the same <code>bin</code> folder.</li><li>Save once. The paired local engine checks the paths immediately.</li></ol><div className="tool-paths"><label>FFmpeg executable<input value={ffmpegPath} onChange={(event) => setFfmpegPath(event.target.value)} placeholder="C:\\Tools\\ffmpeg\\bin\\ffmpeg.exe" /></label><label>FFprobe executable<input value={ffprobePath} onChange={(event) => setFfprobePath(event.target.value)} placeholder="C:\\Tools\\ffmpeg\\bin\\ffprobe.exe" /></label><button className="primary-button" disabled={busy || !ffmpegPath.trim() || !ffprobePath.trim()} onClick={save}>{busy ? "Checking…" : "Save and check tools"}</button></div><p className="tool-note">If you installed FFmpeg with WinGet, Fix My Vid normally detects it automatically. These paths are saved only for your Windows user.</p></section>;
}

function SettingsPanel({ settings, message, busy, onSave }: { settings: LocalSettings | null; message: string; busy: boolean; onSave: (settings: { ffmpegPath: string; ffprobePath: string; postConversionValidation: boolean; openSubtitlesApiKey: string; clearOpenSubtitlesApiKey: boolean }) => void }) { const [key, setKey] = useState(""); const [validation, setValidation] = useState(settings?.postConversionValidation ?? false); const payload = (clear = false) => ({ ffmpegPath: settings?.ffmpegPath ?? "", ffprobePath: settings?.ffprobePath ?? "", postConversionValidation: validation, openSubtitlesApiKey: clear ? "" : key, clearOpenSubtitlesApiKey: clear }); return <section className="settings-panel"><div><span className="step-label">LOCAL SETTINGS</span><h2>Diagnostics & credentials</h2><p>{message || "Settings are stored locally by the paired engine. API keys never return to the browser."}</p></div><div className="settings-grid"><div><strong>FFmpeg</strong><span>{settings?.ffmpegDetected || "Checking local engine…"}</span></div><div><strong>FFprobe</strong><span>{settings?.ffprobeDetected || "Checking local engine…"}</span></div><label><input type="checkbox" checked={validation} onChange={(event) => setValidation(event.target.checked)} />Validate outputs with FFprobe after conversion</label><label>OpenSubtitles API key<input type="password" placeholder={settings?.hasOpenSubtitlesApiKey ? "A key is stored locally" : "Paste your personal key"} value={key} onChange={(event) => setKey(event.target.value)} /></label><div className="settings-buttons"><button className="primary-button" disabled={busy} onClick={() => onSave(payload())}>Save local settings</button><button className="subtle-button" disabled={busy || !settings?.hasOpenSubtitlesApiKey} onClick={() => { setKey(""); onSave(payload(true)); }}>Remove stored key</button></div></div></section>; }

function RenameActions({ queue, preview, message, seriesResults, busy, onPreviewManual, onApplyManual, onSearchTvmaze, onPreviewTvmaze, hasTvmazePreview, onApplyTvmaze }: { queue: MediaItem[]; preview: RenameEntry[] | null; message: string; seriesResults: SeriesResult[]; busy: boolean; onPreviewManual: (seriesName: string, format: string) => void; onApplyManual: (seriesName: string, format: string) => void; onSearchTvmaze: (seriesName: string) => void; onPreviewTvmaze: (seriesName: string, showId: string) => void; hasTvmazePreview: boolean; onApplyTvmaze: () => void }) { const [seriesName, setSeriesName] = useState(""); const [format, setFormat] = useState("NumberAndFileTitle"); return <section className="rename-actions"><div><span className="step-label">EPISODE RENAME</span><h2>Preview names before changing them</h2><p>{message || "Use the advanced selection to build a local, collision-safe rename plan."}</p></div><div className="rename-controls"><label>Series name<input value={seriesName} placeholder="Series name" onChange={(event) => setSeriesName(event.target.value)} /></label><label>Format<select value={format} onChange={(event) => setFormat(event.target.value)}><option value="NumberAndFileTitle">Series - S01E01 - episode title</option><option value="NumberOnly">Series - S01E01</option><option value="FileTitleOnly">Series - episode title</option></select></label><button className="subtle-button" disabled={!queue.length || !seriesName.trim() || busy} onClick={() => onPreviewManual(seriesName, format)}>Preview manual rename</button><button className="subtle-button" disabled={!seriesName.trim() || busy} onClick={() => onSearchTvmaze(seriesName)}>Search TVmaze</button></div>{seriesResults.length > 0 && <div className="series-results">{seriesResults.map((show) => <button key={show.id} onClick={() => onPreviewTvmaze(show.name || seriesName, show.id)}><strong>{show.name}</strong><span>{[show.year, show.country].filter(Boolean).join(" · ") || "TVmaze"}</span></button>)}</div>}{preview && <div className="rename-preview">{preview.map((entry) => <div key={entry.sourcePath}><span>{entry.sourceName}</span><b>{entry.targetName || entry.status}</b></div>)}</div>}<button className="primary-button" disabled={!preview?.some((entry) => entry.status === "Ready") || !seriesName.trim() || busy} onClick={() => onApplyManual(seriesName, format)}>Apply reviewed manual rename</button>{hasTvmazePreview && <button className="primary-button" disabled={!preview?.some((entry) => entry.status === "Ready") || busy} onClick={onApplyTvmaze}>Apply reviewed TVmaze rename</button>}</section>; }

function SubtitleActions({ queue, trackOptions, batch, busy, ffmpegReady, onEmbedSingle, onPreviewBatch, onEmbedBatch, onExtract }: { queue: MediaItem[]; trackOptions: TrackOption[] | null; batch: { uploadId: string; matches: SubtitleMatch[] } | null; busy: boolean; ffmpegReady: boolean; onEmbedSingle: (file: File, language: string, replace: boolean) => void; onPreviewBatch: (files: File[]) => void; onEmbedBatch: (language: string, replace: boolean) => void; onExtract: (positions: number[], convertToSrt: boolean) => void }) {
  const [single, setSingle] = useState<File | null>(null); const [batchFiles, setBatchFiles] = useState<File[]>([]); const [language, setLanguage] = useState("eng"); const [replace, setReplace] = useState(false); const [convertToSrt, setConvertToSrt] = useState(false); const [selectedPositions, setSelectedPositions] = useState<Record<number, boolean>>(() => Object.fromEntries((trackOptions ?? []).filter((track) => track.type === "subtitle").map((track) => [track.position, true])));
  const subtitleTracks = (trackOptions ?? []).filter((track) => track.type === "subtitle");
  const matched = batch?.matches.filter((match) => match.srtPath).length ?? 0;
  return <section className="subtitle-actions"><div><span className="step-label">SUBTITLES</span><h2>Embed, match or extract locally</h2><p>SRT files chosen here are sent only to your paired local engine, kept in a temporary local folder and deleted when the launcher stops.</p></div><div className="subtitle-grid"><article><h3>Embed one SRT</h3><input type="file" accept=".srt" onChange={(event) => setSingle(event.target.files?.[0] ?? null)} /><label>Language<select value={language} onChange={(event) => setLanguage(event.target.value)}><option value="eng">English</option><option value="spa">Spanish</option><option value="und">Undetermined</option></select></label><label><input type="checkbox" checked={replace} onChange={(event) => setReplace(event.target.checked)} />Replace existing subtitles</label><button className="primary-button" disabled={!queue.length || !single || busy || !ffmpegReady} onClick={() => single && onEmbedSingle(single, language, replace)}>Embed SRT locally</button></article><article><h3>Match batch SRT files</h3><input type="file" accept=".srt" multiple onChange={(event) => setBatchFiles(Array.from(event.target.files ?? []))} /><p>Select all episode SRT files from one folder, then review the safe matches before embedding.</p><button className="subtle-button" disabled={!queue.length || !batchFiles.length || busy || !ffmpegReady} onClick={() => onPreviewBatch(batchFiles)}>Preview batch matches</button>{batch && <div className="match-summary"><strong>{matched} safe match{matched === 1 ? "" : "es"}</strong>{batch.matches.map((match) => <span key={match.filePath}>{match.relativePath}: {match.srtPath ? "matched" : match.status}</span>)}</div>}<button className="primary-button" disabled={!batch || matched === 0 || busy || !ffmpegReady} onClick={() => onEmbedBatch(language, replace)}>Embed safe batch matches</button></article><article><h3>Extract subtitle tracks</h3>{subtitleTracks.length ? subtitleTracks.map((track) => <label key={track.position}><input type="checkbox" checked={Boolean(selectedPositions[track.position])} onChange={() => setSelectedPositions((current) => ({ ...current, [track.position]: !current[track.position] }))} />{track.label}</label>) : <p>Inspect media tracks above first to choose subtitle positions.</p>}<label><input type="checkbox" checked={convertToSrt} onChange={(event) => setConvertToSrt(event.target.checked)} />Convert text subtitles to SRT when possible</label><button className="primary-button" disabled={!queue.length || !subtitleTracks.some((track) => selectedPositions[track.position]) || busy || !ffmpegReady} onClick={() => onExtract(subtitleTracks.filter((track) => selectedPositions[track.position]).map((track) => track.position), convertToSrt)}>Extract selected subtitles</button></article></div></section>;
}

function AdvancedActions({ queue, trackOptions, message, busy, ffmpegReady, onRemove, onInspectTracks, onApplyTracks, onApplyLanguageProfile }: { queue: MediaItem[]; trackOptions: TrackOption[] | null; message: string; busy: boolean; ffmpegReady: boolean; onRemove: (filePath: string) => void; onInspectTracks: () => void; onApplyTracks: (video: number[], audio: number[], subtitles: number[], convertAudio: boolean, convertVideo: boolean) => void; onApplyLanguageProfile: (settings: LanguageProfileSettings) => void }) {
  const [selectedTracks, setSelectedTracks] = useState<Record<string, boolean>>(() => Object.fromEntries((trackOptions ?? []).map((track) => [`${track.type}-${track.position}`, true])));
  const [convertAudio, setConvertAudio] = useState(false); const [convertVideo, setConvertVideo] = useState(false);
  const [spanishAudio, setSpanishAudio] = useState(true); const [englishAudio, setEnglishAudio] = useState(false); const [otherAudio, setOtherAudio] = useState(false); const [bestAudio, setBestAudio] = useState(true);
  const [subtitleMode, setSubtitleMode] = useState<"remove" | "all" | "selected">("remove"); const [spanishSubs, setSpanishSubs] = useState(false); const [englishSubs, setEnglishSubs] = useState(false); const [otherSubs, setOtherSubs] = useState(false);
  const tracksOf = (type: TrackOption["type"]) => (trackOptions ?? []).filter((track) => track.type === type);
  const toggleTrack = (track: TrackOption) => setSelectedTracks((current) => ({ ...current, [`${track.type}-${track.position}`]: !current[`${track.type}-${track.position}`] }));
  const chosen = (type: TrackOption["type"]) => tracksOf(type).filter((track) => selectedTracks[`${track.type}-${track.position}`]).map((track) => track.position);
  const applyLanguage = () => onApplyLanguageProfile({ audioLanguages: [spanishAudio && "spa", englishAudio && "eng"].filter(Boolean) as string[], keepOtherAudio: otherAudio, keepBestAudio: bestAudio, removeAllSubtitles: subtitleMode === "remove", keepAllSubtitles: subtitleMode === "all", subtitleLanguages: [spanishSubs && "spa", englishSubs && "eng"].filter(Boolean) as string[], keepOtherSubtitles: subtitleMode === "selected" && otherSubs, convertAudio });
  return <section className="advanced-actions"><div className="advanced-heading"><div><span className="step-label">ADVANCED LOCAL ACTIONS</span><h2>{queue.length ? `${queue.length} file${queue.length === 1 ? "" : "s"} selected` : "Build an advanced selection"}</h2><p>{message || "Add a result from the selected-file panel to retain tracks or apply an audio/subtitle language profile."}</p></div>{queue.length > 0 && <button className="subtle-button" onClick={onInspectTracks} disabled={busy || !ffmpegReady}>{busy ? "Working…" : "Inspect media tracks"}</button>}</div>{queue.length > 0 && <div className="queue-files">{queue.map((item) => <div key={item.filePath}><span>{item.relativePath || item.fileName}</span><button aria-label={`Remove ${item.fileName} from advanced actions`} onClick={() => onRemove(item.filePath)}>×</button></div>)}</div>}{trackOptions && <div className="track-editor"><h3>Keep specific streams</h3><p>Track positions come from the first selected file and are validated for every selected file before FFmpeg runs.</p><div className="track-groups">{(["video", "audio", "subtitle"] as const).map((type) => <div key={type}><strong>{type === "subtitle" ? "Subtitles" : `${type[0].toUpperCase()}${type.slice(1)} tracks`}</strong>{tracksOf(type).length ? tracksOf(type).map((track) => <label key={`${track.type}-${track.position}`}><input type="checkbox" checked={Boolean(selectedTracks[`${track.type}-${track.position}`])} onChange={() => toggleTrack(track)} />{track.label}</label>) : <span className="muted-copy">None found</span>}</div>)}</div><div className="advanced-toggles"><label><input type="checkbox" checked={convertAudio} onChange={(event) => setConvertAudio(event.target.checked)} />Convert retained audio to AC-3</label><label><input type="checkbox" checked={convertVideo} onChange={(event) => setConvertVideo(event.target.checked)} />Convert retained video to H.264</label></div><button className="primary-button" disabled={!chosen("video").length || busy || !ffmpegReady} onClick={() => onApplyTracks(chosen("video"), chosen("audio"), chosen("subtitle"), convertAudio, convertVideo)}>Apply track selection locally</button></div>}<div className="language-editor"><h3>Batch audio & subtitle profile</h3><p>Every selected file is checked for the requested languages before non-destructive `_fixed` outputs are created.</p><div className="advanced-toggles"><label><input type="checkbox" checked={spanishAudio} onChange={(event) => setSpanishAudio(event.target.checked)} />Keep Spanish audio</label><label><input type="checkbox" checked={englishAudio} onChange={(event) => setEnglishAudio(event.target.checked)} />Keep English audio</label><label><input type="checkbox" checked={otherAudio} onChange={(event) => setOtherAudio(event.target.checked)} />Keep other audio</label><label><input type="checkbox" checked={bestAudio} onChange={(event) => setBestAudio(event.target.checked)} />Keep best track per language</label><label><input type="checkbox" checked={convertAudio} onChange={(event) => setConvertAudio(event.target.checked)} />Convert retained audio to AC-3</label></div><div className="subtitle-mode"><label><input type="radio" checked={subtitleMode === "remove"} onChange={() => setSubtitleMode("remove")} />Remove all subtitles</label><label><input type="radio" checked={subtitleMode === "all"} onChange={() => setSubtitleMode("all")} />Keep all subtitles</label><label><input type="radio" checked={subtitleMode === "selected"} onChange={() => setSubtitleMode("selected")} />Keep selected subtitle languages</label></div>{subtitleMode === "selected" && <div className="advanced-toggles"><label><input type="checkbox" checked={spanishSubs} onChange={(event) => setSpanishSubs(event.target.checked)} />Spanish subtitles</label><label><input type="checkbox" checked={englishSubs} onChange={(event) => setEnglishSubs(event.target.checked)} />English subtitles</label><label><input type="checkbox" checked={otherSubs} onChange={(event) => setOtherSubs(event.target.checked)} />Other subtitles</label></div>}<button className="primary-button" disabled={!queue.length || busy || !ffmpegReady || (!spanishAudio && !englishAudio && !otherAudio)} onClick={applyLanguage}>Apply language profile locally</button></div>{!ffmpegReady && <div className="inline-warning">FFmpeg must be available locally before advanced actions can run.</div>}</section>;
}

function ConversionQueue({ queue, job, message, busy, ffmpegReady, onRemove, onPreview, onCancel }: { queue: MediaItem[]; job: EngineJob | null; message: string; busy: boolean; ffmpegReady: boolean; onRemove: (filePath: string) => void; onPreview: () => void; onCancel: () => void }) { const running = job?.status === "running"; const progress = job?.progress; return <section className="conversion-queue"><div><span className="step-label">SAFE CONVERSION QUEUE</span><h2>{queue.length ? `${queue.length} file${queue.length === 1 ? "" : "s"} selected` : "No files queued"}</h2><p>{message || "Add files with a recommended action, then inspect the exact local FFmpeg plan before confirming."}</p>{running && <div className="conversion-progress"><div><span>{progress?.path || "Preparing conversion…"}</span><strong>{progress ? `${progress.index}/${progress.total} · ${progress.filePercent}%` : "Starting…"}</strong></div><div className="progress-track"><i style={{ width: `${progress?.filePercent ?? 4}%` }} /></div></div>}</div><div className="queue-actions">{running ? <button className="danger-button" onClick={onCancel}>Cancel queue</button> : <button className="primary-button" onClick={onPreview} disabled={!queue.length || busy || !ffmpegReady}>{busy ? "Preparing…" : "Review conversion"}</button>}</div>{queue.length > 0 && !running && <div className="queue-files">{queue.map((item) => <div key={item.filePath}><span>{item.relativePath || item.fileName}</span><button aria-label={`Remove ${item.fileName} from conversion queue`} onClick={() => onRemove(item.filePath)}>×</button></div>)}</div>}{!ffmpegReady && <div className="inline-warning">FFmpeg must be available locally before a conversion can run.</div>}</section>; }

function ConversionPreviewDialog({ plans, onClose, onStart }: { plans: ConversionPlan[]; onClose: () => void; onStart: () => void }) { return <div className="modal-backdrop" role="presentation"><section className="conversion-modal" role="dialog" aria-modal="true" aria-label="Conversion preview"><div className="modal-header"><div><span className="step-label">CONVERSION PREVIEW</span><h2>Review before changing anything</h2><p>{plans.length} new `_fixed` output{plans.length === 1 ? "" : "s"} will be created next to the original files.</p></div><button className="close-button" onClick={onClose} aria-label="Close conversion preview">×</button></div><div className="plan-list">{plans.map((plan) => <article key={plan.outputPath}><strong>{plan.relativePath}</strong><span>Output: {plan.outputPath}</span><code>{plan.command}</code></article>)}</div><div className="modal-actions"><button className="subtle-button" onClick={onClose}>Back</button><button className="primary-button" onClick={onStart}>Convert locally</button></div></section></div>; }
function PrivacyCard() { return <aside className="privacy-card"><span className="shield">✦</span><div><strong>Local by design</strong><p>Analysis and conversions run on your PC. The web interface receives only the data that your local engine permits for this session.</p></div><div className="privacy-points"><span>127.0.0.1 only</span><span>No video uploads</span><span>Safe _fixed outputs</span></div></aside>; }
