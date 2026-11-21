"""The trek camera measured over recordings (docs/systems/cameras.md, the camera recordings).

    python tools/camera/trek_measures.py <log name> [<log name> ...]

Each name is a camera log written beside a recording's tape: hbht camera replay <recording> --same-path --log-as <name>
[--trek-camera enhanced,Name=value,...] writes segment-01.<name>.jsonl, the recorded path under the camera as it is now (or
with those numbers); "replay" is the play as recorded. Every recording under out/recordings (or HBHT_RECORDINGS) that has all
the named logs is read, its trek ticks only. Prints a column a name: all moving ticks, then indoors and outdoors."""
import json, math, sys, os, statistics as st

ROOT = os.environ.get('HBHT_RECORDINGS') or os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'out', 'recordings')
HALF = math.degrees(math.atan(math.tan(math.radians(22.5)) * 16 / 9))

def wrap(a):
    return (a + 180) % 360 - 180

def load(folder, name):
    rows = []
    with open(os.path.join(ROOT, folder, f'segment-01.{name}.jsonl'), encoding='utf-8') as f:
        for line in f:
            if '"mode":"Trek"' not in line:
                rows.append(None)
                continue
            d = json.loads(line)
            if 'cam' not in d or 'trek' not in d:
                rows.append(None)
                continue
            e = d['trek'].get('enhanced') or {}
            rows.append((d['t'], d['player']['pos'], d['cam']['eye'], d['cam']['aim'], d['trek'].get('cameraHeld', False),
                         d['trek'].get('cameraMode') == 'Interior', e.get('arm'), d['cam'].get('walls', {}).get('nearest'),
                         d['cam'].get('playerHidden', False)))
    return rows

def folders(names):
    """The recordings that have every named log."""
    return sorted(f for f in os.listdir(ROOT) if all(os.path.exists(os.path.join(ROOT, f, f'segment-01.{n}.jsonl')) for n in names))

