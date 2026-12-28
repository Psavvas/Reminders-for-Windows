import { readFile } from 'node:fs/promises';
import type { APIRoute } from 'astro';

export const prerender = true;
export function getStaticPaths() {
  return ['notes', 'apple', 'dark', 'compact', 'compact-editor', 'welcome'].map(name => ({
    params: { name },
  }));
}

export const GET: APIRoute = async ({ params }) => {
  const png = await readFile(`../Apps/Notes/docs/images/${params.name}.png`);
  return new Response(png, { headers: { 'Content-Type': 'image/png' } });
};
