"""The camera changing hands, over the replayed logs: python hands.py <log name> [<log name> ...] [--list N]

Per name, over all trek ticks with the view the camera's own (not the player's hand):
  fit moves      the boom's fit (arm, lift, pitch) moving: runs of each channel over its resting rate, joined where they overlap
  openings       fit moves in which the arm grows by 1 or more
    starts, ends   how far apart, seconds, the channels of one opening start and end (median, 90th percentile)
    late           channel runs an opening, beyond one a channel: a channel starting again inside the same move
    reversals      a channel's rate changing sign inside the move
    solo tail      how long the last channel goes on alone after every other has ended, seconds
  relays         the yaw's speed falling to under 40% of what it was and rising again the same way within a second, the stick
                 steady: one thing ending its turn and another starting, a minute of walking
  corners        the yaw's acceleration changing by over 60 a second^2 in a tick, a minute of walking; steps, over 150
  changing hands what has the yaw changing (the log's hands bits, or its state), and the yaw's corners and steps within 3 ticks of a change
  arm stalls     the arm growing, stopping for a moment and growing again (within 1.5 s), a minute
"""
import camlog, numpy as np, sys
TH = dict(pitch=2.0, arm=0.3, lift=0.2)
def box(x, n=5):
    return np.convolve(x, np.ones(n) / n, 'same')
def runs(mask, gap=9, least=9):
    on = np.nonzero(mask)[0]; out = []
    if len(on) == 0: return out
    s = p = on[0]
    for x in on[1:]:
        if x - p > gap:
            if p - s >= least: out.append((s, p))
            s = x
        p = x
    if p - s >= least: out.append((s, p))
    return out
def measure(d):
    ok = ~np.isnan(d['arm']) & (d['waiting'] == 0)
    res = dict(ticks=int(ok.sum()), walk=0, openings=[], fit=0, relays=0, corners=0, steps=0, stalls=0, changes=0, handcorners=0, handsteps=0, jerk=0.0)
    r = {k: box(np.nan_to_num(camlog.rate(d[k]))) for k in ('pitch', 'arm', 'lift', 'yaw')}
    allr = []
    for k in TH:
        for a, b in runs((np.abs(r[k]) > TH[k]) & ok):
            allr.append((a, b, k))
    allr.sort()
    # joined where they overlap (6 ticks' slack)
    moves = []
    for a, b, k in allr:
        if moves and a <= moves[-1][1] + 6:
            moves[-1][1] = max(moves[-1][1], b); moves[-1][2].append((a, b, k))
        else:
            moves.append([a, b, [(a, b, k)]])
    res['fit'] = len(moves)
    for a, b, rs in moves:
        grow = d['arm'][min(b + 1, len(d['arm']) - 1)] - d['arm'][a]
        if grow < 1.0: continue
        chans = {}
        for x, y, k in rs: chans.setdefault(k, []).append((x, y))
        starts = [v[0][0] for v in chans.values()]; ends = [max(y for _, y in v) for v in chans.values()]
        rev = 0
        for k, v in chans.items():
            seg = r[k][a:b + 1]; big = seg[np.abs(seg) > TH[k]]
            rev += int(np.sum(np.sign(big[1:]) != np.sign(big[:-1])))
        # how far apart the channels' progress through the move is, at worst: each channel's share of its own net change, tick by tick
        prog = []
        for k, need in (('arm', 0.5), ('lift', 0.25), ('pitch', 3.0)):
            x = d[k][a:b + 2]; net = x[-1] - x[0]
            if abs(net) >= need: prog.append(np.clip((x - x[0]) / net, -0.5, 1.5))
        apart = float(np.max(np.max(prog, axis=0) - np.min(prog, axis=0))) if len(prog) >= 2 else np.nan
        se = sorted(ends)
        res['openings'].append(dict(t=int(d['t'][a]), a=a, b=b, n=len(chans), starts=(max(starts) - min(starts)) / 60, ends=(max(ends) - min(ends)) / 60,
            late=len(rs) - len(chans), rev=rev, solo=(se[-1] - se[-2]) / 60 if len(se) > 1 else 0, dur=(b - a) / 60, grow=float(grow), apart=apart))
    # the yaw
    walking = ok & (d['speed'] > 1.5)
    res['walk'] = int(walking.sum())
    yr = np.nan_to_num(camlog.rate(d['yaw'])); ya = camlog.rate(yr); dj = np.abs(np.diff(ya, prepend=ya[0]))
    w2 = walking & np.roll(walking, 1) & np.roll(walking, 2)
    res['corners'] = int(np.sum((dj > 60) & w2)); res['steps'] = int(np.sum((dj > 150) & w2))
    # the camera changing hands: what has the yaw (the log's hands, or its state) changing, and the corners within 3 ticks of one
    h = np.nan_to_num(d['state'], nan=-1); ch = np.zeros(len(h), bool); ch[1:] = h[1:] != h[:-1]
    near = np.convolve(ch.astype(float), np.ones(7), 'same') > 0
    res['changes'] = int(np.sum(ch & w2)); res['handcorners'] = int(np.sum((dj > 60) & w2 & near)); res['handsteps'] = int(np.sum((dj > 150) & w2 & near))
    res['jerk'] = float(np.sum(dj[w2 & near]))
    st = np.degrees(np.arctan2(d['sx'], -d['sy'])); sm = np.hypot(d['sx'], d['sy'])
    y = r['yaw']; n = len(y); i = 30
    relays = []
    while i < n - 60:
        if walking[i] and abs(y[i]) >= 12:
            s = np.sign(y[i]); pk = abs(y[i])
            # a dip ahead within 0.5 s, then a rise again within a second of the dip, the stick steady throughout
            j = i + 1
            while j < min(i + 30, n - 1) and s * y[j] > 0.4 * pk: pk = max(pk, s * y[j]); j += 1
            if j < min(i + 30, n - 1) and s * y[j] <= 0.4 * pk:
                lo = j; k = j
                while k < min(j + 60, n - 1) and s * y[k] < max(12, 0.8 * pk * 0.6): k += 1
                if k < min(j + 60, n - 1) and s * y[k] >= 12 and np.all(walking[i:k]) and np.all(sm[i:k] > 0.3):
                    da = np.abs((st[i:k] - st[i] + 180) % 360 - 180).max()
                    if da < 12:
                        relays.append(int(d['t'][lo])); i = k; continue
            i = j
        else:
            i += 1
    res['relays'] = len(relays); res['relay_at'] = relays
    # the arm stalling on its way out
    ar = r['arm']; g = runs((ar > 0.3) & ok, gap=2, least=6)
    for (a1, b1), (a2, b2) in zip(g, g[1:]):
        if 6 <= a2 - b1 <= 90 and np.all(np.abs(ar[b1 + 3:a2 - 2]) < 0.3) if a2 - b1 > 6 else False:
            res['stalls'] += 1
    return res
