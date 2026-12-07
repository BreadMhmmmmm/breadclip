export interface BreadThemePreset {
  id: string;
  name: string;
  detail: string;
  isLight: boolean;
  bg: string;
  shell: string;
  surface: string;
  surfaceLight: string;
  border: string;
  text: string;
  secondary: string;
  accent: string;
  accentFg: string;
}

export const BREAD_THEMES: BreadThemePreset[] = [
  {
    id: 'night-toast',
    name: 'Night toast',
    detail: 'Toasted amber · charcoal',
    isLight: false,
    bg: '#0d0e10',
    shell: '#101113',
    surface: '#16171a',
    surfaceLight: '#23262b',
    border: '#28282c',
    text: '#f7f7f8',
    secondary: '#a7a7b0',
    accent: '#e2b36f',
    accentFg: '#0a0a0b',
  },
  {
    id: 'breadify',
    name: 'Breadify',
    detail: 'Charcoal · green accents',
    isLight: false,
    bg: '#0b0d10',
    shell: '#0f1115',
    surface: '#16191e',
    surfaceLight: '#1d2127',
    border: '#343b45',
    text: '#f2f5f8',
    secondary: '#afb9c6',
    accent: '#48d17a',
    accentFg: '#0a0a0b',
  },
  {
    id: 'oled',
    name: 'OLED',
    detail: 'Deep black · muted slate',
    isLight: false,
    bg: '#030406',
    shell: '#090b0f',
    surface: '#111419',
    surfaceLight: '#181c23',
    border: '#242933',
    text: '#f5f6f8',
    secondary: '#9fa8b7',
    accent: '#9aa9c0',
    accentFg: '#0a0a0b',
  },
  {
    id: 'blurple',
    name: 'Blurple',
    detail: 'Graphite · Discord blue',
    isLight: false,
    bg: '#141521',
    shell: '#181927',
    surface: '#1f2132',
    surfaceLight: '#2a2d42',
    border: '#323650',
    text: '#f6f7fb',
    secondary: '#b4b8cf',
    accent: '#5865f2',
    accentFg: '#ffffff',
  },
  {
    id: 'espresso',
    name: 'Espresso',
    detail: 'Roasted cocoa · caramel',
    isLight: false,
    bg: '#1c1612',
    shell: '#211b16',
    surface: '#29221c',
    surfaceLight: '#362d25',
    border: '#41372f',
    text: '#faf6f2',
    secondary: '#c4b8ae',
    accent: '#e5b884',
    accentFg: '#0a0a0b',
  },
  {
    id: 'daylight',
    name: 'Daylight',
    detail: 'Pure white · graphite',
    isLight: true,
    bg: '#ffffff',
    shell: '#f6f7f9',
    surface: '#ffffff',
    surfaceLight: '#edf0f4',
    border: '#d7dce3',
    text: '#191d23',
    secondary: '#49515d',
    accent: '#59616d',
    accentFg: '#ffffff',
  },
  {
    id: 'canvas',
    name: 'Canvas',
    detail: 'Warm paper · toasted copper',
    isLight: true,
    bg: '#f7f6f3',
    shell: '#f0ede8',
    surface: '#ffffff',
    surfaceLight: '#f8f6f2',
    border: '#e4e0d9',
    text: '#252320',
    secondary: '#625f5a',
    accent: '#a06936',
    accentFg: '#ffffff',
  },
];

export interface QualityProfile {
  id: string;
  label: string;
  resolution: string;
  bitrateMbps: number;
}

export const QUALITY_PROFILES: QualityProfile[] = [
  { id: 'compact', label: 'Compact', resolution: '720p', bitrateMbps: 4 },
  { id: 'balanced', label: 'Balanced', resolution: '1080p', bitrateMbps: 8 },
  { id: 'high', label: 'High', resolution: '1440p', bitrateMbps: 16 },
  { id: 'max', label: 'Max', resolution: '1440p', bitrateMbps: 24 },
  { id: 'ultra', label: 'Ultra 4K', resolution: '2160p', bitrateMbps: 40 },
];

