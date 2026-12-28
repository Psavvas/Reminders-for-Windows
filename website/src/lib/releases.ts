import { appRepo, products, releasesUrl, type Product } from './project';

type GitHubAsset = { name: string; size: number; state: string };
type GitHubRelease = {
  tag_name: string;
  name: string | null;
  body: string | null;
  published_at: string | null;
  draft: boolean;
  prerelease: boolean;
  assets: GitHubAsset[];
};

const platforms = [
  { id: 'x64', label: 'Intel or AMD', description: 'Most Windows PCs' },
  { id: 'arm64', label: 'Windows on Arm', description: 'Arm-based PCs' },
] as const;

function toRelease(release: GitHubRelease, product: Product) {
  const app = products[product];
  const tag = encodeURIComponent(release.tag_name);
  const assets = release.assets.filter((asset) => asset.state === 'uploaded' && asset.size > 0);

  function findDownload(name: string) {
    const asset = assets.find((item) => item.name === name);
    if (!asset) return null;

    return {
      url: `${releasesUrl}/download/${tag}/${encodeURIComponent(asset.name)}`,
      size: `${Math.round(asset.size / 1_000_000)} MB`,
    };
  }

  return {
    tag: release.tag_name,
    version: release.tag_name.slice(app.prefix.length),
    name: release.name?.trim() || release.tag_name,
    notes: release.body ?? '',
    publishedAt: release.published_at,
    url: `${releasesUrl}/tag/${tag}`,
    downloads: platforms.map((platform) => ({
      ...platform,
      installer: findDownload(`${app.name}-for-Windows-${platform.id}-Setup.exe`),
      portable: findDownload(`${app.name}-for-Windows-${platform.id}.zip`),
    })),
  };
}

export type Release = ReturnType<typeof toRelease>;

export function selectReleases(releases: GitHubRelease[], product: Product) {
  const { prefix } = products[product];
  return releases
    .filter(r => !r.draft && !r.prerelease && r.tag_name.startsWith(prefix) &&
      /^(0|[1-9]\d*)(\.(0|[1-9]\d*)){2}$/.test(r.tag_name.slice(prefix.length)))
    .sort((a, b) => (b.published_at ?? '').localeCompare(a.published_at ?? ''))
    .slice(0, 12)
    .map(release => toRelease(release, product));
}

async function fetchGitHub(page: number, signal: AbortSignal): Promise<GitHubRelease[] | null> {
  const headers = new Headers({
    Accept: 'application/vnd.github+json',
    'X-GitHub-Api-Version': '2022-11-28',
    'User-Agent': 'Reminders-for-Windows-site',
  });
  if (process.env.GITHUB_TOKEN) {
    headers.set('Authorization', `Bearer ${process.env.GITHUB_TOKEN}`);
  }

  try {
    const response = await fetch(`https://api.github.com/repos/${appRepo}/releases?per_page=100&page=${page}`, {
      headers,
      signal,
    });
    if (!response.ok) throw new Error(`GitHub returned HTTP ${response.status}`);
    const data = await response.json();
    return Array.isArray(data) ? data : null;
  } catch (error) {
    console.warn('Could not load GitHub releases.', error);
    return null;
  }
}

// Read the combined feed once per page. A release of one app must never
// change a download URL or add an entry to the other app’s history.
export async function getReleases(product?: Product) {
  const data: GitHubRelease[] = [];
  const signal = AbortSignal.timeout(5_000);
  // Bound the request cost even before both apps have shipped.
  const result = { reminders: [] as Release[], notes: [] as Release[], loaded: false };
  for (let page = 1; page <= 3; page++) {
    const batch = await fetchGitHub(page, signal);
    if (!batch) break;
    data.push(...batch);
    result.loaded = true;
    result.reminders = selectReleases(data, 'reminders');
    result.notes = selectReleases(data, 'notes');
    if (batch.length < 100) break;
    if (product ? result[product].length >= 12 : result.notes.length && result.reminders.length) break;
  }
  return result;
}

const dateFormatter = new Intl.DateTimeFormat('en-US', {
  dateStyle: 'medium',
  timeZone: 'UTC',
});

export function formatReleaseDate(date: string) {
  return dateFormatter.format(new Date(date));
}
