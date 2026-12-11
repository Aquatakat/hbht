"""The trek camera's answer to the stick, over recordings (docs/systems/trek-camera.md, the follow's curve).

    python tools/camera/trek_response.py <folder prefix> <log name> [<log name> ...]

Over every recording under out/recordings (or HBHT_RECORDINGS) whose folder starts with the prefix and has the named logs
(see trek_measures.py for what a log name is), on trek ticks where he moves faster than 1 a second and no camera object
holds the view: how fast the view turns toward his travel (degrees a second, median and 90th percentile) by how far off
the view his travel is, which with the stick the camera's is the stick's angle off forward; then the view's turn in all a
minute, how often it turns back a minute (its rate over 5 a second changing sign), how far off his travel the look is,
and the look's elevation going down (he falls more than 10 degrees), on the flat and going up, with the share of ticks the
horizon is above the top of a 45 degree lens."""
import json, math, os, sys
import numpy as np

ROOT = os.environ.get('HBHT_RECORDINGS') or os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'out', 'recordings')
BINS = [0, 5, 10, 20, 30, 45, 60, 90, 135, 180.01]

def load(folder, name):
    rows = [json.loads(l) for l in open(os.path.join(ROOT, folder, f'segment-01.{name}.jsonl'), encoding='utf-8')]
    rows = [r for r in rows if 't' in r]
    n = len(rows)
    t = np.array([r['t'] for r in rows], float)
    ok = np.array([r.get('mode') == 'Trek' and 'cam' in r and 'trek' in r and not r['trek'].get('cameraHeld', False) for r in rows])
    pos = np.array([r['player']['pos'] if 'player' in r else [np.nan] * 3 for r in rows], float)
    look = np.full(n, np.nan); elev = np.full(n, np.nan)
    for i, r in enumerate(rows):
        if 'cam' in r:
            d = [r['cam']['aim'][k] - r['cam']['eye'][k] for k in range(3)]
            look[i] = math.degrees(math.atan2(d[2], d[0])); elev[i] = math.degrees(math.atan2(d[1], math.hypot(d[0], d[2])))
    k = 3
    v = np.full((n, 3), np.nan)
    whole = np.zeros(n, bool); whole[k:n - k] = (t[2 * k:] - t[:-2 * k]) == 2 * k
    v[k:n - k] = (pos[2 * k:] - pos[:-2 * k]) / (2 * k) * 60
    speed = np.hypot(v[:, 0], v[:, 2]); travel = np.degrees(np.arctan2(v[:, 2], v[:, 0]))
    off = (travel - look + 180) % 360 - 180
    turn = np.full(n, np.nan)
    turn[1:] = ((look[1:] - look[:-1] + 180) % 360 - 180) * 60
    turn[1:][(t[1:] - t[:-1]) != 1] = np.nan
    slope = np.degrees(np.arctan2(v[:, 1], np.maximum(speed, 0.2)))
    moving = ok & whole & (speed > 1) & ~np.isnan(turn) & (np.abs(turn) < 600) & ~np.isnan(off)
    return dict(off=off, turn=turn, moving=moving, elev=elev, slope=slope)

def measure(folders, name):
    by = [[] for _ in BINS[:-1]]
    ticks = total = back = 0
    offs = []; elevs = {'down': [], 'flat': [], 'up': []}
    for f in folders:
        a = load(f, name)
        m = a['moving']
        toward = np.sign(a['off']) * a['turn']
        for b in range(len(BINS) - 1):
            by[b] += list(toward[m & (np.abs(a['off']) >= BINS[b]) & (np.abs(a['off']) < BINS[b + 1])])
        ticks += m.sum(); total += np.abs(a['turn'][m]).sum() / 60; offs += list(np.abs(a['off'][m]))
        last = 0
        for s in np.sign(np.where(np.abs(a['turn']) > 5, a['turn'], 0))[m]:
            if s and last and s != last:
                back += 1
            last = s or last
        elevs['down'] += list(a['elev'][m & (a['slope'] < -10)]); elevs['up'] += list(a['elev'][m & (a['slope'] > 10)])
        elevs['flat'] += list(a['elev'][m & (np.abs(a['slope']) < 4)])
    return by, ticks / 3600, total, back, np.array(offs), elevs

prefix, names = sys.argv[1], sys.argv[2:]
folders = sorted(f for f in os.listdir(ROOT) if f.startswith(prefix) and all(os.path.exists(os.path.join(ROOT, f, f'segment-01.{n}.jsonl')) for n in names))
res = {n: measure(folders, n) for n in names}
print(f'{len(folders)} recordings; the view\'s turn toward his travel, degrees a second: ticks, median, 90th percentile')
print(f'{"off":9s}' + ''.join(f'{n:>22s}' for n in names))
for b in range(len(BINS) - 1):
    cells = ''.join(f'{len(res[n][0][b]):8d} {np.median(res[n][0][b]) if res[n][0][b] else float("nan"):6.1f} {np.percentile(res[n][0][b], 90) if res[n][0][b] else float("nan"):6.1f}' for n in names)
    print(f'{BINS[b]:g}-{min(BINS[b + 1], 180):g}'.ljust(9) + cells)
rows = [('moving minutes', lambda r: r[1]), ('turn a minute', lambda r: r[2] / r[1]), ('turns back a minute', lambda r: r[3] / r[1]),
        ('look off travel, median', lambda r: np.median(r[4])), ('travel past the edge (36), %', lambda r: np.mean(r[4] > 36) * 100)]
for key in ('down', 'flat', 'up'):
    rows.append((f'look elevation {key}, median', lambda r, key=key: np.median(r[5][key]) if r[5][key] else float('nan')))
    rows.append((f'horizon off the top {key}, %', lambda r, key=key: np.mean(np.array(r[5][key]) < -22.5) * 100 if r[5][key] else float('nan')))
for label, f in rows:
    print(f'{label:30s}' + ''.join(f'{f(res[n]):22.1f}' for n in names))