export const FPS_OPTIONS = [30, 60, 120, 144, 240] as const;

export interface DemoClip {
  id: string;
  title: string;
  game: string;
  duration: string;
  date: string;
  sizeMb: string;
  isNew?: boolean;
  isEdited?: boolean;
  isCompressed?: boolean;
  accentFrom: string;
  accentTo: string;
}

export const DEMO_CLIPS: DemoClip[] = [
  {
    id: 'clip-1',
    title: 'Clutch 1v3 Hold',
    game: 'Counter-Strike 2',
    duration: '0:24',
    date: 'Today · 21:14',
    sizeMb: '24.2 MB',
    isNew: true,
    accentFrom: '#2c3448',
    accentTo: '#161b26',
  },
  {
    id: 'clip-2',
    title: 'Final Circle Rotations',
    game: 'Apex Legends',
    duration: '0:42',
    date: 'Today · 20:41',
    sizeMb: '18.9 MB',
    isEdited: true,
    isCompressed: true,
    accentFrom: '#3d2825',
    accentTo: '#1b1414',
  },
  {
    id: 'clip-3',
    title: 'Parry & Riposte',
    game: 'For Honor',
    duration: '0:15',
    date: 'Yesterday',
    sizeMb: '14.8 MB',
    isEdited: true,
    accentFrom: '#25352c',
    accentTo: '#141c18',
  },
  {
    id: 'clip-4',
    title: 'Overtime Double Touch',
    game: 'Rocket League',
    duration: '0:18',
    date: 'Yesterday',
    sizeMb: '17.4 MB',
    accentFrom: '#272f42',
    accentTo: '#131722',
  },
];

export interface BenchmarkMetric {
  id: string;
  label: string;
  value: string;
  detail: string;
  condition: string;
  verified: boolean;
}

export const VERIFIED_METRICS: BenchmarkMetric[] = [
  {
    id: 'idle-cpu',
    label: 'Idle hidden tray CPU',
    value: '0.8–1.4%',
    detail: 'of one logical core while waiting in system tray',
    condition: 'RTX 4070 Ti · Ryzen 7 7800X3D · Local audit baseline',
    verified: true,
  },
  {
    id: 'idle-ram',
    label: 'Idle memory footprint',
    value: '58–60 MiB',
    detail: 'Working set (~14–15 MiB private bytes) with assets released on hide',
    condition: 'RTX 4070 Ti · Ryzen 7 7800X3D · Windows 11',
    verified: true,
  },
  {
    id: 'record-cpu',
    label: '30 s active capture',
    value: '2.3–2.5%',
    detail: 'of one logical core (~131 MiB private) via GPU-resident WGC + NVENC',
    condition: 'RTX 4070 Ti · Ryzen 7 7800X3D · Direct NVENC',
    verified: true,
  },
  {
    id: 'replay-save',
    label: 'Replay save CPU',
    value: '10–12%',
    detail: 'Approximate share of one logical core (~190 MiB private bytes)',
    condition: 'RTX 4070 Ti · Ryzen 7 7800X3D · Local audit baseline',
    verified: true,
  },
  {
    id: 'synthetic-capture',
    label: 'Synthetic marker capture',
    value: '160–210 MiB',
    detail: 'Approximate working set during synthetic capture at 30 FPS',
    condition: 'RTX 4070 Ti · Ryzen 7 7800X3D · Local audit baseline',
    verified: true,
  },
  {
    id: 'gaming-mode',
    label: 'Gaming Mode CPU reduction',
    value: '6.6–9.0%',
    detail: 'vs 18.7–20.6% of one logical core without Gaming Mode, 0 backlog drops',
    condition: 'Controlled desktop 30 FPS direct NVENC profile (0.331.0)',
    verified: true,
  },
  {
    id: 'fps-impact',
    label: 'Average FPS impact',
    value: 'Pending',
    detail: 'Unpublished — cross-game CapFrameX percentile matrix is in progress',
    condition: 'Earlier Wardogs run showed -0.01% presentation rate delta (~7% 1-core)',
    verified: false,
  },
  {
    id: 'frametime',
    label: 'Frame-time consistency',
    value: 'Pending',
    detail: 'Unpublished — 1% low & 0.1% low CapFrameX benchmarks not yet finalised',
    condition: 'Will publish with full hardware & game settings upon completion',
    verified: false,
  },
];

