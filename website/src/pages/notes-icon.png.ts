import { readFile } from 'node:fs/promises';
import type { APIRoute } from 'astro';

export const prerender = true;

export const GET: APIRoute = async () => {
  const icon = await readFile('../Apps/Notes/src/Notes.WinUI/Assets/Notes.png');
  return new Response(icon, { headers: { 'Content-Type': 'image/png' } });
};
