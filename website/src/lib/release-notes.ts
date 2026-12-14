import { renderProjectMarkdown } from './project-markdown';
import { githubUrl, releasesUrl } from './project';

export function renderReleaseNotes(notes: string, tag: string) {
  const encodedTag = encodeURIComponent(tag);
  return renderProjectMarkdown(notes, {
    baseUrl: `${githubUrl}/blob/${encodedTag}/`,
    fragmentBase: `${releasesUrl}/tag/${encodedTag}`,
    minimumHeading: 2,
  });
}