export interface ComparisonCompetitor {
  id: string;
  name: string;
  highlighted?: boolean;
}

export const COMPETITORS: ComparisonCompetitor[] = [
  { id: 'breadclip', name: 'Bread Clip', highlighted: true },
  { id: 'medal', name: 'Medal' },
  { id: 'steelseries', name: 'SteelSeries GG' },
  { id: 'outplayed', name: 'Outplayed' },
  { id: 'shadowplay', name: 'ShadowPlay' },
  { id: 'obs', name: 'OBS Studio' },
];

export type CellStatus = 'yes' | 'no' | 'partial' | 'text';

export interface ComparisonRow {
  category: string;
  values: Record<string, { type: CellStatus; label: string }>;
}

export const FEATURE_COMPARISON_ROWS: ComparisonRow[] = [
  {
    category: 'Save recent gameplay',
    values: {
      breadclip: { type: 'yes', label: '1s–24h' },
      medal: { type: 'yes', label: 'Clip hotkey' },
      steelseries: { type: 'yes', label: 'Instant Replay' },
      outplayed: { type: 'yes', label: 'Highlights / manual' },
      shadowplay: { type: 'yes', label: 'Instant Replay' },
      obs: { type: 'yes', label: 'Replay Buffer' },
    },
  },
  {
    category: 'Manual screen recording',
    values: {
      breadclip: { type: 'yes', label: 'Included' },
      medal: { type: 'yes', label: 'Included' },
      steelseries: { type: 'yes', label: 'Included' },
      outplayed: { type: 'yes', label: 'Included' },
      shadowplay: { type: 'yes', label: 'Included' },
      obs: { type: 'yes', label: 'Included' },
    },
  },
];

export const PERFORMANCE_COMPARISON_ROWS: ComparisonRow[] = [
  {
    category: 'Idle tray CPU (verified)',
    values: {
      breadclip: { type: 'text', label: '0.8–1.4% (1 core)' },
      medal: { type: 'text', label: 'Pending benchmark' },
      steelseries: { type: 'text', label: 'Pending benchmark' },
      outplayed: { type: 'text', label: 'Pending benchmark' },
      shadowplay: { type: 'text', label: 'Pending benchmark' },
      obs: { type: 'text', label: 'Pending benchmark' },
    },
  },
  {
    category: 'Idle working set RAM',
    values: {
      breadclip: { type: 'text', label: '58–60 MiB' },
      medal: { type: 'text', label: 'Pending benchmark' },
      steelseries: { type: 'text', label: 'Pending benchmark' },
      outplayed: { type: 'text', label: 'Pending benchmark' },
      shadowplay: { type: 'text', label: 'Pending benchmark' },
      obs: { type: 'text', label: 'Pending benchmark' },
    },
  },
  {
    category: '30 s active capture CPU',
    values: {
      breadclip: { type: 'text', label: '2.3–2.5% (1 core)' },
      medal: { type: 'text', label: 'Pending benchmark' },
      steelseries: { type: 'text', label: 'Pending benchmark' },
      outplayed: { type: 'text', label: 'Pending benchmark' },
      shadowplay: { type: 'text', label: 'Pending benchmark' },
      obs: { type: 'text', label: 'Pending benchmark' },
    },
  },
  {
    category: 'CapFrameX FPS & 1% lows',
    values: {
      breadclip: { type: 'text', label: 'Pending CapFrameX' },
      medal: { type: 'text', label: 'Pending CapFrameX' },
      steelseries: { type: 'text', label: 'Pending CapFrameX' },
      outplayed: { type: 'text', label: 'Pending CapFrameX' },
      shadowplay: { type: 'text', label: 'Pending CapFrameX' },
      obs: { type: 'text', label: 'Pending CapFrameX' },
    },
  },
  {
    category: 'Capture pipeline architecture',
    values: {
      breadclip: { type: 'text', label: 'WGC + Direct NVENC / MF' },
      medal: { type: 'text', label: 'Electron + Recorder' },
      steelseries: { type: 'text', label: 'GG suite host' },
      outplayed: { type: 'text', label: 'Overwolf framework' },
      shadowplay: { type: 'text', label: 'Driver NVFBC / NVENC' },
      obs: { type: 'text', label: 'Direct3D + libobs' },
    },
  },
];

