import { appRepo, releasesUrl } from './project';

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

function toRelease(release: GitHubRelease) {
  const tag = encodeURIComponent(release.tag_name);
  const assets = release.assets.filter((asset) => asset.state === 'uploaded');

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
    name: release.name?.trim() || release.tag_name,
    notes: release.body ?? '',
    publishedAt: release.published_at,
    url: `${releasesUrl}/tag/${tag}`,
    downloads: platforms.map((platform) => ({
      ...platform,
      installer: findDownload(`Reminders-for-Windows-${platform.id}-Setup.exe`),
      portable: findDownload(`Reminders-for-Windows-${platform.id}.zip`),
    })),
  };
}

export type Release = ReturnType<typeof toRelease>;

function isStable(release: GitHubRelease) {
  return !release.draft && !release.prerelease;
}

async function fetchGitHub<T>(path: string, allowMissing = false): Promise<T | null> {
  const headers = new Headers({
    Accept: 'application/vnd.github+json',
    'X-GitHub-Api-Version': '2022-11-28',
    'User-Agent': 'Reminders-for-Windows-site',
  });
  if (process.env.GITHUB_TOKEN) {
    headers.set('Authorization', `Bearer ${process.env.GITHUB_TOKEN}`);
  }

  try {
    const response = await fetch(`https://api.github.com/repos/${appRepo}/releases${path}`, {
      headers,
      signal: AbortSignal.timeout(5_000),
    });
    if (response.status === 404 && allowMissing) return null;
    if (!response.ok) throw new Error(`GitHub returned HTTP ${response.status}`);
    return await response.json() as T;
  } catch (error) {
    console.warn('Could not load Reminders for Windows releases.', error);
    return null;
  }
}

export async function getLatestRelease() {
  const release = await fetchGitHub<GitHubRelease>('/latest', true);
  return release && isStable(release) ? toRelease(release) : null;
}

export async function getReleaseHistory() {
  const releases = await fetchGitHub<GitHubRelease[]>('?per_page=30');
  return releases
    ?.filter(isStable)
    .sort((a, b) => (b.published_at ?? '').localeCompare(a.published_at ?? ''))
    .slice(0, 12)
    .map(toRelease) ?? [];
}

const dateFormatter = new Intl.DateTimeFormat('en-US', {
  dateStyle: 'medium',
  timeZone: 'UTC',
});

export function formatReleaseDate(date: string) {
  return dateFormatter.format(new Date(date));
}
