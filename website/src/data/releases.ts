export interface ReleaseAsset {
  name: string;
  size: number;
  browser_download_url: string;
}

export interface ReleaseEntry {
  tag: string;
  version: string;
  title: string;
  publishedAt: string;
  formattedDate: string;
  htmlUrl: string;
  downloadUrl: string;
  stable?: boolean;
  sha256Url?: string;
  fileSizeBytes: number;
  fileSizeLabel: string;
  sha256?: string;
  summary: string;
  features: string[];
  improvements: string[];
  fixes: string[];
  rawBody: string;
}

export const GITHUB_REPO = 'BreadMhmmmmm/breadclip';
export const GITHUB_RELEASES_API = `https://api.github.com/repos/${GITHUB_REPO}/releases?per_page=20`;
export const GITHUB_RELEASES_PAGE = `https://github.com/${GITHUB_REPO}/releases`;
export const GITHUB_ISSUES_PAGE = `https://github.com/${GITHUB_REPO}/issues`;

export const FALLBACK_LATEST_RELEASE: ReleaseEntry = {
  tag: 'v0.343.0-preview',
  version: '0.343.0-preview',
  title: 'Customisation Polish, Splash Warmup & Capture Pacing',
  publishedAt: '2026-12-02T06:42:40Z',
  formattedDate: '2 Dec 2026',
  htmlUrl: `https://github.com/${GITHUB_REPO}/releases/tag/v0.343.0-preview`,
  downloadUrl: `https://github.com/${GITHUB_REPO}/releases/download/v0.343.0-preview/BreadClip-win-x64.zip`,
  sha256Url: `https://github.com/${GITHUB_REPO}/releases/download/v0.343.0-preview/BreadClip-win-x64.zip.sha256`,
  fileSizeBytes: 92113628,
  fileSizeLabel: '87.8 MB',
  sha256: '3C0C8DC24D603A5E307DBF179E9B971EB1B43E575C18BEC52F09C1545B578921',
  summary:
    'Refined Customisation Split Inspector, updated Toaster shimmer clipping, background pre-warming during launch splash, and tightened WGC frame pacing.',
  features: [
    'Apple-style Split Inspector & sticky preview rail for Indicator & Pets customisation',
    'Expanded indicator style presets (16 styles) and colour palettes (18 palettes)',
    'Background dashboard and transition pre-warming while launch splash is visible',
  ],
  improvements: [
    'Adjusted Windows Graphics Capture update interval for smoother 60 FPS frame delivery',
    'Synchronised preview playback speed cycling across video and edited audio tracks',
    'Clipped Toaster chrome shimmer cleanly inside the front casing',
  ],
  fixes: [
    'Fixed toggle track sizing and surface painting on Customisation cards at 1080p',
    'Eliminated quality dial scroll-wheel icon clipping remnants',
    'Restored default 30 FPS cap during Discord share compression',
  ],
  rawBody: '',
};

const CACHE_KEY = 'breadclip_releases_cache_v2';
const CACHE_TTL_MS = 10 * 60 * 1000;

