"""The trek camera over the stretch before each of the user's notes of Nov 20, 2026, a column a log name (see
trek_measures.py): the look off his travel (mean, degrees), where he is 2 s on off the screen (% of moving ticks), the view's
turn in all (degrees), its fastest turn (degrees a second), and the ticks the lens was within 1.2 of his head and within 0.4 of
a wall.

    python tools/camera/trek_moments.py replay final"""
import json, math, sys, os
sys.path.insert(0, os.path.dirname(__file__))
from trek_measures import ROOT, load, wrap, HALF
WIN = {  # folder: [(from, to, label)]
 '182834': [(1100, 1260, 'cave reversal')], '183010': [(2700, 2830, 'smooth curve')],
 '183331': [(2380, 2600, 'stairs down+turn')], '183555': [(2000, 2150, 'corner arrival swing'), (2290, 2460, 'hallway swing (liked)')],
 '183838': [(540, 960, 'spiral up'), (1040, 1750, 'fire ring room'), (1870, 2400, 'spiral down')],
 '184031': [(440, 700, 'chamber U-turn orbit'), (4120, 4500, 'hairpin'), (4780, 5124, 'weaving gully')],
 '184339': [(260, 450, 'walk at authored lens'), (960, 1330, 'shuffle then stand')],
 '184548': [(1690, 2044, 'barracks shuffle')], '184657': [(300, 540, 'C15 bend (liked)')],
 '184814': [(770, 1093, 'guard wiggle')], '184939': [(2200, 2397, 'Mirari hold (liked)'), (2490, 2700, 'river left')],
 '185356': [(300, 760, 'circle R8.5')],
 '185450': [(1260, 1400, 'corner'), (1600, 1800, 'wall on right'), (2000, 2246, 'good curve'), (4100, 4300, 'wall helps'), (4780, 4900, 'bad 1'), (4960, 5368, 'bad 2')],
}
names = sys.argv[1:]
print(f'{"window":34}' + ''.join(f'{n:>30}' for n in names))
print(f'{"":34}' + ''.join(f'{"off out% rot maxr arm<1.2 wall":>30}' for n in names))
for folder, wins in WIN.items():
    data = {n: load('2026-11-20_' + folder, n) for n in names}
    for a, b, label in wins:
        line = f'{folder} {label:27}'
        for n in names:
            rows = data[n]
            offs, outs, rot, maxr, near, wall, armmin = [], [], 0.0, 0.0, 0, 0, 99
            prev = None
            for i in range(a, min(b, len(rows) - 1)):
                r = rows[i]
                if not r: continue
                lk = math.degrees(math.atan2(r[3][2] - r[2][2], r[3][0] - r[2][0]))
                if prev is not None:
                    d = abs(wrap(lk - prev)); rot += d; maxr = max(maxr, d * 60)
                prev = lk
                p0 = rows[max(i - 3, 0)]; p1 = rows[min(i + 3, len(rows) - 1)]
                if p0 and p1:
                    vx, vz = (p1[1][0] - p0[1][0]) * 10, (p1[1][2] - p0[1][2]) * 10
                    if math.hypot(vx, vz) > 1:
                        offs.append(abs(wrap(lk - math.degrees(math.atan2(vz, vx)))))
                        j = i + 120
                        if j < len(rows) and rows[j]:
                            fx, fz = rows[j][1][0] - r[2][0], rows[j][1][2] - r[2][2]
                            if fx * fx + fz * fz > 0.25:
                                outs.append(abs(wrap(lk - math.degrees(math.atan2(fz, fx)))) > HALF)
                head = (r[1][0], r[1][1] + 1.05, r[1][2])
                near += math.dist(r[2], head) < 1.2
                wall += r[7] is not None and r[7] < 0.4
            off = sum(offs) / len(offs) if offs else float('nan')
            out = 100 * sum(outs) / len(outs) if outs else float('nan')
            line += f'{off:6.0f}{out:5.0f}{rot:6.0f}{maxr:5.0f}{near:6d}{wall:6d}  '
        print(line)