export interface FaqItem {
  question: string;
  answer: string;
}

export const FAQ_ITEMS: FaqItem[] = [
  {
    question: 'What is Bread Clip?',
    answer:
      'Bread Clip is a lightweight, local-only instant replay and screen recording application for Windows 11. It keeps a rolling GPU buffer in the background so you can press a hotkey after a great play to save an MP4 clip, trim or compress it for Discord, and manage your library without accounts or clutter.',
  },
  {
    question: 'How does instant replay work?',
    answer:
      'Bread Clip continuously captures frames via Windows Graphics Capture and encodes short ~3-second independently decodable H.264 segments alongside PCM audio chunks. When you press Alt+S (or your custom shortcut), it remuxes the buffered segments into a standard MP4 file on disk without re-encoding.',
  },
  {
    question: 'Does Bread Clip affect gaming performance?',
    answer:
      'Frames stay GPU-resident on Direct3D 11 with bounded queues (at most 3 queued capture frames and 2 NVENC sessions per monitor). When hidden to the tray, Bread Clip releases preview assets and stops UI stats polling. Enabling Gaming Mode further pauses background thumbnails, live charts, and decorative animations while a game is focused.',
  },
  {
    question: 'Where are my clips stored?',
    answer:
      'All clips are saved locally on your PC—by default in %LOCALAPPDATA%\\InstantReplay\\Clips, or any custom folder you pick in Settings. Metadata like markers, notes, and game tags live in local sidecar files right beside your MP4s.',
  },
  {
    question: 'Which graphics cards are supported?',
    answer:
      'NVIDIA GPUs use Bread Clip’s direct NVENC hardware H.264 encoder pool. AMD and Intel GPUs use Windows Media Foundation hardware encoding. Software CPU fallback is intentionally avoided in the capture path so your CPU stays free for your game.',
  },
  {
    question: 'Can I record my microphone and game audio?',
    answer:
      'Yes. Bread Clip captures system/game audio via WASAPI loopback, your selected microphone endpoint, and Discord process audio as separate tracks plus a mixed AAC track, with per-source recording levels from 0% to 200% and editor boost up to 400%.',
  },
  {
    question: 'Do I need an account?',
    answer:
      'No. Bread Clip has no accounts, no sign-in wall, no background telemetry, and no cloud uploads. Everything stays on your machine.',
  },
  {
    question: 'Is Bread Clip free?',
    answer:
      'Yes. Bread Clip is completely free with no subscription tiers, no watermarks, and no quality locks.',
  },
  {
    question: 'How do I update Bread Clip?',
    answer:
      'Bread Clip includes a built-in HTTPS updater connected to GitHub Releases. Every update verifies the package SHA-256 checksum and file manifest before staging, and keeps rollback folders so you never lose a working build.',
  },
  {
    question: 'Which Windows versions are supported?',
    answer:
      'Bread Clip targets Windows 11 22H2 and later (64-bit x64). The portable ZIP package includes the .NET 10 runtime self-contained—no separate runtime installation is required.',
  },
  {
    question: 'How do I report an issue?',
    answer:
      'You can report bugs or share feedback directly on our GitHub Issues page (BreadMhmmmmm/breadclip). You can also open the Help tab inside Bread Clip to find diagnostic logs at %LOCALAPPDATA%\\InstantReplay\\recorder.jsonl.',
  },
];
