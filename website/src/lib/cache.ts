export function setGitHubContentCache(headers: Headers, hasLiveData: boolean) {
  headers.set('Cache-Control', 'public, max-age=0, must-revalidate');
  headers.set('Vercel-CDN-Cache-Control', hasLiveData
    ? 'public, s-maxage=600, stale-while-revalidate=900'
    : 'public, s-maxage=60');
}
