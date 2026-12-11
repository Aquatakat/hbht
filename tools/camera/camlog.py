"""Loads a replay's per-tick enhanced trek camera log into numpy arrays, cached as .npz beside it (docs/systems/trek-camera.md, measuring
it). The recordings are under out/recordings, or HBHT_RECORDINGS."""
import json, os, numpy as np
ROOT = os.environ.get('HBHT_RECORDINGS') or os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'out', 'recordings')
FIELDS = ['t','px','py','pz','sx','sy','yaw','pitch','arm','pivy','lift','pan','tilt','short','whisk','wedge','urg','room','yawoff','turncap',
          'planned','conv','reach','sight','cut','mode','interior','waiting','eyex','eyey','eyez','lookyaw','lookpitch','hidden','wallmin','slope','speed','state','roomyaw','lean','len','free','env','swing','capped']
def ffree(s):
    try: return float(s.split('free')[1])
    except Exception: return np.nan
def unwrap(a):
    return np.degrees(np.unwrap(np.radians(a)))
def load(tape, name, force=False):
    path = os.path.join(ROOT, tape, f'segment-01.{name}.jsonl')
    cache = path[:-6] + '.npz'
    if not force and os.path.exists(cache) and os.path.getmtime(cache) > os.path.getmtime(path):
        z = np.load(cache, allow_pickle=True)
        return {k: z[k] for k in z.files}
    rows = []; notes = []
    with open(path, encoding='utf-8') as f:
        for line in f:
            try: o = json.loads(line)
            except Exception: continue
            if 'kind' in o or 'note' in o or 'text' in o:
                notes.append((o.get('t'), o.get('kind'), o.get('text')))
                continue
            e = (o.get('trek') or {}).get('enhanced')
            c = o.get('cam') or {}
            p = o.get('player') or {}
            if e is None or o.get('mode') != 'Trek':
                rows.append([o.get('t', -1)] + [np.nan] * (len(FIELDS) - 1)); continue
            pos = p.get('pos', [0, 0, 0]); st = (o.get('input') or {}).get('stick', [0, 0])
            last = e.get('last') or {}
            eye = c.get('eye', [0, 0, 0])
            walls = (c.get('walls') or {}).get('room') or [10]
            rows.append([o['t'], pos[0], pos[1], pos[2], st[0], st[1], e['yaw'], e['pitch'], e['arm'], e['pivot'][1], e['pivot'][1] - pos[1] - 1.05,
                e.get('pan', 0), e.get('tilt', 0), last.get('shortened', 0), e.get('whisker', 0), e.get('wedge', 0), e.get('urgency', 0), e.get('room', 1),
                e.get('yawOff', 0), e.get('turnCap', 0), e.get('turnPlanned', 0), e.get('conviction', 0), e.get('reach', 0), e.get('sightLean', 0),
                1 if last.get('cut') else 0, 1, 1 if (o['trek'].get('cameraMode') == 'Interior') else 0, 1 if e.get('waiting') else 0,
                eye[0], eye[1], eye[2], c.get('yaw', 0), c.get('pitch', 0), 1 if c.get('playerHidden') else 0, min(walls), e.get('slopePitch', 0),
                float(np.hypot(*(p.get('vel', [0, 0, 0])[::2]))), e.get('hands', -1), e.get('roomYaw', 0), last.get('lean', 0), e.get('length', np.nan), ffree(e.get('fitLimit','')), e.get('envelope', np.nan), 1 if last.get('swinging') else 0, 1 if last.get('sightCapped') else 0])
    a = np.array(rows, dtype=float)
    d = {k: a[:, i] for i, k in enumerate(FIELDS)}
    ok = ~np.isnan(d['yaw'])
    for k in ('yaw', 'lookyaw'):
        v = d[k].copy(); v[ok] = unwrap(v[ok]); d[k] = v
    d['notes'] = np.array(notes, dtype=object)
    sp = np.hypot(rate(d['px']), rate(d['pz'])); sp[np.isnan(sp)] = 0; sp[sp > 60] = 0
    d['speed'] = np.convolve(sp, np.ones(6) / 6, 'same')
    np.savez(cache, **d)
    return d
def tapes():
    return sorted((t for t in os.listdir(ROOT) if os.path.isdir(os.path.join(ROOT, t))))
def rate(x, dt=1/60):
    r = np.zeros_like(x); r[1:] = (x[1:] - x[:-1]) / dt; return r
