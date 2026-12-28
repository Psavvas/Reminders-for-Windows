import assert from 'node:assert/strict';
import { selectReleases } from '../src/lib/releases';
import { releasesUrl } from '../src/lib/project';

const asset = (name: string) => ({ name, size: 62_000_000, state: 'uploaded' });
const release = (tag_name: string, day = 1) => ({
  tag_name, name: null, body: null,
  published_at: new Date(Date.UTC(2026, 0, day)).toISOString(),
  draft: false, prerelease: false, assets: [
    asset('Reminders-for-Windows-x64-Setup.exe'),
    asset('Notes-for-Windows-x64-Setup.exe'),
    asset('Notes-for-Windows-arm64.zip'),
    { ...asset('Notes-for-Windows-x64.zip'), state: 'starter' },
    { ...asset('Notes-for-Windows-arm64-Setup.exe'), size: 0 },
    asset('Notes-for-Windows-x86-Setup.exe'),
  ],
});

const mixed = [
  release('v1.4.0'), release('notes-v0.2.1', 3), release('v1.5.0', 2),
  release('v1.5.1-rc.1', 5), release('notes-v1.2', 6), release('notes-0.2.2', 7),
  release('notes-v01.2.3', 10),
  { ...release('v2.0.0', 8), draft: true },
  { ...release('notes-v1.0.0', 9), prerelease: true },
];

const reminders = selectReleases(mixed, 'reminders');
const notes = selectReleases(mixed, 'notes');
assert.deepEqual(reminders.map(r => r.tag), ['v1.5.0', 'v1.4.0']);
assert.deepEqual(notes.map(r => r.tag), ['notes-v0.2.1']);
assert.equal(notes[0].version, '0.2.1');
assert.equal(reminders[0].downloads[0].installer?.url,
  `${releasesUrl}/download/v1.5.0/Reminders-for-Windows-x64-Setup.exe`);
assert.equal(reminders[0].downloads[1].portable, null);
const [intel, arm] = notes[0].downloads;
assert.equal(intel.installer?.url, `${releasesUrl}/download/notes-v0.2.1/Notes-for-Windows-x64-Setup.exe`);
assert.equal(intel.portable, null);
assert.equal(arm.installer, null);
assert.equal(arm.portable?.url, `${releasesUrl}/download/notes-v0.2.1/Notes-for-Windows-arm64.zip`);
assert.deepEqual(selectReleases([release('v1.5.0')], 'notes'), []);
assert.deepEqual(selectReleases([release('notes-v9.1.0')], 'reminders'), []);
const empty = selectReleases([{ ...release('notes-v1.0.0'), assets: [] }], 'notes');
assert.equal(empty[0].url, `${releasesUrl}/tag/notes-v1.0.0`);
assert.ok(empty[0].downloads.every(item => !item.installer && !item.portable));
const history = Array.from({ length: 14 }, (_, i) => release(`v1.0.${i}`, i + 1));
assert.equal(selectReleases(history, 'reminders').length, 12);
console.log('Release selection and installer checks passed for both apps.');
