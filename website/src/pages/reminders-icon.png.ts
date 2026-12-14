import { readFile } from 'node:fs/promises';
import type { APIRoute } from 'astro';

export const prerender = true;

export const GET: APIRoute = async () => {
  const icon = await readFile('../src/Reminders.WinUI/Assets/icon-v2.png');
  return new Response(icon, { headers: { 'Content-Type': 'image/png' } });
};