export function formatBytesToMb(bytes: number): string {
  if (!bytes || bytes <= 0) return '87.8 MB';
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export function formatDate(iso: string): string {
  try {
    return new Date(iso).toLocaleDateString('en-GB', {
      day: 'numeric',
      month: 'short',
      year: 'numeric',
    });
  } catch {
    return iso;
  }
}

function extractSha256(body: string): string | undefined {
  const match = (body || '').match(/\b([A-Fa-f0-9]{64})\b/);
  return match ? match[1].toUpperCase() : undefined;
}

function parseReleaseNotes(body: string): {
  summary: string;
  features: string[];
  improvements: string[];
  fixes: string[];
} {
  const lines = (body || '')
    .split(/\r?\n/)
    .map((l) => l.trim())
    .filter(Boolean);

  const features: string[] = [];
  const improvements: string[] = [];
  const fixes: string[] = [];
  const summaryLines: string[] = [];
  let bucket: 'summary' | 'features' | 'improvements' | 'fixes' = 'summary';

  for (const line of lines) {
    const lower = line.toLowerCase();
    if (/^#+\s*(new|features|added|highlights)/.test(lower)) {
      bucket = 'features';
      continue;
    }
    if (/^#+\s*(improve|changes|updates|polish|performance)/.test(lower)) {
      bucket = 'improvements';
      continue;
    }
    if (/^#+\s*(fix|bug)/.test(lower)) {
      bucket = 'fixes';
      continue;
    }
    if (/^#+\s*/.test(lower)) {
      continue;
    }

    const clean = line
      .replace(/^[-*•]\s+/, '')
      .replace(/\*\*([^*]+)\*\*/g, '$1')
      .replace(/`/g, '');
    if (/^[-*•]\s+/.test(line)) {
      if (bucket === 'fixes' || /\bfix(ed|es)?\b/i.test(clean)) {
        fixes.push(clean);
      } else if (bucket === 'features' || /\badd(ed)?\b/i.test(clean)) {
        features.push(clean);
      } else {
        improvements.push(clean);
      }
    } else if (summaryLines.length < 2 && !clean.startsWith('SHA')) {
      summaryLines.push(clean);
    }
  }

  return {
    summary:
      summaryLines.join(' ') ||
      (features[0] ?? improvements[0] ?? 'Portable Windows x64 preview release with updated capture, editor, and UI refinements.'),
    features,
    improvements,
    fixes,
  };
}

interface GitHubReleaseApiItem {
  prerelease: boolean;
  tag_name: string;
  name?: string;
  published_at: string;
  html_url: string;
  body?: string;
  draft?: boolean;
  assets?: ReleaseAsset[];
}

export async function fetchReleases(): Promise<{
  releases: ReleaseEntry[];
  fromCache: boolean;
  error: string | null;
}> {
  try {
    const cachedRaw = sessionStorage.getItem(CACHE_KEY);
    if (cachedRaw) {
      const parsed = JSON.parse(cachedRaw) as { timestamp: number; releases: ReleaseEntry[] };
      if (Date.now() - parsed.timestamp < CACHE_TTL_MS && parsed.releases?.length) {
        return { releases: parsed.releases, fromCache: true, error: null };
      }
    }
  } catch {
    // Ignore storage parse issues
  }

  try {
    const res = await fetch(GITHUB_RELEASES_API, {
      headers: { Accept: 'application/vnd.github+json' },
    });
    if (!res.ok) {
      throw new Error(`GitHub API returned ${res.status}`);
    }
    const items = (await res.json()) as GitHubReleaseApiItem[];
    const mapped: ReleaseEntry[] = items
      .filter((item) => !item.draft && item.assets?.some((asset) => asset.name === 'BreadClip-win-x64.zip'))
      .map((item) => {
        const zipAsset = item.assets?.find((a) => a.name === 'BreadClip-win-x64.zip');
        const shaAsset = item.assets?.find((a) => a.name === 'BreadClip-win-x64.zip.sha256');
        const notes = parseReleaseNotes(item.body || '');
        const cleanVersion = item.tag_name.replace(/^v/i, '');
        const rawTitle = (item.name || '').trim();
        const isGenericTitle =
          !rawTitle ||
          rawTitle.toLowerCase() === item.tag_name.toLowerCase() ||
          rawTitle.toLowerCase() === `bread clip ${cleanVersion}`.toLowerCase();
        return {
          tag: item.tag_name,
          version: cleanVersion,
          stable: !item.prerelease && /^v?\d+\.\d+\.\d+$/i.test(item.tag_name),
          title: isGenericTitle ? 'Portable Windows x64 preview release' : rawTitle,
          publishedAt: item.published_at,
          formattedDate: formatDate(item.published_at),
          htmlUrl: item.html_url,
          downloadUrl:
            zipAsset?.browser_download_url ||
            `https://github.com/${GITHUB_REPO}/releases/download/${item.tag_name}/BreadClip-win-x64.zip`,
          sha256Url: shaAsset?.browser_download_url,
          sha256: extractSha256(item.body || ''),
          fileSizeBytes: zipAsset?.size || 0,
          fileSizeLabel: formatBytesToMb(zipAsset?.size || 0),
          summary: notes.summary,
          features: notes.features,
          improvements: notes.improvements,
          fixes: notes.fixes,
          rawBody: item.body || '',
        };
      });

    if (!mapped.length) {
      return { releases: [FALLBACK_LATEST_RELEASE], fromCache: false, error: null };
    }

    try {
      sessionStorage.setItem(CACHE_KEY, JSON.stringify({ timestamp: Date.now(), releases: mapped }));
    } catch {
      // Ignore storage quota
    }

    return { releases: mapped, fromCache: false, error: null };
  } catch (err) {
    return {
      releases: [FALLBACK_LATEST_RELEASE],
      fromCache: false,
      error: err instanceof Error ? err.message : 'Unable to reach GitHub Releases',
    };
  }
}

export async function fetchSha256Text(_shaUrl?: string): Promise<string | null> {
  return null;
}
