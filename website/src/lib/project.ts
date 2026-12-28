export const siteName = 'Reminders & Notes';
export const appRepo = 'Psavvas/Reminders-for-Windows';
export const githubUrl = `https://github.com/${appRepo}`;
export const releasesUrl = `${githubUrl}/releases`;
export const storeUrl = 'https://apps.microsoft.com/detail/9PH6GW0M6G86';
export const issuesUrl = `${githubUrl}/issues`;
export const setupUrl = `${githubUrl}#before-signing-in`;
export const docsUrl = `${githubUrl}/blob/main/docs/README.md`;
export const legalUrl = '/legal/';
export const notesBuildsUrl = `${githubUrl}/actions?query=workflow%3A%22Notes+for+Windows%22+event%3Apush+is%3Asuccess`;

export const products = {
  reminders: {
    name: 'Reminders', path: '/reminders/', icon: '/reminders-icon.png',
    privacy: '/privacy/', changelog: '/changelog/', prefix: 'v',
  },
  notes: {
    name: 'Notes', path: '/notes/', icon: '/notes-icon.png',
    privacy: '/notes/privacy/', changelog: '/notes/changelog/', prefix: 'notes-v',
  },
} as const;
export type Product = keyof typeof products;
