"""A stretch of a recording, a line every few ticks, a block a log name (see trek_measures.py): his travel and speed, then
the look, its turn rate, the arm, and the trek camera's pan, tilt, turn cap, conviction, wall ahead and lean.

    python tools/camera/trek_series.py 2026-11-20_184031 4780 5124 20 replay final"""
import json, math, sys, os
sys.path.insert(0, os.path.dirname(__file__))
from trek_measures import ROOT, wrap
folder, a, b, step = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4])
names = sys.argv[5:]
def rows(name):
    out = {}
    for line in open(os.path.join(ROOT, folder, f'segment-01.{name}.jsonl'), encoding='utf-8'):
        if '"mode":"Trek"' not in line: continue
        d = json.loads(line)
        if a - 6 <= d['t'] <= b + 6: out[d['t']] = d
    return out
data = {n: rows(n) for n in names}
print('t     trav spd | ' + ' | '.join(f'{n}: look rate arm pan tilt cap conv swh lean' for n in names))
for t in range(a, b, step):
    d0 = data[names[0]]
    if t not in d0 or t - 6 not in d0 or t + 6 not in d0: continue
    p0, p1 = d0[t - 6]['player']['pos'], d0[t + 6]['player']['pos']
    vx, vz = (p1[0] - p0[0]) * 5, (p1[2] - p0[2]) * 5
    sp = math.hypot(vx, vz)
    line = f'{t:5d} {math.degrees(math.atan2(vz, vx)) if sp > 0.3 else float("nan"):5.0f} {sp:3.1f} | '
    for n in names:
        d = data[n].get(t)
        if not d: line += ' -- | '; continue
        c = d['cam']; e = d['trek'].get('enhanced', {})
        lk = math.degrees(math.atan2(c['aim'][2] - c['eye'][2], c['aim'][0] - c['eye'][0]))
        pl = data[n].get(t - 6)
        rate = 0
        if pl:
            pc = pl['cam']; plk = math.degrees(math.atan2(pc['aim'][2] - pc['eye'][2], pc['aim'][0] - pc['eye'][0]))
            rate = wrap(lk - plk) * 10
        line += f'{lk:5.0f} {rate:5.0f} {e.get("arm", 0):4.1f} {e.get("pan", 0):4.0f} {e.get("tilt", 0):4.0f} {e.get("turnCap", e.get("leash", 0)):4.0f} {e.get("conviction", 0):3.1f} {e.get("open", e.get("somewhere", 1)):3.1f} {e.get("last", {}).get("lean", 0):4.0f} | '
    print(line)