def measure(name, only):
    acc = {k: {} for k in ('all', 'in', 'out')}
    def add(place, key, v):
        for k in ('all', place):
            acc[k].setdefault(key, []).append(v)
    for folder in only:
        rows = load(folder, name)
        n = len(rows)
        # speed and travel bearing from positions over +-3 ticks
        def vel(i):
            a, b = rows[max(i - 3, 0)], rows[min(i + 3, n - 1)]
            if a is None or b is None:
                return None
            dt = (b[0] - a[0]) / 60
            if dt <= 0:
                return None
            return ((b[1][0] - a[1][0]) / dt, (b[1][1] - a[1][1]) / dt, (b[1][2] - a[1][2]) / dt)
        vels = [vel(i) if rows[i] else None for i in range(n)]
        look = [None] * n
        for i, r in enumerate(rows):
            if r:
                dx, dz = r[3][0] - r[2][0], r[3][2] - r[2][2]
                look[i] = math.degrees(math.atan2(dz, dx)) if dx * dx + dz * dz > 1e-9 else None
        stopped_since = None
        stop_look = None
        prevrate = None
        zz = None
        for i, r in enumerate(rows):
            if r is None or vels[i] is None or look[i] is None or r[4]:
                stopped_since = None
                continue
            place = 'in' if r[5] else 'out'
            vx, vy, vz = vels[i]
            sp = math.hypot(vx, vz)
            prev = look[i - 1] if i > 0 and look[i - 1] is not None and rows[i - 1] else None
            rate = abs(wrap(look[i] - prev)) * 60 if prev is not None else 0
            if rate > 600:
                rate = 0  # a cut
            moving = sp > 1
            add(place, 'rot_all', rate / 60)
            pr = rows[i - 1] if i > 0 else None
            if pr and vels[i - 1] and not pr[4]:
                ex, ez = (r[2][0] - pr[2][0]) * 60, (r[2][2] - pr[2][2]) * 60
                lr = math.radians(look[i])
                rel = abs(-ex * math.sin(lr) + ez * math.cos(lr))
                if rel < 60:
                    add(place, 'eyerel', rel)
                if prevrate is not None and rate and prevrate:
                    add(place, 'acc', abs(rate - prevrate) * 60)
            prevrate = rate
            # reversals of the look of 8 degrees or more (a zigzag)
            if zz is None:
                zz = [look[i], look[i], 0]
            else:
                d = wrap(look[i] - zz[0])
                if zz[2] == 0:
                    if abs(d) >= 8:
                        zz = [look[i], look[i], 1 if d > 0 else -1]
                elif d * zz[2] > 0:
                    zz[0] = look[i]
                elif abs(d) >= 8:
                    add(place, 'rev', 1)
                    zz = [look[i], look[i], -zz[2]]
            if moving:
                add(place, 'moving', 1)
                add(place, 'rate', rate)
                trav = math.degrees(math.atan2(vz, vx))
                add(place, 'off90', 1 if abs(wrap(look[i] - trav)) > 90 else 0)
                add(place, 'offtrav', abs(wrap(look[i] - trav)))
                if r[6] is not None:
                    length = 3.5 if r[5] else 5
                    add(place, 'arm50', 1 if r[6] < 0.5 * length else 0)
                    add(place, 'arm75', 1 if r[6] < 0.75 * length else 0)
                head = (r[1][0], r[1][1] + 1.05, r[1][2])
                add(place, 'near12', 1 if math.dist(r[2], head) < 1.2 else 0)
                add(place, 'wall04', 1 if r[7] is not None and r[7] < 0.4 else 0)
                # hindsight at 2 s
                j = i + 120
                if j < n and rows[j] and all(rows[k] and vels[k] and math.hypot(vels[k][0], vels[k][2]) > 0.2 for k in range(i, j, 12)):
                    fx, fz = rows[j][1][0] - r[2][0], rows[j][1][2] - r[2][2]
                    if fx * fx + fz * fz > 0.25:
                        ang = abs(wrap(look[i] - math.degrees(math.atan2(fz, fx))))
                        add(place, 'hind', ang)
                        add(place, 'hindout', 1 if ang > HALF else 0)
                # the ground 3 ahead along his travel, by his slope, against the look's elevation
                slope = vy / max(sp, 0.1)
                gx, gy, gz = r[1][0] + vx / sp * 3, r[1][1] - 0.5 + slope * 3, r[1][2] + vz / sp * 3
                d = math.hypot(gx - r[2][0], gz - r[2][2])
                elev = math.degrees(math.atan2(gy - r[2][1], d))
                lookelev = math.degrees(math.atan2(r[3][1] - r[2][1], math.hypot(r[3][0] - r[2][0], r[3][2] - r[2][2])))
                rel = elev - lookelev
                key = 'down' if slope < -0.3 else 'up' if slope > 0.3 else None
                if key:
                    add(place, key + '_low', 1 if rel < -15 else 0)
                    add(place, key + '_high', 1 if rel > 15 else 0)
            if sp < 0.2:
                if stopped_since is None:
                    stopped_since, stop_look, turned = i, look[i], 0.0
                else:
                    turned = max(turned, abs(wrap(look[i] - stop_look)))
            else:
                if stopped_since is not None and i - stopped_since > 30:
                    add(place, 'stopturn', turned)
                stopped_since = None
    out = {}
    for k, a in acc.items():
        if not a.get('moving'):
            continue
        q = lambda xs, p: sorted(xs)[min(len(xs) - 1, int(p * len(xs)))] if xs else float('nan')
        mean = lambda xs: sum(xs) / len(xs) if xs else float('nan')
        out[k] = dict(
            min_moving=len(a['moving']) / 3600,
            hind_med=q(a.get('hind', []), .5), hind_p90=q(a.get('hind', []), .9), hind_out=100 * mean(a.get('hindout', [])),
            off90=100 * mean(a['off90']), offtrav_med=q(a['offtrav'], .5),
            rate_med=q(a['rate'], .5), rate_p90=q(a['rate'], .9), rate_p99=q(a['rate'], .99),
            over60=100 * mean([1 if x > 60 else 0 for x in a['rate']]), over92=100 * mean([1 if x > 92 else 0 for x in a['rate']]),
            rot_per_min=sum(a['rot_all']) / (len(a['rot_all']) / 3600),
            acc_p90=q(a.get('acc', []), .9), acc_p99=q(a.get('acc', []), .99),
            eyelat_mean=mean(a.get('eyerel', [])), eyelat_p90=q(a.get('eyerel', []), .9),
            rev_per_min=len(a.get('rev', [])) / (len(a['rot_all']) / 3600),
            arm50=100 * mean(a.get('arm50', [])), arm75=100 * mean(a.get('arm75', [])), near12=100 * mean(a['near12']), wall04=100 * mean(a['wall04']),
            stop_med=q(a.get('stopturn', []), .5), stop_p90=q(a.get('stopturn', []), .9), stops=len(a.get('stopturn', [])),
            down_low=100 * mean(a.get('down_low', [])), up_high=100 * mean(a.get('up_high', [])),
        )
    return out

if __name__ == '__main__':
    names = sys.argv[1:]
    res = {n: measure(n, folders(names)) for n in names}
    keys = list(next(iter(res.values()))['all'].keys())
    for place in ('all', 'in', 'out'):
        print(f'== {place}')
        print(f'{"measure":14}' + ''.join(f'{n:>12}' for n in names))
        for k in keys:
            print(f'{k:14}' + ''.join(f'{res[n].get(place, {}).get(k, float("nan")):12.1f}' for n in names))