if __name__ == '__main__':
    args = sys.argv[1:]; lst = 0
    if '--list' in args:
        i = args.index('--list'); lst = int(args[i + 1]); del args[i:i + 2]
    q = lambda a, f='.2f': (f"{np.median(a):{f}} / {np.percentile(a, 90):{f}}" if len(a) else '-')
    for name in args:
        tot = dict(ticks=0, walk=0, fit=0, relays=0, corners=0, steps=0, stalls=0, changes=0, handcorners=0, handsteps=0, jerk=0.0); ops = []
        for t in camlog.tapes():
            try: d = camlog.load(t, name)
            except FileNotFoundError: continue
            m = measure(d)
            for k in tot: tot[k] += m[k]
            for o in m['openings']: o['tape'] = t; ops.append(o)
        mins = tot['ticks'] / 3600; wm = tot['walk'] / 3600
        print(f"== {name}: {mins:.1f} min of trek, {wm:.1f} walking")
        print(f"  fit moves a minute {tot['fit'] / mins:.1f}; openings {len(ops)} ({len(ops) / mins:.1f} a minute)")
        print(f"  openings: starts apart {q([o['starts'] for o in ops])} s; ends apart {q([o['ends'] for o in ops])} s; solo tail {q([o['solo'] for o in ops])} s; lasting {q([o['dur'] for o in ops])} s")
        ap = [o['apart'] for o in ops if not np.isnan(o['apart'])]
        print(f"            progress apart (the most any two channels' shares of their own change differ, of {len(ap)} with two or more moving) {q(ap)}")
        print(f"            late runs {np.mean([o['late'] for o in ops]):.2f} each; reversals {np.mean([o['rev'] for o in ops]):.2f} each")
        print(f"  yaw: relays {tot['relays'] / wm:.2f} a minute walking; corners {tot['corners'] / wm:.1f}; steps {tot['steps'] / wm:.1f}")
        print(f"  changing hands: {tot['changes'] / wm:.1f} changes a minute walking; yaw corners within 3 ticks of one {tot['handcorners'] / wm:.1f} a minute, steps {tot['handsteps'] / wm:.1f}")
        print(f"  arm stalls {tot['stalls'] / mins:.2f} a minute")
        if lst:
            for o in sorted(ops, key=lambda o: -o['ends'])[:lst]:
                print(f"    {o['tape'][5:]} t{o['t']} +{o['dur']:.1f}s grow {o['grow']:.1f} chans {o['n']} starts {o['starts']:.2f} ends {o['ends']:.2f} late {o['late']} rev {o['rev']}")
